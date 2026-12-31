using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using static MiliraXian.Characters.Common.Reactions.ReactionFace;

namespace MiliraXian.Characters.Common.Reactions;

// 天坠和断斩用静默自眩晕锁定施法者。必须在施加时区分来源，事后只剩持续时间。
[HarmonyPatch(typeof(StunHandler), nameof(StunHandler.StunFor))]
internal static class Patch_ReactionStun
{
    private static void Prefix(StunHandler __instance, Thing instigator, bool showMote, out bool __state)
    {
        __state = __instance.parent is Pawn p && !__instance.Stunned && PawnReactions.For(p) is { } reactions
            && reactions.ExternalStun(instigator, showMote);
    }

    private static void Postfix(StunHandler __instance, bool __state)
    {
        if (__state && __instance.StunTicksLeft >= 15 && __instance.parent is Pawn p)
            PawnReactions.For(p)?.Offer(Dizzy);
    }
}

// 进食会在 Ingested 内产生食物记忆。等角色自己的营养结算结束后再选图。
[HarmonyPatch(typeof(Thing), nameof(Thing.Ingested))]
internal static class Patch_ReactionMeal
{
    private static void Prefix(Thing __instance, Pawn ingester, out PawnReactions __state)
    {
        __state = __instance.def.IsNutritionGivingIngestible ? PawnReactions.For(ingester) : null;
        __state?.BeginMeal(__instance.def);
    }

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Pawn ingester, float __result, PawnReactions __state)
    {
        if (__state != null && !ingester.Dead) __state.FinishMeal(__result);
    }
}

internal abstract partial class PawnReactions
{
    internal virtual bool ExternalStun(Thing instigator, bool showMote) => showMote || instigator != Pawn;
    protected int engagedUntil, lastAimTick = -1;
    private int nextNeeds, boredAt, hungryAt, asleepAt = -1, napJob, chewJob = -1;
    private bool initialized, tired, satisfied, sleepShown;
    private Building_Bed bed;
    private int wakeUntil = -1;
    private bool eating, fineMeal;
    protected int lastMealJob = -1, mealMoodUntil, lastDailyJob = -1;

    private int visitMapId = -1;

    internal void Spawned()
    {
        Map map = Pawn.Map;
        map.GetComponent<MapComponent_ReactionBubbles>().Register(Pawn);
        bool sameMap = visitMapId == map.uniqueID;
        visitMapId = map.uniqueID;
        initialized = false;
        wakeUntil = -1;
        interactionUntil = 0;
        speaker = null;
        bed = null;
        displayMap = null;
        pending = default;
        nearbyExplosions?.Clear();
        if (sameMap) return;
        engagedUntil = 0;
        ClearVisit();
        ResetVisit();
        bereavedFor = null;
    }

    internal void Engage()
    {
        if (Now >= engagedUntil && !InCombat) Offer(ReactionFace.Alert);
        JoinBattle();
        engagedUntil = Now + 600;
    }

    protected virtual void ResetVisit() { }
    protected virtual void TickSpecial() { }
    protected virtual void ReviewSpecial() { }
    protected virtual bool RetryCraving => true;
    protected virtual bool ExtraMeal(JobDef def) => false;
    protected virtual bool IdleSleep(JobDef def) => false;
    protected virtual bool Satisfied => false;
    protected abstract bool SpecialFood(ThingDef food);

    protected bool Hungry => CharacterNeeds.IsHungry(Pawn);
    protected bool Tired => CharacterNeeds.IsTired(Pawn);

    internal void WakeFromRecovery()
    {
        if (Pawn.Spawned && Pawn.Map == Find.CurrentMap && !InDanger && !Pawn.Drafted) wakeUntil = Now + 120;
    }

    protected virtual void BeginFood(ThingDef food) { }
    protected ThingDef dish;
    protected bool badFood;
    private ThingDef previousDish;
    private int repeats;

    internal void BeginMeal(ThingDef food)
    {
        eating = true;
        dish = food;
        badFood = false;
        BeginFood(food);
        fineMeal = SpecialFood(food);
    }

    internal void FinishMeal(float nutrition)
    {
        eating = false;
        if (nutrition <= 0f) return;
        int job = Pawn.CurJob?.loadID ?? -1;
        if (job >= 0 && job == lastMealJob && EatingJob(Pawn.CurJob)) return;
        lastMealJob = job;
        bool plain = !fineMeal && !badFood && dish?.ingestible?.preferability == FoodPreferability.MealSimple;
        repeats = plain ? (previousDish == dish ? repeats + 1 : 1) : 0;
        previousDish = dish;
        var face = badFood ? Disgust : MealResult(plain, fineMeal, repeats >= 3, nutrition);
        if (repeats >= 3) repeats = 0;
        if (face == None)
        {
            normalMealUntil = Now + 30;
            return;
        }
        // 原版在 Ingested 返回之后才加饱食度，下一次需求采样不能再补一张微笑。
        mealMoodUntil = Now + 30;
        Offer(face, followUp: lastDaily == Craving && lastDailyJob == job && job >= 0, wait: 320);
    }

