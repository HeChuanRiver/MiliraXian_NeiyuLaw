using System;
using System.Collections.Generic;
using System.Linq;
using MiliraXian.Characters.Common.PerkSystem;
using MiliraXian.Characters.Common.UI;
using UnityEngine;
using Verse;
using static MiliraXian.Characters.Neiyu.Cultivation.CultivationArt;
using static MiliraXian.Characters.Neiyu.Cultivation.CultivationViewModel;
using Node = MiliraXian.Characters.Neiyu.Cultivation.NeiyuCultivationNodeDef;
using Branch = MiliraXian.Characters.Common.PerkSystem.CharacterPerkCategoryDef;

namespace MiliraXian.Characters.Neiyu.Cultivation;

internal sealed partial class CultivationView
{
    private (Branch branch, int version) trialRevision;
    private (Node node, CharacterTrialCard card, float height)[] trialRows;
    private float listWidth, listHeight;

    private IEnumerable<Node> TrialNodes(Branch branch) =>
        model.Branches[branch].Where(n => n.trial != CultivationTrial.None)
            .OrderBy(n => model.States[n].Rank >= n.maxLevel)
            .ThenBy(n => !model.State.TrialPrerequisitesMet(n));

    private void TrialList(Rect r)
    {
        const float gap = 9;
        float width = r.width - 18;
        float titleWidth = Mathf.Min(176, width * .29f);
        float barWidth = width - titleWidth - 28;
        string tip = Current == model.Root?.category ? "MX_Cultivation_TrialCombatRules".Translate()
            : Caption("TrialStart", "满足前置后开始计数。同一节点的各级共用试炼进度。");
        if (trialRevision != (Current, model.Version) || listWidth != width)
        {
            listWidth = width;
            trialRevision = (Current, model.Version);
            trialRows = TrialNodes(Current).Select(n =>
            {
                var card = Card(model.State, n, true);
                float height = card.Note.NullOrEmpty() ? Objectives(card, 0, 0, barWidth, false)
                    : Theme.Height(card.Note, barWidth);
                return (n, card, Mathf.Max(78, height + 30));
            }).ToArray();
            listHeight = trialRows.Sum(row => row.height + gap) + Theme.Height(tip, width, GameFont.Tiny) + 18;
        }
        if (trialRows.Length == 0)
        {
            Center(r, "MX_Cultivation_TrialNone".Translate(), Muted);
            return;
        }
        Widgets.BeginScrollView(r, ref listScroll, new Rect(0, 0, width, Mathf.Max(r.height, listHeight)));
        try
        {
            float y = 4;
            foreach (var (node, card, height) in trialRows)
            {
                Rect row = new(0, y, width, height);
                bool chosen = Selected == node;
                bool click = PerkButtonInput.Button(row, true, out var pointer);
                bool hover = pointer != PerkPointer.Idle;
                Color tone = card.Visual == PerkNodeVisual.Mastered ? Gold
                    : card.Visual == PerkNodeVisual.Locked ? Muted : Accent;
                if (Repaint)
                {
                    Widgets.DrawBoxSolid(row, Color.Lerp(Navy, chosen ? Pink : Accent, hover ? .17f : chosen ? .11f : .035f));
                    Border(row, chosen ? Pink : hover ? Accent : Rule);
                    if (chosen) Widgets.DrawBoxSolid(new Rect(0, y, 3, height), Pink);
                }
                float x = titleWidth > 148 ? 56 : 12;
                if (x > 12) Stamp(node, Square(new Vector2(29, row.center.y), 36), tone);
                LineText(new Rect(x, row.center.y - 26, titleWidth - x, 25), card.Title, chosen ? Pink : Ink);
                Theme.Label(new Rect(x, row.center.y + 1, titleWidth - x, 25), card.Status, tone, GameFont.Tiny);
                if (card.Note.NullOrEmpty()) Objectives(card, titleWidth + 8, y + 15, barWidth, true);
                else Theme.Label(new Rect(titleWidth + 8, y + 8, barWidth, height - 16), card.Note, Muted, GameFont.Small, TextAnchor.MiddleLeft);
                if (click) Pick(node);
                y += height + gap;
            }
            Theme.TextBlock(width, ref y, tip, Muted, GameFont.Tiny);
        }
        finally { Widgets.EndScrollView(); }
    }

    private static float Objectives(CharacterTrialCard card, float x, float y, float width, bool draw)
    {
        y = CharacterTrialCard.Objective(Theme, x, y, width, card.Primary, Gold, draw);
        return card.Secondary is { } second
            ? CharacterTrialCard.Objective(Theme, x, y + 8, width, second, Gold, draw) : y;
    }

    private static CharacterTrialCard Card(Hediff_NeiyuCultivation state, NeiyuCultivationNodeDef node, bool overview = false)
    {
        var primary = Objective(node.trial, state.TrialCount(node), node.trialTarget);
        CharacterTrialObjective? secondary = node.secondTrial == CultivationTrial.None ? null
            : Objective(node.secondTrial, state.TrialCount(node, secondary: true), node.secondTarget);
        var visual = PerkNodeVisual.Learned;
        string status, note = null;
        if (primary.Complete && secondary?.Complete != false)
        {
            visual = PerkNodeVisual.Mastered;
            status = CharacterTrialCard.CompleteLabel;
        }
        else if (NeiyuPowerBalance.PassivesDisabled)
        {
            visual = PerkNodeVisual.Locked;
            status = "MX_Cultivation_Sealed".Translate();
        }
        else if (!state.TrialPrerequisitesMet(node))
        {
            visual = PerkNodeVisual.Locked;
            status = "MX_Cultivation_PrerequisiteRequired".Translate();
            if (overview)
            {
                var missing = node.prerequisites.Where(p => state.Tree.GetNodeLevel(p.node) < p.minLevel)
                    .Select(p => p.node.LabelCap + (p.minLevel > 1 ? $" ×{p.minLevel}" : ""));
                note = CharacterTrialCard.Caption("Prerequisites", "需领悟 {0}").Formatted(string.Join("、", missing)).ToString();
            }
        }
        else status = CharacterTrialCard.ActiveLabel;

        return new CharacterTrialCard(overview ? node.LabelCap : "MX_Cultivation_Trials".Translate(), status,
            visual, primary, secondary, overview ? Icon(node) : null, note);
    }

    private static CharacterTrialObjective Objective(CultivationTrial trial, int current, int target) =>
        new(CultivationTrials.Label(trial), current, target, CultivationTrials.ProgressText(trial, current, target));
}
