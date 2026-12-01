using System;
using System.Linq;
using MiliraXian.Characters.Common.PerkSystem;
using MiliraXian.Characters.Common.UI;
using UnityEngine;
using Verse;
using static MiliraXian.Characters.Neiyu.Cultivation.CultivationArt;

namespace MiliraXian.Characters.Neiyu.Cultivation;

internal sealed class Dialog_NeiyuCultivationTrials : CharacterTrialWindow
{
    private readonly Hediff_NeiyuCultivation state;
    private readonly IGrouping<CharacterPerkCategoryDef, NeiyuCultivationNodeDef>[] routes;
    private CharacterTrialCard[] cards;
    private (int page, int tree, int progress, int power) cardRevision = (-1, -1, -1, -1);

    internal Dialog_NeiyuCultivationTrials(CultivationViewModel model)
        : this(model, model.Nodes.Where(n => n.trial != CultivationTrial.None)
            .OrderBy(n => n.displayOrder).GroupBy(n => n.category).OrderBy(route => route.Key.displayOrder).ToArray()) { }

    private Dialog_NeiyuCultivationTrials(CultivationViewModel model,
        IGrouping<CharacterPerkCategoryDef, NeiyuCultivationNodeDef>[] routes)
        : base(Theme, TreeBackdrop, Emblem, "MX_Cultivation_TrialLog".Translate(), model.Pawn,
            Math.Max(0, Array.FindIndex(routes, route => route.Key == (model.Category ?? model.Selected?.category))))
    {
        state = model.State;
        this.routes = routes;
    }

    protected override int PageCount => Math.Max(1, routes.Length);
    protected override string PageLabel(int page) => routes.Length == 0 ? "MX_Cultivation_Trials".Translate() : routes[page].Key.LabelCap;

    protected override float DrawPage(float width, bool draw)
    {
        if (routes.Length == 0)
        {
            string empty = "MX_Cultivation_TrialNone".Translate();
            float height = Theme.Height(empty, width);
            if (draw) Theme.Label(new Rect(0, 0, width, height), empty, Muted);
            return height;
        }
        var revision = (Page, state.Tree.Revision, state.ProgressRevision, NeiyuPowerBalance.Revision);
        if (cardRevision != revision)
        {
            cardRevision = revision;
            cards = routes[Page].Select(node => Card(state, node, overview: true)).ToArray();
        }
        return CharacterTrialCard.DrawGrid(Theme, cards, width, Pink, draw);
    }

    internal static CharacterTrialCard Card(Hediff_NeiyuCultivation state, NeiyuCultivationNodeDef node, bool overview = false)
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
