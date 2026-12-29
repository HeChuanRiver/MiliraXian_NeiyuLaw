using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Mingyuan;
using MiliraXian.Characters.Neiyu.Cultivation;
using MiliraXian.Characters.QingHe;
using RimWorld;
using Verse;
using static MiliraXian.Characters.Neiyu.NeiyuReaction;

namespace MiliraXian.Characters.Neiyu;

// 原版先赋予双方记忆，再决定斗殴与关系变化。等互动成功返回后才按结果选图。
[HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith))]
internal static class Patch_NeiyuInteraction
{
    private static void Postfix(Pawn ___pawn, Pawn recipient, InteractionDef intDef, bool __result)
    {
        if (!__result || Current.ProgramState != ProgramState.Playing) return;
        CultivationService.State(___pawn)?.Reactions.Interacted(intDef, recipient, true);
        CultivationService.State(recipient)?.Reactions.Interacted(intDef, ___pawn, false);
    }
}

// 合并记忆也会刷新原有条目的年龄。未通过原版条件的记忆不能作为吃饭或社交的依据。
[HarmonyPatch(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory),
    new[] { typeof(Thought_Memory), typeof(Pawn) })]
internal static class Patch_NeiyuMemory
{
    private static void Postfix(MemoryThoughtHandler __instance, Thought_Memory newThought)
    {
        if (newThought?.pawn is not { Spawned: true } p || Current.ProgramState != ProgramState.Playing
            || CultivationService.State(p) is not { } state) return;
        foreach (Thought_Memory memory in __instance.Memories)
        {
            if (memory.def != newThought.def || memory.age != 0 || memory.otherPawn != newThought.otherPawn) continue;
            if (!ThoughtUtility.ThoughtNullified(p, memory.def)) state.Reactions.Remember(memory);
            break;
        }
    }
}

// 使用原版倒地和死亡共用的通知，只在事发时找附近的目击者。
[HarmonyPatch(typeof(PawnDiedOrDownedThoughtsUtility), nameof(PawnDiedOrDownedThoughtsUtility.TryGiveThoughts),
    new[] { typeof(Pawn), typeof(DamageInfo?), typeof(PawnDiedOrDownedThoughtsKind) })]
internal static class Patch_NeiyuWitness
{
    private static void Postfix(Pawn victim, DamageInfo? dinfo, PawnDiedOrDownedThoughtsKind thoughtsKind)
    {
        if (thoughtsKind is not (PawnDiedOrDownedThoughtsKind.Died or PawnDiedOrDownedThoughtsKind.Downed)
            || Current.ProgramState != ProgramState.Playing || victim?.MapHeld is not { } map
            || victim.Faction is not { } faction || faction != Faction.OfPlayer
            && faction.RelationKindWith(Faction.OfPlayer) != FactionRelationKind.Ally) return;
        Witnesses(victim, map, thoughtsKind == PawnDiedOrDownedThoughtsKind.Died, dinfo?.Instigator);
    }

    internal static void Witnesses(Pawn victim, Map map, bool died, Thing attacker)
    {
        foreach (Pawn observer in map.mapPawns.FreeColonistsSpawned)
        {
            if (observer == victim || !NeiyuEquipmentUtility.IsNeiyu(observer) || observer.Downed || !observer.Awake()
                || observer.Position.DistanceToSquared(victim.PositionHeld) > 144
                || !observer.health.capacities.CapableOf(PawnCapacityDefOf.Sight)
                || !GenSight.LineOfSight(observer.Position, victim.PositionHeld, map)) continue;
            CultivationService.State(observer)?.Reactions.Witness(victim, died, attacker?.HostileTo(observer) == true);
        }
    }
}

internal sealed partial class NeiyuReactions
{
    private int memoryTick = -1, memoryPartner, relationTick = -1, relationPartner;
    private ThoughtDef socialMemory;
    private PawnRelationDef newRelation;
    private Pawn bereavedFor;
    private readonly Dictionary<int, (int tick, bool angry)> insults = new();

