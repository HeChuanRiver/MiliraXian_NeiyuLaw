using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Neiyu.Cultivation;
using MiliraXian.Characters.QingHe;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using static MiliraXian.Characters.Neiyu.NeiyuReaction;

namespace MiliraXian.Characters.Neiyu;

// 原版的治疗记录会在一次实际包扎完成后递增。区分提前返回、治疗自己和帮助别人。
[HarmonyPatch(typeof(TendUtility), nameof(TendUtility.DoTend))]
internal static class Patch_NeiyuCare
{
    private static void Prefix(Pawn doctor, Pawn patient, out (int count, bool serious) __state)
    {
        __state = (-1, false);
        if (doctor == null || doctor == patient || patient?.records == null ||
            !NeiyuEquipmentUtility.IsNeiyu(doctor) && !NeiyuEquipmentUtility.IsNeiyu(patient)) return;
        __state = (patient.records.GetAsInt(RecordDefOf.TimesTendedTo), NeiyuReactions.Serious(patient));
    }

    private static void Postfix(Pawn doctor, Pawn patient, (int count, bool serious) __state)
    {
        if (__state.count < 0 || patient.records.GetAsInt(RecordDefOf.TimesTendedTo) <= __state.count || patient.Dead) return;
        CultivationService.State(patient)?.Reactions.Care(Blush, doctor);
        if (__state.serious && !patient.HostileTo(doctor)) CultivationService.State(doctor)?.Reactions.Treated(patient);
    }
}

[HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
internal static class Patch_NeiyuResearch
{
    private static void Postfix(Pawn researcher)
    {
        if (researcher != null) CultivationService.State(researcher)?.Reactions.InsightMoment();
    }
}

[HarmonyPatch(typeof(CompFoodPoisonable), nameof(CompFoodPoisonable.Notify_RecipeProduced))]
internal static class Patch_NeiyuBadCooking
{
    private static void Postfix(CompFoodPoisonable __instance, Pawn pawn)
    {
        if (__instance.PoisonPercent > 0f && __instance.Cause is FoodPoisonCause.FilthyKitchen or FoodPoisonCause.IncompetentCook)
            CultivationService.State(pawn)?.Reactions.Offer(Awkward);
    }
}

[HarmonyPatch(typeof(Recipe_Surgery), "CheckSurgeryFail")]
internal static class Patch_NeiyuFailedSurgery
{
    private static void Postfix(Pawn surgeon, Pawn patient, bool __result)
    {
        if (__result && !patient.Dead) CultivationService.State(surgeon)?.Reactions.Offer(Awkward);
    }
}

// 复用原版找食物和娱乐的结果，不为了画气泡再搜索一次地图。
[HarmonyPatch(typeof(JobGiver_GetFood), "TryGiveJob")]
internal static class Patch_NeiyuNoFood
{
    private static void Postfix(JobGiver_GetFood __instance, Pawn pawn, Job __result)
    {
        if (__result == null && NeiyuEquipmentUtility.IsNeiyu(pawn) && NeiyuThoughtUtility.IsHungry(pawn)
            && __instance.GetPriority(pawn) > 0f)
            CultivationService.State(pawn)?.Reactions.UnmetNeed();
    }
}

[HarmonyPatch(typeof(JobGiver_GetJoy), "TryGiveJob")]
internal static class Patch_NeiyuNoJoy
{
    private static void Postfix(Pawn pawn, Job __result)
    {
        if (__result == null && NeiyuEquipmentUtility.IsNeiyu(pawn) && pawn.needs?.joy?.CurLevelPercentage < .15f)
            CultivationService.State(pawn)?.Reactions.UnmetNeed();
    }
}

internal sealed partial class NeiyuReactions
{
    private readonly Dictionary<Pawn, int> patientChecks = new();
    private readonly Dictionary<int, bool> visitors = new();
    private int nextVisits, careUntil, caregiver, nextRequest;
    private NeiyuReaction careFace;

    internal void UnmetNeed()
    {
        if (Now < nextRequest || EatingJob(Pawn.CurJob) || IsSleepJob(Pawn.CurJob) || Pawn.Drafted) return;
        nextRequest = Now + 1200;
        Offer(Pleading);
    }

    internal static bool Serious(Pawn patient) => patient.Downed ||
        patient.health.summaryHealth.SummaryHealthPercent <= .55f || patient.health.hediffSet.BleedRateTotal >= .5f;

    private bool CloseTo(Pawn person) => Partner(person) || MX_QHCharacterUtility.IsQinghe(person)
        || Pawn.relations.OpinionOf(person) >= 60 || Pawn.relations.DirectRelationExists(PawnRelationDefOf.Parent, person)
        || Pawn.relations.DirectRelationExists(PawnRelationDefOf.Child, person);

    internal void Care(NeiyuReaction face, Pawn other)
    {
        if (careUntil > Now && careFace is HeartEyes or HappyTears) return;
        careFace = face;
        caregiver = other?.thingIDNumber ?? 0;
        careUntil = Now + 15000;
    }

    internal void Treated(Pawn patient)
    {
        if (patient.Downed && CloseTo(patient)) WatchPatient(patient);
        Offer(Relief, wait: 150);
    }

    private void WatchPatient(Pawn patient) => patientChecks[patient] = Now + 15000;
    private void Saved(Pawn patient)
    {
        patientChecks.Remove(patient);
        Offer(Relief);
        if (CloseTo(patient)) Care(HappyTears, patient);
    }

    private void ReviewPeople()
    {
        if (careUntil > Now && !Pawn.Downed && Pawn.Awake() && !InDanger && !Pawn.Drafted)
        {
            careUntil = 0;
            Offer(careFace, caregiver, wait: careFace == HappyTears ? 600 : 310);
        }
        foreach (var pair in patientChecks)
        {
            Pawn patient = pair.Key;
            if (patient.Dead || !patient.Spawned || patient.Map != Pawn.Map || pair.Value < Now)
                patientChecks.Remove(patient);
            else if (!patient.Downed && patient.Awake() && !InDanger && !Pawn.Drafted)
            {
                Saved(patient);
                break;
            }
        }
        if (Now < nextVisits) return;
        nextVisits = Now + 450;
        foreach (var link in Pawn.relations.DirectRelations)
        {
            if (link.def != PawnRelationDefOf.Spouse && link.def != PawnRelationDefOf.Fiance && link.def != PawnRelationDefOf.Lover) continue;
            Pawn love = link.otherPawn;
            if (love.Dead) continue;
            if (love.IsCaravanMember()) visitors[love.thingIDNumber] = true;
            else if (love.Spawned && love.Map != Pawn.Map) visitors.TryAdd(love.thingIDNumber, false);
            else if (love.Spawned && love.Map == Pawn.Map && !love.Downed && !InDanger && !Pawn.Drafted
                && !missing.Contains(love.thingIDNumber) && visitors.Remove(love.thingIDNumber, out bool caravan))
                Offer(caravan ? Kiss : HeartEyes, love.thingIDNumber, wait: 320);
        }
        if (missing.Count == 0 || InDanger || Pawn.Drafted) return;
        foreach (Pawn friend in Pawn.Map.mapPawns.FreeColonistsSpawned)
            if (!friend.Downed && missing.Remove(friend.thingIDNumber))
            {
                visitors.Remove(friend.thingIDNumber);
                Offer(HappyTears);
                break;
            }
    }
}
