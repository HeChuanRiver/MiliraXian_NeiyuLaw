using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using static MiliraXian.Characters.Common.Reactions.ReactionFace;

namespace MiliraXian.Characters.Common.Reactions;

internal abstract partial class PawnReactions
{
    private int observedJob, jobSince, workSince, idleSince, fatigueSince, hungrySince;
    private JobDef work;
    private bool idleNap, hadJoy, wasEating, wasIdle, night, cheerful, comfortable;
    private float joyStart;
    private ThingDef activity;
    private Pawn playmate;
    protected bool playmateJoined;
    protected float partnerJoy;
    private int nextReview, recoverySmile, recoveringUntil, nextInsight;
    private bool wasIll, wasDizzy, spent;
    private readonly Dictionary<SkillDef, int> levels = new();

    protected bool EatingJob(Job job) => job != null &&
        (job.def == JobDefOf.Ingest || ExtraMeal(job.def));
    private bool IsSleepJob(Job job) => job != null &&
        (job.def == JobDefOf.LayDown || IdleSleep(job.def));

    protected virtual bool TrackSkillLevels => true;
    protected virtual int IdleDelay => 1200;

    private void ClearVisit()
    {
        work = null;
        playmate = null;
        idleSince = fatigueSince = hungrySince = recoverySmile = nextReview = 0;
        battleSince = standSince = lastContact = safeUntil = nextDanger = nextVisits = 0;
        draftChanges = workChanges = default;
        close = targeted = false;
        raid = participated = false;
        activity = null;
        previousDish = null;
        repeats = 0;
        visitors.Clear();
        levels.Clear();
        careUntil = 0;
        patientChecks.Clear();
    }

    protected virtual int CravingChance(Job job) => ExtraMeal(job.def) || Hungry ||
        job.targetA.Thing?.def.ingestible?.preferability == FoodPreferability.MealLavish ? 100 : 0;

    protected virtual void WorkOrder(JobDef previous, JobDef next, int elapsed)
    {
        if (previous == next && elapsed > 120) Offer(Doubt, followUp: true);
    }

    protected virtual void StartedJob(Job job) { }

    private void ChangedJob(Job job, bool initial)
    {
        var def = job?.def;
        int now = Now;
        bool newOrder = job?.playerForced == true && !InDanger && !Pawn.Drafted;
        if (!initial && newOrder && (hadJoy || wasEating && lastMealJob != observedJob))
            Offer(Pout, followUp: true);
        else if (!initial && hadJoy && now - jobSince >= 300 && Pawn.needs.joy?.CurLevel > joyStart)
        {
            if (playmate != null) SharedJoy(playmate);
            else Offer(Smile, percent: 45, wait: 300);
        }
        bool isWork = Working(job);
        if (!initial && newOrder && isWork) WorkOrder(work, def, now - jobSince);
        if (!initial && job != null) StartedJob(job);
        if (!isWork || work != def) workSince = now;
        work = isWork ? def : null;
        wasIdle = !Pawn.Drafted && (job == null || def.isIdle);
        if (!wasIdle) idleSince = 0;
        else if (idleSince == 0) idleSince = now;
        jobSince = now;
        observedJob = job?.loadID ?? -1;
        wasEating = EatingJob(job);
        hadJoy = !wasEating && def?.joyKind != null && def.defName is not ("VisitGrave" or "Pray");
        joyStart = Pawn.needs.joy?.CurLevel ?? 0f;
        playmate = null;
        activity = null;
        if (initial || job == null || InDanger || Pawn.Drafted) return;
        if (wasEating)
        {
            int chance = CravingChance(job);
            if (chance > 0) Offer(Craving, followUp: lastDaily == Pleading, percent: chance, wait: 300, job: observedJob);
        }
        else if (IdleSleep(def) && !Tired)
            Offer(Pawn.needs.rest?.CurLevelPercentage >= .95f ? Innocent : Wink, use: Scene.Idle,
                followUp: lastDaily == Bored, wait: 150, job: observedJob);
        else if (def == JobDefOf.LayDown && Tired)
        {
            if (job.targetA.Thing == null) Offer(Pleading);
            else Offer(Yawn, percent: 55);
        }
    }

    protected virtual bool ReactToIllness => true;
    protected virtual bool ComplainWhenNeglected => true;

