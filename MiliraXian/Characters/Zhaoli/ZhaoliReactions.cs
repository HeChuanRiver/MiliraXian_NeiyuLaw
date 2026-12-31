using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Common;
using MiliraXian.Characters.Common.Reactions;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using static MiliraXian.Characters.Common.Reactions.ReactionFace;

namespace MiliraXian.Characters.Zhaoli;

// 随已有的因果 Hediff 加载。即使封印了战斗能力，日常反应仍然有效。
public sealed class HediffCompProperties_ZhaoliReactions : HediffCompProperties
{
    public HediffCompProperties_ZhaoliReactions() => compClass = typeof(HediffComp_ZhaoliReactions);
}

public sealed class HediffComp_ZhaoliReactions : HediffComp
{
    private ZhaoliReactions reactions;
    internal ZhaoliReactions Reactions => reactions ??= new ZhaoliReactions(this);
    public override void CompExposeData() => Reactions.ExposeData("zl");
    public override void Notify_Spawned() => Reactions.Spawned();

    public override void CompPostPostAdd(DamageInfo? dinfo)
    {
        base.CompPostPostAdd(dinfo);
        if (Pawn.Spawned) Reactions.Spawned();
    }

    public override void CompPostPostRemoved()
    {
        Pawn.Map?.GetComponent<MapComponent_ReactionBubbles>().Forget(Pawn);
        base.CompPostPostRemoved();
    }

    public override void CompPostTick(ref float severityAdjustment)
    {
        if (Pawn.Spawned && !Pawn.Dead && Pawn.Faction == Faction.OfPlayer && ZhaoliKarmaUtility.IsZhaoli(Pawn))
            Reactions.Tick();
    }

    public override IEnumerable<Gizmo> CompGetGizmos()
    {
        if (Prefs.DevMode && DebugSettings.ShowDevGizmos && Pawn.Faction == Faction.OfPlayer && ZhaoliKarmaUtility.IsZhaoli(Pawn))
            yield return Reactions.DebugCommand();
    }

    public override void Notify_PawnPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
    {
        if (totalDamageDealt <= 0 || Pawn.Faction != Faction.OfPlayer) return;
        Reactions.ExplosionHit(dinfo);
        if (PawnReactions.DirectHit(Pawn, dinfo)) Reactions.HitBy(dinfo.Instigator);
    }

    public override void Notify_PawnUsedVerb(Verb verb, LocalTargetInfo target)
    {
        if (Pawn.Faction == Faction.OfPlayer && target.Pawn is { Dead: false, Downed: false } enemy && enemy.HostileTo(Pawn))
            Reactions.Engage();
    }
}

[StaticConstructorOnStartup]
internal sealed partial class ZhaoliReactions(HediffComp_ZhaoliReactions owner) : PawnReactions
{
    private static readonly Texture2D[] Icons = ReactionTextures.Load("MiliraXianZhaoli/UI/Reactions/ZL");
    protected override Texture2D[] Faces => Icons;
    protected override Pawn Pawn => owner.Pawn;
    internal static ZhaoliReactions Get(Pawn pawn) =>
        ZhaoliKarmaUtility.IsZhaoli(pawn) && pawn.Faction == Faction.OfPlayer
            ? ZhaoliKarmaUtility.GetKarmaHediff(pawn)?.GetComp<HediffComp_ZhaoliReactions>()?.Reactions : null;

    protected override bool Dormant => ZhaoliKarmaUtility.IsDormant(Pawn);
    internal override bool ExternalStun(Thing instigator, bool showMote) => showMote && instigator != Pawn;
    protected override bool RetryCraving => false;
    protected override bool ReactToIllness => false;
    protected override bool ComplainWhenNeglected => false;
    protected override bool TrackSkillLevels => false;
    protected override int IdleDelay => 900;
    protected override int DraftWindow => 600;
    protected override ReactionFace NearbyThreat => ReactionFace.Alert;
    protected override bool OnceADay(ReactionFace face, int other) =>
        face == HeartEyes || face == Curious && other == -1 || face != Smile && base.OnceADay(face, other);
    protected override int Interval(ReactionFace face) => face switch
    {
        Ouch => 60, Angry or Startled => 600, Smile or Relief => 300, _ => base.Interval(face)
    };