    protected abstract ReactionFace MealResult(bool plain, bool fine, bool repeated, float nutrition);

    // 短时状态按实际游戏刻计，需求无需逐刻查询。
    internal void Tick()
    {
        int now = Now;
        bool initial = !initialized;
        initialized = true;
        Retry();
        if (now >= interactionUntil) speaker = null;

        if (bereavedFor != null) ConfirmLoss();
        TickSpecial();
        if (wakeUntil >= now)
        {
            if (InDanger || Pawn.Drafted || Pawn.Map != Find.CurrentMap) wakeUntil = -1;
            else if (!Pawn.Downed && Pawn.Awake() && Pawn.health.capacities.CanBeAwake)
            {
                wakeUntil = -1;
                Offer(Drowsy, followUp: true);
                recoveringUntil = Now + 1200;
                recoverySmile = now + 135;
            }
        }

        BattleTick(initial);

        Job job = Pawn.CurJob;
        if (asleepAt >= 0 || IsSleepJob(job)) Sleep(job, initial);
        if (initial || (job?.loadID ?? -1) != observedJob) ChangedJob(job, initial);
        if (EatingJob(job) && job.loadID != chewJob && Pawn.jobs.curDriver is JobDriver_Ingest { GainingNutritionNow: true })
        {
            chewJob = job.loadID;
            if (!initial && RetryCraving && Hungry && !(lastDaily == Craving && lastDailyJob == job.loadID))
                Offer(Craving, followUp: lastDaily == Pleading, job: job.loadID);
        }
        if (initial || now >= nextNeeds)
        {
            nextNeeds = now + 15;
            Needs(job, initial);
            Observe(job, initial);
        }
    }

    private bool Working(Job job) => job != null && !job.def.isIdle && job.def.joyKind == null
        && !EatingJob(job)
        && Pawn.jobs.curDriver is not JobDriver_LayDown && (job.workGiverDef != null || job.playerForced);

    protected virtual int SleepDelay => 600;

    private void Sleep(Job job, bool initial)
    {
        if (IsSleepJob(job) && Pawn.jobs.curDriver?.asleep == true)
        {
            idleNap = IdleSleep(job.def);
            if (asleepAt < 0 || napJob != job.loadID)
            {
                napJob = job.loadID;
                asleepAt = Now;
                sleepShown = initial;
                bed = job.targetA.Thing as Building_Bed;
            }
            bed ??= job.targetA.Thing as Building_Bed;
            if (!sleepShown && Now - asleepAt >= SleepDelay)
            {
                sleepShown = true;
                Offer(Asleep, followUp: true);
            }
            return;
        }

        if (!initial && asleepAt >= 0 && (bed == null || bed.Spawned && !bed.IsBurning())
            && Pawn.Awake() && !Pawn.IsBurning() && !InDanger && !Pawn.Drafted)
        {
            int slept = Now - asleepAt;
            if (job?.playerForced == true || idleNap && Working(job) && slept < 180)
                Offer(Pout, followUp: true);
            else if (idleNap || slept >= 300) Offer(Drowsy, followUp: true);
        }
        asleepAt = -1;
        bed = null;
    }

    private int normalMealUntil;

    private void Needs(Job job, bool initial)
    {
        bool low = CharacterNeeds.IsRecreationLow(Pawn);
        bool hungry = Hungry;
        bool sleepy = Tired;
        bool happy = Satisfied;
        if (initial)
        {
            // 旧档缺少计时字段时从入图开始观察，-1 表示这段需求已处理过。
            if (!low) boredAt = 0;
            else if (boredAt >= 0 && boredAt <= Now) boredAt = Now + 300;
            if (!hungry) hungryAt = 0;
            else if (hungryAt >= 0 && hungryAt <= Now) hungryAt = Now + 1250;
            tired = sleepy;
            satisfied = happy;
            return;
        }
        bool gettingFood = EatingJob(job);
        bool resting = Pawn.jobs?.curDriver is JobDriver_LayDown;
        if (!low) boredAt = 0;
        else if (gettingFood || job?.def.joyKind != null || resting)
        {
            if (boredAt > 0) boredAt = 0;
        }
        else if (boredAt == 0) boredAt = Now + 300;
        else if (boredAt > 0 && Now >= boredAt)
        {
            boredAt = -1;
            Offer(Bored, wait: 300, job: job?.loadID ?? -1);
        }
        if (!hungry) hungryAt = 0;
        else if (hungryAt == 0) hungryAt = Now + 1250;
        else if (hungryAt > 0 && Now >= hungryAt && !gettingFood && !resting)
        {
            hungryAt = -1;
            Offer(Pleading, wait: 300, job: job?.loadID ?? -1);
        }
        if (sleepy && !tired && Working(job)) Offer(Yawn);
        if (happy && !satisfied && Now >= mealMoodUntil)
            Offer(Smile, followUp: Now < normalMealUntil && lastDaily == Craving && lastDailyJob == lastMealJob, wait: 310);
        tired = sleepy;
        satisfied = happy;
    }
}