    private int disturbedAt = -5000;
    internal void Witness(Pawn victim, bool died, bool attacked)
    {
        quietUntil = Now + 600;
        if (died)
        {
            if (MX_QHCharacterUtility.IsQinghe(victim) || victim.RaceProps.Humanlike && Pawn.relations.OpinionOf(victim) >= 60)
                bereavedFor = victim;
        }
        else if (victim.RaceProps.Humanlike)
        {
            if (CloseTo(victim)) WatchPatient(victim);
            if (attacked || MX_QHCharacterUtility.IsQinghe(victim)) Offer(Angry);
        }
    }

    internal void RelationAdded(Pawn other, PawnRelationDef def)
    {
        if (def == PawnRelationDefOf.Bond && other.RaceProps.Animal && other.Spawned && other.Map == Pawn.Map)
            Offer(Nuzzle, wait: 300);
        if (def != PawnRelationDefOf.Lover && def != PawnRelationDefOf.Fiance) return;
        relationTick = Now;
        relationPartner = other.thingIDNumber;
        newRelation = def;
    }

    internal void Remember(Thought_Memory memory)
    {
        if (memory.def.showBubble) interactionUntil = Now + 111;
        switch (memory.def.defName)
        {
            case "AteKibble" or "AteRawFood" or "AteRottenFood":
                if (eating) badFood = true;
                break;
            case "AteFineMeal" or "AteLavishMeal":
                if (eating) fineMeal = true;
                break;
            case "AttendedParty": Offer(Laugh, wait: 300); break;
            case "GotMarried": Offer(HappyTears); break;
            case "GotSomeLovin": Care(HeartEyes, memory.otherPawn); break;
            case "RescuedMe" or "RescuedMeByOfferingHelp":
                Care(memory.otherPawn != null && Partner(memory.otherPawn) ? HeartEyes : Blush, memory.otherPawn);
                break;
            case "SleepDisturbed":
                if (Now - disturbedAt < 2500) Care(HurtFeelings, null);
                disturbedAt = Now;
                break;
            case "PawnWithGoodOpinionDied" or "KnowColonistDied":
                if (memory.otherPawn != null && MX_QHCharacterUtility.IsQinghe(memory.otherPawn)) bereavedFor = memory.otherPawn;
                break;
            case "PawnWithGoodOpinionLost" or "MyLoverLost" or "MyFianceLost" or "MyHusbandLost" or "MyWifeLost"
                or "MyFatherLost" or "MyMotherLost" or "MySonLost" or "MyDaughterLost" or "MyBrotherLost" or "MySisterLost":
                if (memory.otherPawn != null) missing.Add(memory.otherPawn.thingIDNumber);
                break;
            case "Slighted" or "Insulted" or "KindWords" or "Nuzzled":
                socialMemory = memory.def;
                memoryTick = Now;
                memoryPartner = memory.otherPawn?.thingIDNumber ?? -1;
                break;
            case "RebuffedMyRomanceAttempt" or "FailedRomanceAttemptOnMe":
                Offer(Awkward);
                break;
            case "RejectedMyProposal" or "BrokeUpWithMe":
                Offer(HurtFeelings);
                break;
            case "MyLoverDied" or "MyHusbandDied" or "MyWifeDied" or "MyFianceDied" or "MyFianceeDied"
                or "MySonDied" or "MyDaughterDied" or "MyFatherDied" or "MyMotherDied" or "MyBrotherDied"
                or "MySisterDied" or "MyHalfSiblingDied" or "MyGrandparentDied" or "MyGrandchildDied" or "BondedAnimalDied":
                // 原版有时在 SetDead 之前发记忆，等死亡拦截、重生登记都结束再确认。
                bereavedFor = memory.otherPawn;
                break;
        }
    }

    private void ConfirmLoss()
    {
        Pawn lost = bereavedFor;
        bereavedFor = null;
        if (lost.Dead && Current.Game.GetComponent<GameComponent_MingyuanRebirth>()?.IsPending(lost) != true)
            Offer(Sob);
    }