    // 每 15 刻看一次自己的需求，技能、疾病和周围的交互另用较慢的频率。
    private void Observe(Job job, bool initial)
    {
        int now = Now;
        bool tiredNow = Tired;
        bool hungryNow = Hungry;
        if (ComplainWhenNeglected && tiredNow && !IsSleepJob(job) && !Pawn.Drafted && !InDanger)
        {
            if (fatigueSince == 0) fatigueSince = now;
            else if (now - fatigueSince >= 5000) { fatigueSince = int.MaxValue; Offer(HurtFeelings, -1); }
        }
        else fatigueSince = 0;
        if (ComplainWhenNeglected && hungryNow && !wasEating && !Pawn.Drafted && !InDanger)
        {
            if (hungrySince == 0) hungrySince = now;
            else if (now - hungrySince >= 5000) { hungrySince = int.MaxValue; Offer(HurtFeelings, -1); }
        }
        else hungrySince = 0;
        if (wasIdle && idleSince > 0 && now - idleSince >= IdleDelay)
        {
            idleSince = -1;
            Offer(Bored);
        }
        if (work != null && now - workSince >= 5000)
        {
            workSince = now;
            Offer(tiredNow || GenLocalDate.HourOfDay(Pawn) < 5 ? Yawn : Bored);
        }
        if (recoverySmile > 0 && now >= recoverySmile && (displayMap == null || now >= recoveringUntil))
        {
            recoverySmile = 0;
            if (!InDanger && !Pawn.Drafted) Offer(Relief);
        }
        if (!initial && now < nextReview) return;
        nextReview = now + 90;
        ReviewSpecial();
        ReviewBattle(initial);
        ReviewPeople();
        bool isNight = GenLocalDate.HourOfDay(Pawn) is < 5 or >= 23;
        if (!initial && work != null && isNight && !night) Offer(Yawn);
        night = isNight && work != null;
        bool high = Pawn.needs.mood?.CurLevelPercentage >= .9f;
        bool comfy = Pawn.needs.comfort?.CurLevelPercentage >= .9f && (hadJoy || wasIdle);
        if (!initial && (high && !cheerful || comfy && !comfortable) && now >= mealMoodUntil) Offer(Smile, wait: 300);
        cheerful = high;
        comfortable = comfy;
        if (hadJoy && Pawn.needs.joy?.CurLevel > joyStart) ObserveJoy(job);
        bool poison = Pawn.health.hediffSet.HasHediff(HediffDefOf.FoodPoisoning);
        bool dizzy = Pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness) < .55f
            || poison && Pawn.CurJobDef == JobDefOf.Vomit;
        if (!initial && poison && !wasIll) Offer(Disgust);
        if (ReactToIllness && !initial && dizzy && !wasDizzy && !Dormant)
            Offer(Dizzy, use: Scene.Illness);
        if (!initial && Pawn.needs.rest?.CurLevelPercentage < .1f && !spent && Pawn.Awake()) Offer(Exhausted);
        spent = Pawn.needs.rest?.CurLevelPercentage < .1f;
        wasDizzy = dizzy;
        wasIll = poison;
        if (!TrackSkillLevels || Pawn.skills == null) return;
        foreach (var skill in Pawn.skills.skills)
        {
            if (levels.TryGetValue(skill.def, out int old) && skill.levelInt > old) InsightMoment();
            levels[skill.def] = skill.levelInt;
        }
    }

    internal void InsightMoment()
    {
        if (Now < nextInsight) return;
        nextInsight = Now + 1200;
        Offer(Insight, use: Fighting ? Scene.Battle : Scene.Normal, wait: 180);
    }

    private void ObserveJoy(Job job)
    {
        if (job?.targetA.Thing is not Building building) return;
        if (!tried.Contains(building.def) && activity != building.def)
        {
            activity = building.def;
            Offer(Curious, wait: 300, job: observedJob);
        }
        if (playmate != null || job.def.joyMaxParticipants < 2) return;
        // 只看正在共用同一件娱乐设施的邻座。
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(building.Position, 4f, true))
        {
            if (!cell.InBounds(Pawn.Map) || cell.GetFirstPawn(Pawn.Map) is not { } other || other == Pawn
                || other.CurJobDef != job.def || other.CurJob.targetA.Thing != building || !other.IsFreeColonist) continue;
            playmate = other;
            playmateJoined = other.CurJob.startTick > jobSince;
            partnerJoy = other.needs?.joy?.CurLevel ?? 0f;
            break;
        }
    }
}
