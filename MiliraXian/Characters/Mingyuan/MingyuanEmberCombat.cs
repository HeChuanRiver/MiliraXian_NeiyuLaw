using RimWorld;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

public sealed class HediffCompProperties_MingyuanEmberCombat : HediffCompProperties
{
    public HediffCompProperties_MingyuanEmberCombat() => compClass = typeof(MingyuanEmberCombat);
}

public sealed class MingyuanEmberCombat : HediffComp
{
    private int castMoveUntil, castGuardUntil, dashGuardUntil;
    private int attackCount, bowShotsUntil, nextBowShotsTick;
    private bool wasDrafted;
    private MingyuanEmberBook book;
    private MingyuanEmberBook Book => book ??= parent.TryGetComp<MingyuanEmberBook>();
    private int Now => Find.TickManager.TicksGame;
    internal int AttackCount => Book.InCombat ? attackCount : 0;
    internal void EndCombat() => attackCount = 0;
    internal int RemainingTicks(EmberEffect effect) => effect switch
    {
        EmberEffect.CastMove => castMoveUntil - Now,
        EmberEffect.CastGuard => castGuardUntil - Now,
        EmberEffect.DashGuard => dashGuardUntil - Now,
        EmberEffect.BowDoubleShot => bowShotsUntil - Now,
        _ => 0
    };

    public override void CompExposeData()
    {
        Scribe_Values.Look(ref castMoveUntil, "emberCastMoveUntil");
        Scribe_Values.Look(ref castGuardUntil, "emberCastGuardUntil");
        Scribe_Values.Look(ref dashGuardUntil, "emberDashGuardUntil");
        Scribe_Values.Look(ref attackCount, "emberAttackCount");
        Scribe_Values.Look(ref bowShotsUntil, "emberBowShotsUntil");
        Scribe_Values.Look(ref nextBowShotsTick, "emberNextBowShotsTick");
        Scribe_Values.Look(ref wasDrafted, "emberWasDrafted");
    }

    internal void OnCast()
    {
        if (Book.Level(EmberEffect.CastMove) > 0)
        {
            bool refreshStats = Now >= castMoveUntil;
            castMoveUntil = Now + MingyuanEmberBook.Config.Node(EmberEffect.CastMove).durationTicks;
            if (refreshStats) RefreshBoons();
        }
        if (Book.Level(EmberEffect.CastGuard) > 0) castGuardUntil = Now + MingyuanEmberBook.Config.Node(EmberEffect.CastGuard).durationTicks;
        MingyuanUtility.AddSelfBurn(Pawn, Book.Value(EmberEffect.CastKindling));
    }

    internal int SwordRemovedTick { get; set; } = -1;

    internal void NotifySwordToBow()
    {
        var node = MingyuanEmberBook.Config.Node(EmberEffect.BowDoubleShot);
        if (Now < nextBowShotsTick || Book.Level(node.effect) == 0) return;
        bowShotsUntil = Now + node.durationTicks;
        nextBowShotsTick = Now + node.cooldownTicks;
    }

    internal static bool IsOrdinaryAttack(Verb verb) => verb is Verb_MeleeAttack or Verb_LaunchProjectile or Verb_MingyuanRainbowBow;

    public override void Notify_PawnUsedVerb(Verb verb, LocalTargetInfo target)
    {
        if (!IsOrdinaryAttack(verb)) return;
        if (verb is Verb_MeleeAttack)
        {
            if (target.Pawn is { Dead: false } victim && victim.HostileTo(Pawn))
                MingyuanUtility.AddAttackLifeBurn(victim, Pawn, 0f);
            return;
        }
        NotifyAttack(target);
    }

    internal void NotifyAttack(LocalTargetInfo target)
    {
        if (MingyuanPowerBalance.Sealed || target.Thing?.HostileTo(Pawn) != true) return;
        Book.NotifyCombat();
        var rank = Book.Rank(EmberEffect.AttackInterval);
        if (attackCount * rank.amount < rank.limit) attackCount++;
    }

    internal void NotifyDashLanded()
    {
        if (Book.Level(EmberEffect.DashGuard) > 0)
            dashGuardUntil = Now + MingyuanEmberBook.Config.Node(EmberEffect.DashGuard).durationTicks;
    }

    private void RefreshBoons()
    {
        if (Book.Boons is { } boons)
        {
            boons.Notify_PerkTreeChanged(Pawn, Book.Tree);
            Pawn.health.Notify_HediffChanged(boons);
        }
    }
    public override void CompPostTick(ref float severityAdjustment)
    {
        bool drafted = Pawn.Drafted;
        if (drafted != wasDrafted || (castMoveUntil != 0 && Now >= castMoveUntil))
        {
            if (Now >= castMoveUntil) castMoveUntil = 0;
            wasDrafted = drafted;
            RefreshBoons();
        }
        if (attackCount != 0 && !Book.InCombat) EndCombat();
    }
}