    internal void Interacted(InteractionDef interaction, Pawn other, bool initiated)
    {
        if (!Pawn.Spawned || Pawn.Faction != Faction.OfPlayer || other?.Map != Pawn.Map) return;
        interactionUntil = Now + 150;
        speaker = initiated ? Pawn : other;
        int id = other.thingIDNumber;
        bool received = !initiated && memoryTick == Now && memoryPartner == id && interaction.recipientThought == socialMemory;
        if (Pawn.MentalStateDef == MentalStateDefOf.SocialFighting)
        {
            if (!initiated && interaction.defName is "Insult" or "Slight") Insult(id, true);
            return;
        }
        switch (interaction.defName)
        {
            case "Slight" when received: Offer(Doubt, id); break;
            case "Insult" when received: Insult(id, false); break;
            case "KindWords" when received: Offer(Blush, id); break;
            case "Nuzzle" when !initiated && memoryTick == Now && socialMemory?.defName == "Nuzzled":
                Offer(Nuzzle);
                break;
            case "RomanceAttempt" when relationTick == Now && relationPartner == id && newRelation == PawnRelationDefOf.Lover:
                Offer(HeartEyes);
                break;
            case "MarriageProposal" when relationTick == Now && relationPartner == id && newRelation == PawnRelationDefOf.Fiance:
                Offer(HappyTears);
                break;
            case "AnimalChat" or "TameAttempt" or "TrainAttempt" when other.RaceProps.Animal:
                if (Pawn.relations.DirectRelationExists(PawnRelationDefOf.Bond, other)) Offer(Nuzzle, wait: 300);
                else if (!familiar.Contains(id)) Offer(Curious, id, wait: 300);
                else if (interaction == InteractionDefOf.AnimalChat) Offer(Nuzzle, percent: 40);
                break;
            case "Chitchat" or "DeepTalk":
                Talk(other, initiated, interaction == InteractionDefOf.DeepTalk);
                break;
            default:
                if (initiated && MX_QHCharacterUtility.IsQinghe(other) &&
                    (interaction.defName.StartsWith("Lesson", System.StringComparison.Ordinal) || interaction.defName == "OccultTeaching"))
                    Offer(Smile, wait: 300);
                break;
        }
    }

    private bool Partner(Pawn other) => LovePartnerRelationUtility.LovePartnerRelationExists(Pawn, other);

    private void Talk(Pawn other, bool initiated, bool deep)
    {
        if (other.InMentalState || other.Downed || other.health.summaryHealth.SummaryHealthPercent < .5f) return;
        int id = other.thingIDNumber;
        if (Partner(other))
        {
            Offer(Kiss, id, percent: deep ? 60 : 35, wait: 300);
            return;
        }
        if (!deep && Pawn.IsFreeColonist && other.IsFreeColonist && !familiar.Contains(id))
        {
            Offer(Curious, id, wait: 310);
            return;
        }
        bool student = MX_QHCharacterUtility.IsQinghe(other);
        int opinion = Pawn.relations.OpinionOf(other);
        if (opinion < (student ? 0 : 20)) return;
        if (student && !deep)
        {
            Offer(initiated ? Nuzzle : Giggle, id, percent: 65, wait: 300);
            return;
        }
        if (!student && deep && opinion >= 60 && Rand.ChanceSeeded(.3f, Gen.HashCombineInt(Now, id)))
            Offer(Blush, id, wait: 300);
        else Offer(initiated ? Laugh : Giggle, id, percent: student ? 100 : deep ? 65 : 30, wait: 300);
    }

    private void SharedJoy(Pawn other)
    {
        if (!other.Spawned || other.Dead || other.Downed || other.Map != Pawn.Map) return;
        Offer(Partner(other) ? Kiss : Laugh, other.thingIDNumber, wait: 300);
    }

    private void Insult(int id, bool fight)
    {
        foreach (int key in insults.Keys)
            if (Now - insults[key].tick > 2500) insults.Remove(key);
        if (!insults.TryGetValue(id, out var last))
        {
            insults[id] = (Now, fight);
            Offer(fight ? Angry : HurtFeelings, id);
        }
        else if (!last.angry)
        {
            insults[id] = (Now, true);
            Offer(Angry, id);
        }
    }
}
