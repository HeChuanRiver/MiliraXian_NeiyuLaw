using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using static MiliraXian.Characters.Common.Reactions.ReactionFace;

namespace MiliraXian.Characters.Common.Reactions;

// 原版的治疗记录会在一次实际包扎完成后递增。区分提前返回、治疗自己和帮助别人。
[HarmonyPatch(typeof(TendUtility), nameof(TendUtility.DoTend))]
internal static class Patch_ReactionCare
{
    private static void Prefix(Pawn doctor, Pawn patient, out (int count, bool serious, bool critical) __state)
    {
        __state = (-1, false, false);
        if (doctor == null || doctor == patient || patient?.records == null ||
            PawnReactions.For(doctor) == null && PawnReactions.For(patient) == null) return;
        __state = (patient.records.GetAsInt(RecordDefOf.TimesTendedTo), PawnReactions.Serious(patient), PawnReactions.Critical(patient));
    }

    private static void Postfix(Pawn doctor, Pawn patient, (int count, bool serious, bool critical) __state)
    {
        if (__state.count < 0 || patient.records.GetAsInt(RecordDefOf.TimesTendedTo) <= __state.count || patient.Dead) return;
        PawnReactions.For(patient)?.CaredFor(doctor);
        if (!patient.HostileTo(doctor)) PawnReactions.For(doctor)?.Treated(patient, __state.serious, __state.critical);
    }
}

[HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
internal static class Patch_ReactionResearch
{
    private static void Postfix(Pawn researcher)
    {
        if (researcher != null) PawnReactions.For(researcher)?.InsightMoment();
    }
}

internal abstract partial class PawnReactions
{
    protected readonly Dictionary<Pawn, int> patientChecks = new();
    private readonly Dictionary<int, bool> visitors = new();
    private int nextVisits, careUntil, caregiver, nextRequest;
    private ReactionFace careFace;

    internal void UnmetNeed()
    {
        if (Now < nextRequest || EatingJob(Pawn.CurJob) || IsSleepJob(Pawn.CurJob) || Pawn.Drafted) return;
        nextRequest = Now + 1200;
        Offer(Pleading);
    }

    internal static bool Critical(Pawn patient) => patient.health.summaryHealth.SummaryHealthPercent <= .35f ||
        HealthUtility.TicksUntilDeathDueToBloodLoss(patient) < 45000;

    internal static bool Serious(Pawn patient) => patient.Downed ||
        patient.health.summaryHealth.SummaryHealthPercent <= .55f || patient.health.hediffSet.BleedRateTotal >= .5f;

    protected virtual bool CloseTo(Pawn person) => Partner(person) || IsStudent(person)
        || Pawn.relations.OpinionOf(person) >= 60 || Pawn.relations.DirectRelationExists(PawnRelationDefOf.Parent, person)
        || Pawn.relations.DirectRelationExists(PawnRelationDefOf.Child, person);

    internal void Care(ReactionFace face, Pawn other)
    {
        if (careUntil > Now && careFace is HeartEyes or HappyTears or Sob) return;
        careFace = face;
        caregiver = other?.thingIDNumber ?? 0;
        careUntil = Now + 15000;
    }

    internal virtual void CaredFor(Pawn other) => Care(Blush, other);

    internal virtual void Treated(Pawn patient, bool serious, bool critical)
    {
        if (!serious) return;
        if (patient.Downed && CloseTo(patient)) WatchPatient(patient);
        Offer(Relief, wait: 150);
    }

    protected void WatchPatient(Pawn patient) => patientChecks[patient] = Now + 15000;
    protected virtual bool Stable(Pawn patient) => !patient.Downed && patient.Awake() && !InDanger && !Pawn.Drafted;
    protected virtual void Saved(Pawn patient)
    {
        patientChecks.Remove(patient);
        Offer(Relief);
        if (CloseTo(patient)) Care(HappyTears, patient);
    }

    protected virtual void Reunited(Pawn love, bool caravan) =>
        Offer(caravan ? Kiss : HeartEyes, love.thingIDNumber, wait: 320);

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
            else if (Stable(patient))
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
                Reunited(love, caravan);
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
