using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MiliraXian.Characters.Common.PerkSystem;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace MiliraXian.Characters.Neiyu.Cultivation
{
    internal sealed class CultivationViewModel
    {
        private const int InventoryStacksPerFrame = 24;
        private const float InventoryRefreshInterval = 2f;
        private const string InventoryPendingKey = "MX_Cultivation_CountingMaterials";

        internal readonly record struct NodeState(int Rank, bool CanLearn, string Status, string Reason,
            bool HasTrialReason, Common.UI.PerkNodeVisual Visual);
        private enum MaterialStatus { Ready, Pending, Missing }

        private sealed class InventoryScan(ThingDef def)
        {
            internal readonly ThingDef Def = def;
            internal int Index, Accumulated;
            internal int? Count;
        }
        internal readonly Pawn Pawn;
        internal readonly List<NeiyuCultivationNodeDef> Nodes;
        internal readonly List<CharacterPerkCategoryDef> Categories, Foundations;
        internal readonly Dictionary<NeiyuCultivationNodeDef, NodeState> States = new();
        internal readonly Dictionary<NeiyuCultivationNodeDef, Vector2> Positions = new();
        private readonly Dictionary<ThingDef, InventoryScan> byMaterial = new();
        private readonly Queue<InventoryScan> pendingInventory = new();
        internal NeiyuCultivationNodeDef Selected { get; private set; }
        private readonly Dictionary<AbilityDef, NeiyuCultivationNodeDef[]> spells;
        internal readonly NeiyuCultivationNodeDef[] Spokes;
        internal readonly NeiyuCultivationNodeDef Origin, Root, Finale, DefaultSpell;
        internal int Preview { get; private set; }
        internal int Version { get; private set; }
        internal readonly Dictionary<CharacterPerkCategoryDef, NeiyuCultivationNodeDef[]> Branches = new();
        internal readonly Hediff_NeiyuCultivation State;
        internal List<CultivationEffectRow> Effects { get; private set; } = new();
        internal string Result { get; private set; }
        private Map inventoryMap;
        private float nextInventoryScan;
        private bool inventoryInvalidated;
        private int revision = -1, powerRevision = -1, trialRevision = -1, conditionTick = -1;
        private string lastEligibility;
        internal CultivationViewModel(Pawn pawn)
        {
            Pawn = pawn;
            State = CultivationService.State(pawn);
            Nodes = CultivationService.Nodes.Where(n => !n.displayOnly && State?.Tree.IsRelevantNode(n) == true).ToList();
            Categories = Nodes.Where(n => n.IsExtension && n.effect != CultivationEffect.Origin).Select(n => n.category).Distinct().OrderBy(c => c.displayOrder).ToList();
            Foundations = Nodes.Where(n => !n.OnMainTree).Select(n => n.category).Distinct().OrderBy(c => c.displayOrder).ToList();
            Origin = Nodes.FirstOrDefault(n => n.effect == CultivationEffect.Origin);
            Root = Nodes.FirstOrDefault(n => n.effect == CultivationEffect.SpellRoot);
            Finale = Nodes.FirstOrDefault(n => n.effect == CultivationEffect.Finale);
            spells = Nodes.Where(n => n.ability != null).GroupBy(n => n.ability)
                .ToDictionary(g => g.Key, g => g.OrderBy(n => n.rank).ToArray());
            Spokes = spells.Values.Select(tiers => tiers[0])
                .OrderBy(n => Hediff_NeiyuCultivation.SpellForm(n.ability)).ThenBy(n => n.position.y).ToArray();
            DefaultSpell = Spokes.FirstOrDefault(n => n.ability.defName == "MX_Neiyu_Bow_ArrowBarrage") ?? Root;
            foreach (var category in Categories)
                Branches[category] = category == Root?.category
                    ? new[] { Root }.Concat(Spokes).Append(Finale).Where(n => n != null).ToArray()
                    : Nodes.Where(n => n.category == category && n != Origin).OrderBy(n => n.displayOrder).ToArray();
            foreach (var category in Foundations)
                Branches[category] = Nodes.Where(n => n.category == category).OrderBy(n => n.rank).ToArray();

            float bottom = Nodes.Where(n => n.OnMainTree).Select(n => n.position.y).DefaultIfEmpty().Max();
            foreach (var node in Nodes)
                Positions[node] = node.OnMainTree ? node.position
                    : new Vector2(350 + (node.rank - 1) * 230, bottom + (1 + Foundations.IndexOf(node.category)) * 170);
            foreach (var def in Nodes.Where(n => n.costs != null).SelectMany(n => n.costs).Select(c => c.thingDef).Distinct())
                byMaterial.Add(def, new InventoryScan(def));
            inventoryMap = pawn?.Map;
            RefreshStates(inventoryChanged: true);
            Select(DefaultSpell ?? Nodes.FirstOrDefault());
        }

        // Only group the display. Every purchase and prerequisite still points to a concrete Def.
        internal static bool Same(NeiyuCultivationNodeDef a, NeiyuCultivationNodeDef b) =>
            a == b || a?.ability != null && a.ability == b?.ability;
        internal static string Name(NeiyuCultivationNodeDef n) => (n.ability?.LabelCap ?? n.LabelCap).ToString();
        internal int Max(NeiyuCultivationNodeDef n) => n.ability == null ? n.maxLevel : spells[n.ability].Length;
        internal int Rank(NeiyuCultivationNodeDef n)
        {
            if (n.ability == null) return States[n].Rank;
            int rank = 0;
            foreach (var tier in spells[n.ability])
                if (States[tier].Rank > 0) rank = tier.rank;
            return rank;
        }
        internal int Next(NeiyuCultivationNodeDef n) => Math.Min(Rank(n) + 1, Max(n));
        internal NeiyuCultivationNodeDef At(NeiyuCultivationNodeDef n, int level) =>
            n.ability == null ? n : spells[n.ability][level - 1];
        internal bool Met(CharacterPerkNodeRef requirement) => State.Tree.GetNodeLevel(requirement.node) >= requirement.minLevel;
        internal bool CanBuy => Selected != null && Preview == Rank(Selected) + 1 && States[Selected].CanLearn;
        internal void Select(NeiyuCultivationNodeDef node, int level = 0)
        {
            if (node == null || !States.ContainsKey(node)) return;
            Preview = level == 0 ? Next(node) : Mathf.Clamp(level, 1, Max(node));
            Selected = At(node, Preview);
            Result = null;
            RefreshEffects();
        }
        private void RefreshEffects()
        {
            if (Selected != null) Effects = CultivationEffectText.Build(Pawn, Selected, Preview, Rank(Selected));
        }
        internal string Investment(CharacterPerkCategoryDef branch)
        {
            int invested = 0, total = 0;
            foreach (var node in Nodes)
            {
                if (node.initiallyLearned || (branch == null ? node.OnMainTree : node.category != branch)) continue;
                invested += States[node].Rank;
                total += node.maxLevel;
            }
            return invested + " / " + total;
        }
        internal int? Available(ThingDef def) => byMaterial.TryGetValue(def, out var row) ? row.Count : null;
        internal string InventoryText(int? count) => count?.ToString() ?? (inventoryMap == null ? "—" : InventoryPendingKey.Translate().ToString());

        private void InvalidateInventory()
        {
            pendingInventory.Clear();
            foreach (var row in byMaterial.Values) row.Count = null;
            nextInventoryScan = 0f;
            inventoryInvalidated = true;
        }

        internal void Update()
        {
            if (State == null) return;
            Map map = Pawn.Map;
            if (map != inventoryMap)
            {
                inventoryMap = map;
                InvalidateInventory();
            }

            bool inventoryChanged = UpdateInventory();
            RefreshStates(inventoryChanged || inventoryInvalidated);
            inventoryInvalidated = false;
        }

        private bool UpdateInventory()
        {
            if (inventoryMap == null || byMaterial.Count == 0) return false;
            if (pendingInventory.Count == 0)
            {
                if (Time.realtimeSinceStartup < nextInventoryScan) return false;
                // Keep the last completed counts visible while the next pass is in progress.
                foreach (var row in byMaterial.Values)
                {
                    row.Index = row.Accumulated = 0;
                    pendingInventory.Enqueue(row);
                }
            }

            bool changed = false;
            int checkedStacks = 0;
            long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 500;
            do
            {
                var row = pendingInventory.Dequeue();
                var things = inventoryMap.listerThings.ThingsOfDef(row.Def);
                if (row.Index < things.Count)
                {
                    var thing = things[row.Index++];
                    checkedStacks++;
                    if (CultivationService.UsableMaterial(Pawn, thing)) row.Accumulated += thing.stackCount;
                }
                if (row.Index < things.Count)
                {
                    pendingInventory.Enqueue(row);
                }
                else if (row.Count != row.Accumulated)
                {
                    row.Count = row.Accumulated;
                    changed = true;
                }
            }
            while (pendingInventory.Count > 0 && checkedStacks < InventoryStacksPerFrame && Stopwatch.GetTimestamp() < deadline);

            if (pendingInventory.Count == 0) nextInventoryScan = Time.realtimeSinceStartup + InventoryRefreshInterval;
            return changed;
        }

        private void RefreshStates(bool inventoryChanged)
        {
            if (State == null) return;
            int treeRevision = State.Tree.Revision;
            int currentPowerRevision = NeiyuPowerBalance.Revision;
            int progressRevision = State.ProgressRevision;
            int tick = Find.TickManager?.TicksGame ?? 0;
            string eligibility = CultivationService.Eligibility(Pawn);
            bool effectsChanged = revision != treeRevision || powerRevision != currentPowerRevision;
            if (!effectsChanged && !inventoryChanged && trialRevision == progressRevision
                && conditionTick == tick && lastEligibility == eligibility) return;

            revision = treeRevision;
            powerRevision = currentPowerRevision;
            trialRevision = progressRevision;
            conditionTick = tick;
            lastEligibility = eligibility;
            Version++;

            foreach (var node in Nodes)
            {
                int rank = State.Tree.GetNodeLevel(node);
                bool eligible = State.Events.CanUnlock(node, out string reason, checkCosts: false);
                bool hasTrialReason = !eligible && eligibility == null && State.HasMissingTrial(node);
                MaterialStatus materials = eligible ? CheckMaterials(node, rank) : MaterialStatus.Ready;
                bool can = eligible && materials == MaterialStatus.Ready;
                string statusKey = rank >= node.maxLevel ? "MX_Cultivation_Mastered"
                    : !can ? "MX_Cultivation_RequirementsUnmet"
                    : rank > 0 ? "MX_Cultivation_UpgradeAvailable" : "MX_Cultivation_Available";
                if (!eligible && rank < node.maxLevel)
                    statusKey = hasTrialReason
                        ? "MX_Cultivation_TrialRequired"
                        : node.prerequisites?.Any(p => State.Tree.GetNodeLevel(p.node) < p.minLevel) == true
                            ? "MX_Cultivation_PrerequisiteRequired" : "MX_Cultivation_CannotLearnYet";
                if (materials == MaterialStatus.Pending)
                {
                    statusKey = InventoryPendingKey;
                    reason = "MX_Cultivation_CountingMaterialsHint".Translate().ToString();
                }
                if (materials == MaterialStatus.Missing)
                {
                    statusKey = "MX_Cultivation_MaterialsMissing";
                    reason = "MX_Cultivation_MaterialsMissingHint".Translate().ToString();
                }
                if (NeiyuPowerBalance.PassivesDisabled)
                {
                    statusKey = "MX_Cultivation_Sealed";
                    reason = "MX_Cultivation_SealedHint".Translate().ToString();
                }
                var visual = NeiyuPowerBalance.PassivesDisabled ? Common.UI.PerkNodeVisual.Locked
                    : rank >= node.maxLevel ? Common.UI.PerkNodeVisual.Mastered : rank > 0 ? Common.UI.PerkNodeVisual.Learned
                    : can ? Common.UI.PerkNodeVisual.Available : Common.UI.PerkNodeVisual.Locked;
                States[node] = new(rank, can, statusKey.Translate(), reason, hasTrialReason, visual);
            }
            if (effectsChanged) RefreshEffects();
        }

        private MaterialStatus CheckMaterials(NeiyuCultivationNodeDef node, int rank)
        {
            var costs = node.CostsAt(rank);
            if (costs.NullOrEmpty()) return MaterialStatus.Ready;

            MaterialStatus status = MaterialStatus.Ready;
            foreach (var cost in costs)
            {
                int? count = Available(cost.thingDef);
                if (!count.HasValue) status = MaterialStatus.Pending;
                else if (count.Value < cost.count) return MaterialStatus.Missing;
            }
            return status;
        }

        internal bool LearnForDev(NeiyuCultivationNodeDef node)
        {
            if (!Prefs.DevMode || !State.Events.TryLearnForDev(node))
            {
                Result = "无法学习该节点。";
                return false;
            }
            RefreshStates(inventoryChanged: false);
            Select(node);
            return true;
        }

        internal Map LearnedOn { get; private set; }

        internal bool ConfirmLearn(NeiyuCultivationNodeDef node, int level)
        {
            if (node != Selected || Preview != level || !CanBuy
                || State.Tree.GetNodeLevel(node) != (node.ability != null ? 0 : level - 1))
            {
                Result = "MX_Cultivation_NodeChanged".Translate().ToString();
                return false;
            }
            int before = State.Tree.GetNodeLevel(node);
            bool success = CultivationService.TryLearn(Pawn, node, out string message);
            if (success && State.Tree.GetNodeLevel(node) > before && Pawn.Map == Find.CurrentMap)
                LearnedOn = Pawn.Map;
            InvalidateInventory();
            RefreshStates(inventoryChanged: true);
            if (success) Select(node);
            Result = message;
            (success ? SoundDefOf.Tick_High : SoundDefOf.ClickReject).PlayOneShotOnCamera();
            return success;
        }
    }

    internal sealed class CultivationEffectRow
    {
        public string Label, Before, After;
        public bool Heading;
        public bool HasValues => Before != null && After != null;
    }

    internal static class CultivationEffectText
    {
        private readonly record struct SkillField(string Label, Func<CultivationAbilityValues, float> Read,
            string Unit = null)
        {
            internal string Format(CultivationAbilityValues values) =>
                values == null || Read(values) < 0 ? "—" : FormatValue(Read(values), Unit);
        }

        private static readonly SkillField[] SkillFields =
        {
            new("MX_Cultivation_Radius", v => v.radius, "MX_Cultivation_Tiles"),
            new("MX_Cultivation_Range", v => v.range, "MX_Cultivation_Tiles"),
            new("MX_Cultivation_LandingDamage", v => v.damage),
            new("MX_Cultivation_Duration", v => v.durationTicks / 60f, "MX_Cultivation_Seconds"),
            new("MX_Cultivation_ArrowCount", v => v.shotCount, "MX_Cultivation_Arrows"),
            new("MX_Cultivation_StrikeBudget", v => v.strikeBudget)
        };
        private static readonly SkillField Cooldown =
            new("MX_Cultivation_Cooldown", v => v.cooldownTicks / 60f, "MX_Cultivation_Seconds");

        internal static string SkillSummary(CultivationAbilityValues values)
        {
            if (values == null) return "MX_Cultivation_UnlearnedHint".Translate().ToString();
            return string.Join("\n", SkillFields.Append(Cooldown).Where(f => f.Read(values) >= 0)
                .Select(f => "MX_Cultivation_StatAndValue".Translate(f.Label.Translate(), f.Format(values))));
        }

        private static void SpellRows(List<CultivationEffectRow> rows, CultivationAbilityValues before, CultivationAbilityValues after)
        {
            void Add(SkillField field)
            {
                if (field.Read(after) >= 0)
                    rows.Add(new() { Label = field.Label.Translate(), Before = field.Format(before), After = field.Format(after) });
            }
            void Extra(string id, string label, Func<CultivationAbilityValues, string> format) =>
                rows.Add(new() { Label = CultivationArt.Caption(id, label),
                    Before = before == null ? "—" : format(before), After = format(after) });

            foreach (var field in SkillFields) Add(field);
            if (after.warmupSeconds >= 0)
                Extra("Warmup", "蓄力时间", v => FormatValue(v.warmupSeconds, "MX_Cultivation_Seconds"));
            if (after.headlessDamage > 0)
                Extra("HeadlessDamage", "无头伤害", v => v.headlessDamage.ToString());
            if (after.strikeBudget > 0)
            {
                Extra("StrikeDamage", "每击伤害", v => v.strikeDamage.ToString());
                Extra("EmpDamage", "电磁伤害", v => v.empDamage.ToString());
                Extra("StrikeInterval", "雷击间隔", v => (v.strikeInterval.min / 60f).ToString("0.##")
                    + "–" + FormatValue(v.strikeInterval.max / 60f, "MX_Cultivation_Seconds"));
                Extra("Ignite", "点燃目标", v => v.ignite ? CultivationArt.Caption("Yes", "是") : CultivationArt.Caption("No", "否"));
            }
            Add(Cooldown);
        }

        public static List<CultivationEffectRow> Build(Pawn pawn, NeiyuCultivationNodeDef selected, int preview, int learned)
        {
            List<CultivationEffectRow> rows = new();
            if (selected == null) return rows;
            if (NeiyuPowerBalance.PassivesDisabled)
            { rows.Add(new() { Label = "MX_Cultivation_SealedEffects".Translate().ToString() }); return rows; }
            if (selected.IsExtension)
            {
                if (selected.valuesByLevel == null) return rows;
                string stat = selected.effect switch
                {
                    CultivationEffect.MoveSpeed => CultivationArt.Caption("MoveSpeed", "移动速度"),
                    CultivationEffect.ArmorFocus => "MX_Cultivation_ArmorPenetration".Translate().ToString(),
                    CultivationEffect.BowCooldown => CultivationArt.Caption("AttackInterval", "射击间隔"),
                    _ => CultivationArt.Caption("HitDamage", "普攻伤害")
                };
                string Value(int level) => level == 0 ? "—" : selected.effect == CultivationEffect.MoveSpeed
                    ? "+" + selected.ValueAt(level).ToString("0.##") + " " + CultivationArt.Caption("TilesPerSec", "格/秒")
                    : (selected.effect == CultivationEffect.BowCooldown ? "−" : "+")
                        + FormatValue(selected.ValueAt(level) * 100, "MX_Cultivation_Percent");
                rows.Add(new() { Label = stat, Before = Value(learned), After = Value(preview) });
                return rows;
            }
            int rank = selected.ability != null ? learned : CultivationService.Rank(pawn, selected.category);
            int target = selected.rank;
            if (selected.ability != null)
            {
                var before = CultivationService.Nodes.FirstOrDefault(n => n.ability == selected.ability && n.rank == rank)?.abilityValues;
                SpellRows(rows, before, selected.abilityValues);
                return rows;
            }
            if (selected.category == CultivationDefOf.MX_Neiyu_Cultivation_Halo)
            {
                float Capacity(int r) => 24 + CultivationService.Nodes.Where(n => n.category == selected.category && n.rank <= r).Sum(n => n.shieldCharges);
                Line(rows, "MX_Cultivation_ShieldCap".Translate().ToString(), Capacity(rank), Capacity(target));
                rows.Add(new() { Label = "MX_Cultivation_ShieldWeakCap".Translate().ToString() });
                return rows;
            }
            Dictionary<ThingDef, CultivationEquipmentBonus> Projection(int r)
            {
                Dictionary<ThingDef, CultivationEquipmentBonus> result = new();
                foreach (var node in CultivationService.Nodes.Where(n => n.category == selected.category && n.rank <= r))
                    if (node.equipmentEffects != null)
                        foreach (var effect in node.equipmentEffects)
                        {
                            if (!result.TryGetValue(effect.equipment, out var bonus)) result[effect.equipment] = bonus = new();
                            bonus.Add(effect);
                        }
                return result;
            }
            var current = Projection(rank); var next = Projection(target);
            foreach (var pair in next)
            {
                ThingDef def = pair.Key;
                var a = current.GetValueOrDefault(def) ?? new CultivationEquipmentBonus();
                var b = pair.Value;
                rows.Add(new() { Label = def.LabelCap, Heading = true });
                if (def.tools?.Count > 0)
                {
                    Line(rows, "MX_Cultivation_BaseDamage".Translate(),
                        def.tools[0].power + a.MeleeDamage, def.tools[0].power + b.MeleeDamage);
                    Line(rows, "MX_Cultivation_ArmorPenetration".Translate(),
                        (def.tools[0].armorPenetration + a.MeleePenetration) * 100f,
                        (def.tools[0].armorPenetration + b.MeleePenetration) * 100f, "MX_Cultivation_Percent");
                }
                foreach (var stat in b.Stats.Keys)
                    StatLine(rows, stat, def.statBases.GetStatOffsetFromList(stat) + a.Stats.GetValueOrDefault(stat), def.statBases.GetStatOffsetFromList(stat) + b.Stats[stat], false);
                foreach (var stat in b.Equipped.Keys)
                    StatLine(rows, stat, def.equippedStatOffsets.GetStatOffsetFromList(stat) + a.Equipped.GetValueOrDefault(stat), def.equippedStatOffsets.GetStatOffsetFromList(stat) + b.Equipped[stat], true);
                if (def.defName == "MX_Neiyu_Form_Bow")
                {
                    int baselineCount = DefDatabase<ThingDef>.GetNamed("MX_Bullet_BigSplitArrow").GetModExtension<SplitArrowExtension>().splitCount;
                    var shard = DefDatabase<ThingDef>.GetNamed("MX_Bullet_HomingShard").projectile;
                    Line(rows, "MX_Cultivation_SplitArrows".Translate(),
                        baselineCount + a.SplitCount, baselineCount + b.SplitCount, "MX_Cultivation_Arrows");
                    float baseDamage = shard.GetDamageAmount(1f, null);
                    Line(rows, "MX_Cultivation_SplitArrowDamage".Translate(),
                        baseDamage + a.ProjectileDamage, baseDamage + b.ProjectileDamage);
                    float basePenetration = shard.GetArmorPenetration(null);
                    Line(rows, "MX_Cultivation_SplitArrowPenetration".Translate(),
                        (basePenetration + a.ProjectilePenetration) * 100f,
                        (basePenetration + b.ProjectilePenetration) * 100f, "MX_Cultivation_Percent");
                }
            }
            return rows;
        }
        private static void StatLine(List<CultivationEffectRow> rows, StatDef stat, float a, float b, bool equipped)
        {
            string label = stat == StatDefOf.MeleeDodgeChance
                ? "MX_Cultivation_RawStat".Translate(stat.LabelCap).ToString() : stat.LabelCap.ToString();
            var sense = equipped ? ToStringNumberSense.Offset : ToStringNumberSense.Absolute;
            rows.Add(new() { Label = label, Before = a.ToStringByStyle(stat.ToStringStyleUnfinalized, sense), After = b.ToStringByStyle(stat.ToStringStyleUnfinalized, sense) });
        }
        private static void Line(List<CultivationEffectRow> rows, string label, float a, float b, string formatKey = null) =>
            rows.Add(new() { Label = label, Before = FormatValue(a, formatKey), After = FormatValue(b, formatKey) });

        private static string FormatValue(float value, string formatKey)
        {
            string number = value.ToString("0.##");
            return formatKey == null ? number : formatKey.Translate(number).ToString();
        }
    }
}
