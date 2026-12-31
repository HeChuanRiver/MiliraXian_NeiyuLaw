using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using MiliraXian.Characters.Common.Reactions;

namespace MiliraXian.Characters.Neiyu.Cultivation;

public sealed partial class Hediff_NeiyuCultivation
{
    private readonly record struct Objective(NeiyuCultivationNodeDef Node, int Target, bool Secondary);
    private readonly Dictionary<CultivationTrial, List<Objective>> listeners = new();
    private Dictionary<NeiyuCultivationNodeDef, int> firstProgress = new(), secondProgress = new();
    internal int ProgressRevision { get; private set; }

    private void RebuildTrialListeners()
    {
        listeners.Clear();
        foreach (var node in CultivationService.ExtensionNodes.Values)
        {
            if (node.trial == CultivationTrial.None || node.displayOnly || Tree.GetNodeLevel(node) >= node.maxLevel
                || !TrialPrerequisitesMet(node)) continue;
            Listen(node.trial, new(node, node.trialTarget, false));
            if (node.secondTrial != CultivationTrial.None) Listen(node.secondTrial, new(node, node.secondTarget, true));
        }
    }

    private void Listen(CultivationTrial trial, Objective objective)
    {
        if (!listeners.TryGetValue(trial, out var objectives)) listeners[trial] = objectives = new();
        objectives.Add(objective);
    }

    private void Count(CultivationTrial trial, int amount = 1)
    {
        if (NeiyuPowerBalance.PassivesDisabled || !listeners.TryGetValue(trial, out var objectives)) return;
        foreach (var objective in objectives)
        {
            var progress = objective.Secondary ? secondProgress : firstProgress;
            int previous = progress.GetValueOrDefault(objective.Node);
            if (previous >= objective.Target) continue;
            progress[objective.Node] = Math.Min(objective.Target, previous + amount);
            ProgressRevision++;
            if (trial != CultivationTrial.ColonyTime && progress[objective.Node] == objective.Target
                && !HasMissingTrial(objective.Node))
                Reactions.Offer(ReactionFace.Victory);
            else if (trial != CultivationTrial.ColonyTime && objective.Target >= 4
                && previous < objective.Target / 2 && progress[objective.Node] >= objective.Target / 2)
                Reactions.InsightMoment();
        }
    }

    internal bool TrialPrerequisitesMet(NeiyuCultivationNodeDef node) =>
        node.prerequisites?.All(p => Tree.GetNodeLevel(p.node) >= p.minLevel) != false;

    internal bool HasMissingTrial(NeiyuCultivationNodeDef node) =>
        node.trial != CultivationTrial.None && Tree.GetNodeLevel(node) < node.maxLevel && TrialPrerequisitesMet(node)
        && (firstProgress.GetValueOrDefault(node) < node.trialTarget || secondProgress.GetValueOrDefault(node) < node.secondTarget);

    internal string MissingTrial(NeiyuCultivationNodeDef node) => HasMissingTrial(node) ? TrialText(node) : null;

    internal int TrialCount(NeiyuCultivationNodeDef node, bool secondary = false) =>
        Tree.GetNodeLevel(node) >= node.maxLevel ? (secondary ? node.secondTarget : node.trialTarget)
        : (secondary ? secondProgress : firstProgress).GetValueOrDefault(node);

    internal string TrialText(NeiyuCultivationNodeDef node)
    {
        string first = CultivationTrials.Label(node.trial) + "  " + CultivationTrials.ProgressText(node.trial, TrialCount(node), node.trialTarget);
        return node.secondTrial == CultivationTrial.None ? first
            : first + "\n" + CultivationTrials.Label(node.secondTrial) + "  "
                + CultivationTrials.ProgressText(node.secondTrial, TrialCount(node, secondary: true), node.secondTarget);
    }

    private void ExposeTrials()
    {
        // The old shared totals did not record which prerequisites were met at the time.
        Scribe_Collections.Look(ref firstProgress, "nodeTrialProgress", LookMode.Def, LookMode.Value);
        Scribe_Collections.Look(ref secondProgress, "nodeSecondTrialProgress", LookMode.Def, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            firstProgress ??= new();
            secondProgress ??= new();
        }
    }
}
