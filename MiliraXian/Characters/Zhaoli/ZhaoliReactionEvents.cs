using System.Collections.Generic;
using MiliraXian.Characters.Common.Reactions;
using RimWorld;
using Verse;
using static MiliraXian.Characters.Common.Reactions.ReactionFace;

namespace MiliraXian.Characters.Zhaoli;

internal sealed partial class ZhaoliReactions
{
    private readonly Dictionary<int, int> treated = new();
    private int lockUntil, multiHitAt, casualtyAt, missedAt, exhaustedAt = -2500, sacrificeUntil, lastWound;
    private Pawn missedTarget, sacrifice;
    private bool sleeping;

    protected override bool HoldCelebration => patientChecks.Count > 0;
    protected override bool SelfLocked => Now < lockUntil;
    protected override bool WonBattle => base.WonBattle || battleSince > 0 && multiHitAt >= battleSince;
    protected override bool CanCelebrate => (battleSince == 0 || casualtyAt == 0 || casualtyAt < battleSince) && patientChecks.Count == 0;
    protected override bool EveryoneSafe()
    {
        if (Pawn.Map.GetComponent<MapComponent_ReactionBubbles>().LastLoss >= battleSince) return false;
        foreach (Pawn other in Pawn.Map.mapPawns.FreeColonistsSpawned)
            if (other != Pawn && other.Position.DistanceToSquared(Pawn.Position) <= 144 && (other.Downed || Critical(other)))
                return false;
        return true;
    }
    protected override bool QuietAfterBattle => lastWound < battleSince || !CanCelebrate;
    protected override int Priority(ReactionFace face) => face == HappyTears ? 8 : base.Priority(face);

    internal void Concentrate() => Offer(Focus, wait: 120);

    internal void BeginSlash(int duration)
    {
        // 断斩用静默眩晕控制动作，蓄力时依然要画出专注表情。
        lockUntil = Now + duration;
        Concentrate();
    }

    internal void AreaResult(int contacts, bool slash)
    {
        if (contacts == 0) Offer(StunnedSilent, use: Scene.Battle, wait: 240);
        else
        {
            JoinBattle();
            if (slash && contacts >= 2) multiHitAt = Now;
        }
    }

    internal override void Swing(Pawn target, bool missed)
    {
        if (!missed || target == null || !target.HostileTo(Pawn)) missedTarget = null;
        else if (missedTarget == target && Now - missedAt <= 600)
        {
            missedTarget = null;
            Offer(StunnedSilent, use: Scene.Battle, wait: 180);
        }
        else
        {
            missedTarget = target;
            missedAt = Now;
        }
    }

    internal void Absorbed(DamageInfo damage, int left)
    {
        ExplosionHit(damage);
        if (left == 0) Offer(Startled);
        else if (DirectHit(Pawn, damage)) Offer(Shield, wait: 100);
        if (damage.Instigator?.HostileTo(Pawn) == true) JoinBattle();
    }

    protected override void OnHit(Thing attacker) => lastWound = Now;

    protected override void HitResolved(Pawn victim, DamageInfo damage)
    {
        if (victim.HostileTo(Pawn) && damage.Def.ExternalViolenceFor(victim)) Damaged(victim);
    }

    private bool RecentlyTreated(Pawn other) =>
        treated.TryGetValue(other.thingIDNumber, out int tick) && Now - tick < GenDate.TicksPerDay;

    internal override void SawInjury(Pawn victim, Thing attacker, float damage)
    {
        if (Pawn.CurJobDef == JobDefOf.TendPatient && Pawn.CurJob.targetA.Pawn == victim ||
            RecentlyTreated(victim) || ZhaoliKarmaUtility.HasLinkFrom(victim, Pawn) || damage >= 20f && CloseTo(victim))
            Offer(Angry, attacker.thingIDNumber, use: Scene.Battle, wait: 120);
    }

    protected override void SawCasualty(Pawn victim, bool died, bool attacked)
    {
        if (died)
        {
            casualtyAt = Now;
            if (CloseTo(victim)) bereavedFor = victim;
        }
        else if (ZhaoliKarmaUtility.HasLinkFrom(victim, Pawn) || RecentlyTreated(victim) || CloseTo(victim))
            Offer(Startled);
    }

    internal void BurdenShared() => Offer(Exhausted, wait: 240);

    internal void SubstituteDied(Pawn lost)
    {
        sacrifice = lost;
        sacrificeUntil = Now + 15000;
    }

    protected override void ReviewSpecial()
    {
        if (Dormant)
        {
            sleeping = true;
            return;
        }
        if (sleeping && Pawn.Awake() && !Pawn.Downed)
        {
            sleeping = false;
            Offer(Drowsy, followUp: true);
        }
        if (researchJob >= 0 && Pawn.CurJob?.loadID == researchJob &&
            Pawn.CurJob.targetA.Thing is Building bench && Pawn.Position.AdjacentTo8WayOrInside(bench))
        {
            Offer(Curious, -1, wait: 310, job: researchJob);
            researchJob = -1;
        }
        if (sacrifice == null) return;
        if (Now > sacrificeUntil || !sacrifice.Dead) sacrifice = null;
        else if (!Stunned && !Pawn.Downed && Pawn.Awake() && Pawn.health.capacities.CanBeAwake)
        {
            bereavedFor = sacrifice;
            sacrifice = null;
        }
    }

    internal override void CaredFor(Pawn other)
    {
        lastTended = Now;
        if (Partner(other)) Care(HeartEyes, other);
        else if (RecentlyTreated(other) || Chance(40)) Care(Blush, other);
    }

    internal override void Treated(Pawn patient, bool serious, bool critical)
    {
        if (RecentlyTreated(patient) && Now - treated[patient.thingIDNumber] < 300 && !critical) return;
        Healed(patient, critical, 0, true);
    }

    internal void Revived(Pawn patient)
    {
        if (patient.Dead || Critical(patient)) return;
        NotePatient(patient);
        Saved(patient);
    }

    private void NotePatient(Pawn patient)
    {
        treated[patient.thingIDNumber] = Now;
        int recent = 0;
        foreach (int id in treated.Keys)
        {
            int ago = Now - treated[id];
            if (ago > GenDate.TicksPerDay) treated.Remove(id);
            else if (ago <= 2500) recent++;
        }
        if (recent >= 3 && Now - exhaustedAt >= 2500)
        {
            exhaustedAt = Now;
            Care(Exhausted, null);
        }
    }

    internal void Healed(Pawn patient, bool critical, int restored, bool bandaged = false)
    {
        NotePatient(patient);
        if (critical || patientChecks.ContainsKey(patient))
        {
            if (Critical(patient)) WatchPatient(patient);
            else Saved(patient);
            return;
        }
        if (restored > 0) Offer(Insight, use: Scene.Treatment, wait: 240);
        else if (bandaged && !Serious(Pawn) && HealthAIUtility.ShouldBeTendedNowByPlayer(Pawn))
            Offer(Awkward, use: Scene.Treatment, wait: 180);
        else Offer(Smile, patient.thingIDNumber, percent: bandaged ? 30 : 100, use: Scene.Treatment, wait: 180);
    }

    protected override bool Stable(Pawn patient) => !Critical(patient) && !Pawn.Downed && Pawn.Awake();

    protected override void Saved(Pawn patient)
    {
        patientChecks.Remove(patient);
        Offer(Family(patient) ? HappyTears : Relief, patient.thingIDNumber, followUp: true,
            use: Scene.Treatment, wait: 360, patient: patient);
    }
}
