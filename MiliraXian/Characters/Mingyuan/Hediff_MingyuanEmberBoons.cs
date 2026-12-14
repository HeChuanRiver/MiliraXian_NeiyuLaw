using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MiliraXian.Characters.Common.PerkSystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

public sealed class Hediff_MingyuanEmberBoons : Hediff_CharacterPerkTree
{
    private readonly (int Level, EmberRank Rank)[] learned = new (int, EmberRank)[Enum.GetValues<EmberEffect>().Length];
    private HediffComp_CharacterPerkTree cachedTree;
    private int cachedRevision = -1, cachedSealRevision = -1;
    private MingyuanEmberBook Book => MingyuanEmberBook.For(pawn);
    protected override HediffComp_CharacterPerkTree SourceTree => Book?.Tree;

    internal (int Level, EmberRank Rank) Learned(HediffComp_CharacterPerkTree tree, EmberEffect effect)
    {
        if (cachedTree != tree || cachedRevision != tree.Revision || cachedSealRevision != MingyuanPowerBalance.Profile.Revision)
        {
            foreach (var node in MingyuanEmberBook.Config.Nodes)
            {
                int level = tree.EffectiveNodeLevel(node);
                learned[(int)node.effect] = (level, node.Rank(level));
            }
            cachedTree = tree;
            cachedRevision = tree.Revision;
            cachedSealRevision = MingyuanPowerBalance.Profile.Revision;
        }
        return learned[(int)effect];
    }

    public override void PostRemoved()
    {
        Book?.ForgetBoons(this);
        base.PostRemoved();
    }

    private static float TimedBonus(MingyuanEmberBook book, EmberEffect effect) =>
        book.Combat.RemainingTicks(effect) > 0 ? book.Value(effect) : 0f;

    protected override void AddAdditionalStats(Dictionary<StatDef, float> offsets, Dictionary<StatDef, float> factors)
    {
        if (Book is not { } book) return;
        float speed = (pawn.Drafted ? book.Value(EmberEffect.CombatMove) : 0f) + TimedBonus(book, EmberEffect.CastMove);
        if (speed > 0f) offsets[StatDefOf.MoveSpeed] = speed;
    }

    internal int ExtraBowShots => Mathf.RoundToInt(TimedBonus(Book, EmberEffect.BowDoubleShot));

    internal float AttackIntervalReduction
    {
        get
        {
            var book = Book;
            var rank = book.Rank(EmberEffect.AttackInterval);
            return Mathf.Min(rank.limit, book.Combat.AttackCount * rank.amount);
        }
    }

    internal float DamageReduction
    {
        get
        {
            var book = Book;
            float reduction = TimedBonus(book, EmberEffect.CastGuard) + TimedBonus(book, EmberEffect.DashGuard);
            var lowBurn = MingyuanEmberBook.Config.Node(EmberEffect.LowBurnDefense);
            if (MingyuanUtility.GetSelfBurnLayers(pawn) < lowBurn.threshold) reduction += book.Value(lowBurn.effect);
            return reduction;
        }
    }

    public override string Description
    {
        get
        {
            var book = Book;
            if (book == null) return base.Description;
            if (MingyuanPowerBalance.Sealed)
                return base.Description + "\n" + EmberText.Get("BoonsSealed", "封印期间，修行加成暂停生效。");

            var text = new StringBuilder(base.Description);
            void Add(string format, float value)
            {
                if (value > 0f) text.AppendLine().AppendFormat(format, value);
            }
            Add(EmberText.Get("GuardBonus", "受到的伤害降低 <color=#FFE9C7>{0:0%}</color>"), DamageReduction);
            Add(EmberText.Get("IntervalBonus", "普通攻击间隔缩短 <color=#FFD58C>{0:0%}</color>"), AttackIntervalReduction);
            Add(MingyuanEmberBook.Config.Node(EmberEffect.AttackLayers).rankSummary, book.Value(EmberEffect.AttackLayers));
            Add(EmberText.Get("BowShotBonus", "长虹每次射击额外射出 <color=#FFD58C>{0:0} 箭</color>"), ExtraBowShots);
            if (book.Level(EmberEffect.ShieldCapacity) > 0 && pawn.health.hediffSet.GetFirstHediffOfDef(MingyuanUtility.ShieldDef)
                ?.TryGetComp<HediffComp_MingyuanProtectiveFlameShield>() is { } shield)
                Add(EmberText.Get("AfterglowBonus", "护焰上限 <color=#FFE9C7>+{0:0.##}</color>"), shield.AfterglowBonus);

            foreach (var node in MingyuanEmberBook.Config.Nodes)
            {
                int ticks = book.Combat.RemainingTicks(node.effect);
                if (ticks > 0 && book.Level(node.effect) > 0)
                    text.AppendLine().AppendFormat(EmberText.Get("BoonTimeLeft", "{0}还剩 <color=#FFD58C>{1} 秒</color>"),
                        node.LabelCap, Mathf.CeilToInt(ticks.TicksToSeconds()));
            }
            return text.ToString();
        }
    }

    public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req)
    {
        foreach (var entry in base.SpecialDisplayStats(req)) yield return entry;
        var book = Book;
        if (book == null || MingyuanPowerBalance.Sealed) yield break;

        var branches = MingyuanEmberBook.Config.Nodes
            .Where(node => node.effect != EmberEffect.Origin && book.Level(node.effect) > 0)
            .GroupBy(node => node.category);
        foreach (var branch in branches)
        {
            var report = new StringBuilder();
            foreach (var node in branch)
            {
                if (report.Length > 0) report.AppendLine();
                report.Append(node.LabelCap).Append("　");
                if (node.rankSummary.NullOrEmpty()) report.Append(node.description);
                else
                {
                    var rank = book.Rank(node.effect);
                    report.AppendFormat(node.rankSummary, rank.amount, rank.limit, node.durationTicks.TicksToSeconds());
                }
            }
            yield return new StatDrawEntry(StatCategoryDefOf.BasicsImportant, branch.Key.LabelCap, "",
                report.ToString(), 1000 - branch.Key.displayOrder);
        }
    }
}