    private int lastTended = -300;
    private int researchJob = -1;
    private int lastRequest = -600;
    private bool chocolate, starving, fed;
    private int noTableAt = -1;
    private Pawn feeder;

    protected override void ResetVisit()
    {
        feeder = missedTarget = sacrifice = null;
        lockUntil = multiHitAt = casualtyAt = 0;
        treated.Clear();
        lastTended = -300;
        researchJob = -1;
        sleeping = false;
        lastWound = 0;
    }

    protected override int CravingChance(Job job)
    {
        ThingDef food = job.targetA.Thing?.def;
        return food != null && SpecialFood(food) ? 100 : Hungry ? 40 : 0;
    }

    protected override bool SpecialFood(ThingDef food) => food.defName == "Chocolate" ||
        food.ingestible?.preferability is FoodPreferability.MealFine or FoodPreferability.MealLavish;

    protected override void BeginFood(ThingDef food)
    {
        chocolate = food.defName == "Chocolate";
        starving = Pawn.needs.food?.CurCategory is HungerCategory.UrgentlyHungry or HungerCategory.Starving;
        fed = Pawn.needs.food?.CurLevelPercentage >= .8f;
        feeder = Attendant<JobDriver_FoodFeedPatient>();
    }

    private Pawn Attendant<T>() where T : JobDriver
    {
        if (!Pawn.Spawned) return null;
        foreach (var cell in GenRadial.RadialCellsAround(Pawn.Position, 2f, true))
        {
            if (!cell.InBounds(Pawn.Map)) continue;
            Pawn other = cell.GetFirstPawn(Pawn.Map);
            if (other != null && other != Pawn && other.jobs?.curDriver is T &&
                (other.CurJob.targetA.Pawn == Pawn || other.CurJob.targetB.Pawn == Pawn)) return other;
        }
        return null;
    }

    protected override ReactionFace MealResult(bool plain, bool fine, bool repeated, float nutrition)
    {
        if (feeder != null)
        {
            CaredFor(feeder);
            return None;
        }
        if (chocolate && fed) return Innocent;
        if (repeated && Chance(35)) return Disgust;
        if (noTableAt == Now && Chance(30)) return Awkward;
        if (fine || starving && Pawn.needs.food.CurLevel + nutrition >= Pawn.needs.food.MaxLevel * .8f) return Delicious;
        return plain && Chance(20) ? Delicious : None;
    }

    private bool Chance(int percent) => Rand.ChanceSeeded(percent / 100f, Gen.HashCombineInt(Pawn.thingIDNumber, Now));

    protected override void StartedJob(Job job)
    {
        if (job.def.defName == "Research")
            researchJob = job.loadID;
    }

    protected override void WorkOrder(JobDef previous, JobDef next, int elapsed)
    {
        if (!PeacefulOrders || previous == JobDefOf.Rescue || previous == JobDefOf.TendPatient || previous == JobDefOf.BeatFire)
            workChanges = default;
        else if (previous != null && previous != next && workChanges.Record(Now, DraftWindow))
            Offer(Doubt, followUp: true);
        else if (!Serious(Pawn) && HealthAIUtility.ShouldBeTendedNowByPlayer(Pawn) &&
            (Now - lastTended < 300 || Attendant<JobDriver_TendPatient>() != null))
            Offer(Innocent);
    }

    protected override bool RelationshipFormed(Pawn other, PawnRelationDef relation) =>
        Pawn.relations.DirectRelationExists(relation, other);

    private bool Family(Pawn person) => person.RaceProps.Animal
        ? Pawn.relations.DirectRelationExists(PawnRelationDefOf.Bond, person)
        : person.RaceProps.Humanlike && (Partner(person) || Pawn.relations.DirectRelationExists(PawnRelationDefOf.Parent, person)
            || Pawn.relations.DirectRelationExists(PawnRelationDefOf.Child, person)
            || PawnRelationDefOf.Sibling.Worker.InRelation(Pawn, person));

