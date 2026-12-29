using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Neiyu.Cultivation;
using RimWorld;
using Verse;
using Verse.AI;
using static MiliraXian.Characters.Neiyu.NeiyuReaction;

namespace MiliraXian.Characters.Neiyu;

// 天坠用静默自眩晕锁定施法者。必须在施加时区分来源，事后只剩持续时间。
[HarmonyPatch(typeof(StunHandler), nameof(StunHandler.StunFor))]
internal static class Patch_NeiyuStun
{
    private static void Prefix(StunHandler __instance, Thing instigator, bool showMote, out bool __state)
    {
        __state = __instance.parent is Pawn p && NeiyuEquipmentUtility.IsNeiyu(p)
            && (showMote || instigator != p) && !__instance.Stunned;
    }

    private static void Postfix(StunHandler __instance, bool __state)
    {
        if (__state && __instance.StunTicksLeft >= 15 && __instance.parent is Pawn p)
            CultivationService.State(p)?.Reactions.Offer(Dizzy);
    }
}

internal sealed partial class NeiyuReactions
{
    private int engagedUntil, bowUntil = -1;
    private int lastAimTick = -1, nextNeeds, boredAt, hungryAt, asleepAt = -1, napJob, chewJob = -1;
    private bool initialized, tired, satisfied, sleepShown;
    private Building_Bed bed;
    private List<Pawn> patients;
    private int checkUntil, wakeUntil = -1;
    private bool eating, badFood, fineMeal;
    private int lastMealJob = -1, mealMoodUntil, lastDailyJob = -1;

    internal void Spawned()
    {
        initialized = false;
        bowUntil = wakeUntil = -1;
        engagedUntil = interactionUntil = 0;
        speaker = null;
        bed = null;
        displayMap = null;
        pending = default;
        ClearVisit();
        patients = null;
        bereavedFor = null;
    }

    internal void Engage()
    {
        if (Now >= engagedUntil && !owner.InCombat) Offer(NeiyuReaction.Alert);
        JoinBattle();
        engagedUntil = Now + 600;
    }

    internal void Parried(bool perfect)
    {
        engagedUntil = Now + 600;
        if (perfect) Offer(Focus);
    }

    internal void BowHit() => bowUntil = Now + 1800;

    internal void SwitchForm(ThingDef before, ThingDef after, bool finale, bool unharmed)
    {
        if (finale) Offer(Victory);
        if (after.defName == "MX_Neiyu_Form_Weapon" && Fighting) Offer(Focus);
        if (before.defName != "MX_Neiyu_Form_Bow") return;
        if (!finale && unharmed && after.defName == "MX_Neiyu_Form_Flower" && Now <= bowUntil) Offer(Wink, wait: 240);
        bowUntil = -1;
    }

    internal void Prayer(int affected, List<Pawn> healed, bool serious)
    {
        if (affected == 0) Offer(StunnedSilent);
        else if (serious) Offer(Relief);
        else if (healed == null) RecordDecision(Relief, "祈生范围内有目标，但未治到重伤的同伴");
        patients = healed;
        checkUntil = Now + 600;
        if (patients != null) CheckPatients();
    }

    private void CheckPatients()
    {
        if (Now <= checkUntil && Pawn.Map == Find.CurrentMap && !Pawn.Downed)
        {
            foreach (Pawn patient in patients)
            {
                if (!patient.Spawned || patient.Map != Pawn.Map || patient.Dead || patient.Downed) continue;
                patients = null;
                Saved(patient);
                return;
            }
            return;
        }
        if (Now > checkUntil) RecordDecision(Relief, "祈生后未确认同伴站起");
        patients = null;
    }

    internal void WakeFromRecovery()
    {
        if (Pawn.Spawned && Pawn.Map == Find.CurrentMap && !InDanger && !Pawn.Drafted) wakeUntil = Now + 120;
    }

    private ThingDef dish, previousDish;
    private int repeats;

    internal void BeginMeal(ThingDef food)
    {
        eating = true;
        dish = food;
        badFood = food.defName == "MealNutrientPaste";
        fineMeal = food.defName is "Chocolate" or "InsectJelly" or "MealSurvivalPack";
    }

    internal void FinishMeal(float nutrition, bool grew, bool automaticStored)
    {
        eating = false;
        if (nutrition <= 0f) return;
        int job = Pawn.CurJob?.loadID ?? -1;
        if (job >= 0 && job == lastMealJob) return;
        lastMealJob = job;
        // 包装生存餐在原版也归入 MealSimple，霓羽特别喜欢它，不计入吃腻的次数。
        bool plain = !fineMeal && !badFood && dish?.ingestible?.preferability == FoodPreferability.MealSimple;
        repeats = plain ? (previousDish == dish ? repeats + 1 : 1) : 0;
        previousDish = dish;
        var face = badFood ? Disgust : grew ? Delicious : automaticStored ? Innocent
            : repeats >= 3 ? Disgust : fineMeal || plain ? Delicious : None;
        if (repeats >= 3) repeats = 0;
        if (face == Delicious && !grew && !fineMeal && !Rand.ChanceSeeded(.18f, Gen.HashCombineInt(Pawn.thingIDNumber, Now))) face = None;
        if (face == None)
        {
            normalMealUntil = Now + 30;
            return;
        }
        // 原版在 Ingested 返回之后才加饱食度，下一次需求采样不能再补一张微笑。
        mealMoodUntil = Now + 30;
        Offer(face, followUp: lastDaily == Craving && lastDailyJob == job && job >= 0, wait: 320);
    }

    // 只观察这位霓羽。短时状态按实际游戏刻计，需求无需逐刻查询。
    internal void Tick()
    {
        int now = Now;
        bool initial = !initialized;
        initialized = true;
        Retry();
        if (now >= interactionUntil) speaker = null;

        if (bereavedFor != null) ConfirmLoss();
        if (patients != null) CheckPatients();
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
            if (!initial && NeiyuThoughtUtility.IsHungry(Pawn) && !(lastDaily == Craving && lastDailyJob == job.loadID))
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
        && job.def != JobDefOf.Ingest && job.def != NeiyuTraitDefOf.MX_Neiyu_ExtraNutrition
        && Pawn.jobs.curDriver is not JobDriver_LayDown && (job.workGiverDef != null || job.playerForced);

    private void Sleep(Job job, bool initial)
    {
        if (IsSleepJob(job) && Pawn.jobs.curDriver?.asleep == true)
        {
            idleNap = job.def == NeiyuTraitDefOf.MX_Neiyu_IdleSleep;
            if (asleepAt < 0 || napJob != job.loadID)
            {
                napJob = job.loadID;
                asleepAt = Now;
                sleepShown = initial;
                bed = job.targetA.Thing as Building_Bed;
            }
            bed ??= job.targetA.Thing as Building_Bed;
            if (!sleepShown && Now - asleepAt >= (idleNap || Pawn.needs.comfort?.CurLevel >= .85f ? 60 : 300))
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
        bool low = NeiyuThoughtUtility.IsRecreationLow(Pawn);
        bool hungry = NeiyuThoughtUtility.IsHungry(Pawn);
        bool sleepy = NeiyuThoughtUtility.IsTired(Pawn);
        bool happy = NeiyuThoughtUtility.AreNeedsNormal(Pawn);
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
        if (happy && !satisfied && !NeiyuPowerBalance.PassivesDisabled && Now >= mealMoodUntil)
            Offer(Smile, followUp: Now < normalMealUntil && lastDaily == Craving && lastDailyJob == lastMealJob, wait: 310);
        tired = sleepy;
        satisfied = happy;
    }
}
