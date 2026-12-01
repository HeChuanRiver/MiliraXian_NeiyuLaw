using System.Collections.Generic;
using MiliraXian.Characters.Common.PerkSystem;
using RimWorld;
using UnityEngine;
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
    internal bool CastMoveActive => Now < castMoveUntil;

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
            bool refreshStats = !CastMoveActive;
            castMoveUntil = Now + MingyuanEmberBook.Config.Node(EmberEffect.CastMove).durationTicks;
            if (refreshStats) RefreshBoons();
        }
        if (Book.Level(EmberEffect.CastGuard) > 0) castGuardUntil = Now + MingyuanEmberBook.Config.Node(EmberEffect.CastGuard).durationTicks;
        MingyuanUtility.AddSelfBurn(Pawn, Book.Value(EmberEffect.CastKindling));
    }

    internal int SwordRemovedTick { get; set; } = -1;
    internal int ExtraBowShots => Now < bowShotsUntil ? Mathf.RoundToInt(Book.Value(EmberEffect.BowDoubleShot)) : 0;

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
        NotifyAttack();
    }

    internal void NotifyAttack()
    {
        Book.NotifyCombat();
        var rank = Book.Rank(EmberEffect.AttackInterval);
        if (attackCount * rank.amount < rank.limit) attackCount++;
    }

    internal float AttackIntervalFactor
    {
        get
        {
            var rank = Book.Rank(EmberEffect.AttackInterval);
            return 1f - Mathf.Min(rank.limit, attackCount * rank.amount);
        }
    }

    internal void NotifyDashLanded()
    {
        if (Book.Level(EmberEffect.DashGuard) > 0)
            dashGuardUntil = Now + MingyuanEmberBook.Config.Node(EmberEffect.DashGuard).durationTicks;
    }

    internal float DamageTakenFactor
    {
        get
        {
            float reduction = Now < castGuardUntil ? Book.Value(EmberEffect.CastGuard) : 0f;
            if (Now < dashGuardUntil) reduction += Book.Value(EmberEffect.DashGuard);
            if (MingyuanUtility.GetSelfBurnLayers(Pawn) < MingyuanEmberBook.Config.Node(EmberEffect.LowBurnDefense).threshold)
                reduction += Book.Value(EmberEffect.LowBurnDefense);
            return 1f - reduction;
        }
    }

    public override string CompTipStringExtra
    {
        get
        {
            List<string> active = new();
            if (Now < castGuardUntil && Book.Level(EmberEffect.CastGuard) > 0)
                active.Add(EmberText.Get("CastGuardTip", "施法余护：减伤 {0}，剩余 {1} 秒。")
                    .Formatted(Book.Value(EmberEffect.CastGuard).ToStringPercent(), ((castGuardUntil - Now) / 60f).ToString("0.#")));
            if (Now < dashGuardUntil && Book.Level(EmberEffect.DashGuard) > 0)
                active.Add(EmberText.Get("DashGuardTip", "升焰护身：减伤 {0}，剩余 {1} 秒。")
                    .Formatted(Book.Value(EmberEffect.DashGuard).ToStringPercent(), ((dashGuardUntil - Now) / 60f).ToString("0.#")));
            return active.Count == 0 ? null : string.Join("\n", active);
        }
    }
    private void RefreshBoons()
    {
        if (Pawn?.health?.hediffSet?.GetFirstHediffOfDef(MingyuanEmberDefOf.MX_Mingyuan_EmberBoons) is Hediff_MingyuanEmberBoons boons)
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
            if (!drafted && wasDrafted) attackCount = 0;
            wasDrafted = drafted;
            RefreshBoons();
        }
        if (attackCount != 0 && !drafted && !Book.InCombat) attackCount = 0;
    }
}

public sealed class Hediff_MingyuanEmberBoons : Hediff_CharacterPerkTree
{
    protected override HediffComp_CharacterPerkTree SourceTree => MingyuanEmberBook.For(pawn)?.Tree;
    protected override void AddAdditionalStats(Dictionary<StatDef, float> offsets, Dictionary<StatDef, float> factors)
    {
        var book = MingyuanEmberBook.For(pawn);
        if (book == null || MingyuanPowerBalance.Sealed) return;
        float speed = pawn.Drafted ? book.Value(EmberEffect.CombatMove) : 0f;
        if (book.Combat.CastMoveActive) speed += book.Value(EmberEffect.CastMove);
        if (speed > 0f) offsets[StatDefOf.MoveSpeed] = speed;
    }
}