    protected override bool CloseTo(Pawn person) => person != null && (Family(person) ||
        person.RaceProps.Humanlike && Pawn.relations.OpinionOf(person) >= 60);

    protected override void Reunited(Pawn love, bool caravan) => Offer(HeartEyes, love.thingIDNumber, wait: 320);

    protected override void Talk(Pawn other, bool initiated, bool deep)
    {
        if (other.InMentalState || other.Downed || Serious(other)) return;
        int id = other.thingIDNumber;
        if (Partner(other))
            Offer(initiated ? Kiss : HeartEyes, id, percent: deep ? 100 : 30, wait: 310);
        else if (!initiated && RecentlyTreated(other))
            Offer(Chance(30) ? Wink : Smile, id, wait: 310);
        else if (!familiar.Contains(id) && Pawn.IsFreeColonist && other.IsFreeColonist)
            Offer(Curious, id, wait: 310);
        else if (deep && !initiated && Pawn.relations.OpinionOf(other) >= 60 && Chance(25))
            Offer(Blush, id, wait: 310);
        else if (deep && Pawn.relations.OpinionOf(other) >= 20)
            Offer(initiated ? Laugh : Giggle, id, percent: 65, wait: 310);
        else base.Talk(other, initiated, deep);
    }

    protected override void SharedJoy(Pawn other)
    {
        if (!other.Spawned || other.Dead || other.Downed || other.Map != Pawn.Map || !(other.needs?.joy?.CurLevel > partnerJoy)) return;
        if (Partner(other)) Offer(Nuzzle, other.thingIDNumber, wait: 310);
        else if (Pawn.relations.OpinionOf(other) >= 20)
            Offer(playmateJoined ? Wink : Laugh, other.thingIDNumber, wait: 310);
    }

    protected override void Slighted(Pawn other) => Offer(Pout, other.thingIDNumber);
    protected override ReactionFace FirstInsult(Pawn other) => Pawn.relations.OpinionOf(other) >= 20 ||
        familiar.Contains(other.thingIDNumber) ? HurtFeelings : Pout;

    internal override void Remember(Thought_Memory memory)
    {
        switch (memory.def.defName)
        {
            case "AteWithoutTable": noTableAt = Now; return;
            case "RebuffedMyRomanceAttempt": Offer(HurtFeelings); return;
            case "RescuedMe" or "RescuedMeByOfferingHelp" when Serious(Pawn):
                Care(HurtFeelings, memory.otherPawn);
                return;
            case "PawnWithGoodOpinionDied" when CloseTo(memory.otherPawn):
                bereavedFor = memory.otherPawn;
                return;
        }
        base.Remember(memory);
    }

    internal void MissingKarma()
    {
        if (Now - lastRequest < 600) return;
        lastRequest = Now;
        Offer(Pleading, use: Scene.Treatment, wait: 120);
    }
}

[HarmonyPatch(typeof(QualityUtility), nameof(QualityUtility.SendCraftNotification))]
internal static class Patch_ZhaoliCrafted
{
    private static void Postfix(Thing thing, Pawn worker)
    {
        if (ZhaoliReactions.Get(worker) is not { } reactions || !thing.TryGetQuality(out var quality)) return;
        if (quality >= QualityCategory.Excellent) reactions.InsightMoment();
        else if (quality <= QualityCategory.Poor) reactions.Offer(Awkward, wait: 180);
    }
}

// 原版禁用的指令不会进入施法流程。只在实际点击且拒绝原因正是资源不足时回应。
public sealed class Command_ZhaoliTreatment(Ability ability, Pawn pawn) : Command_Ability(ability, pawn)
{
    protected override GizmoResult GizmoOnGUIInt(Rect butRect, GizmoRenderParms parms)
    {
        bool clicked = Event.current.type == EventType.MouseDown && Event.current.button == 0 && Mouse.IsOver(butRect);
        GizmoResult result = base.GizmoOnGUIInt(butRect, parms);
        if (clicked && Disabled && Ability.CompOfType<CompAbilityEffect_CastResource>() is { } cost
            && cost.GizmoDisabled(out string reason) && reason == disabledReason)
            ZhaoliReactions.Get(Ability.pawn)?.MissingKarma();
        return result;
    }
}
