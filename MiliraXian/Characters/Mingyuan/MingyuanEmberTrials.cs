using System.Collections.Generic;
using MiliraXian.Characters.Common.PerkSystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

public sealed partial class MingyuanEmberBook
{
    private sealed class TrialRecord : IExposable
    {
        public float progress;
        public int streak, lastOverburnTick = -2;
        public Dictionary<AbilityDef, int> combo;

        public void ExposeData()
        {
            Scribe_Values.Look(ref progress, "progress");
            Scribe_Values.Look(ref streak, "streak");
            Scribe_Values.Look(ref lastOverburnTick, "lastOverburnTick", -2);
            Scribe_Collections.Look(ref combo, "combo", LookMode.Def, LookMode.Value);
        }
    }

    private Dictionary<CharacterPerkNodeDef, TrialRecord> trials = new();
    private readonly Dictionary<EmberTrial, List<MingyuanEmberNodeDef>> trialListeners = new();
    private int trialRevision = -1, trialSealRevision = -1;

    private void ExposeTrials()
    {
        Scribe_Collections.Look(ref trials, "emberNodeTrials", LookMode.Def, LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.LoadingVars) trials ??= new();
    }

    internal bool TrialUnlocked(MingyuanEmberNodeDef node) =>
        (node.branchInvestment == 0 || Spent(node.category) >= node.branchInvestment) && Handler.PrerequisitesMet(node, out _);

    private void RefreshTrialListeners()
    {
        if (trialRevision == Tree.Revision && trialSealRevision == MingyuanPowerBalance.Profile.Revision) return;
        trialRevision = Tree.Revision;
        trialSealRevision = MingyuanPowerBalance.Profile.Revision;
        foreach (var listeners in trialListeners.Values) listeners.Clear();
        foreach (var node in Config.Nodes)
        {
            if (node.trial == EmberTrial.None) continue;
            trials.TryGetValue(node, out var record);
            if (Tree.HasNode(node))
            {
                // Learned nodes also cover old saves and developer grants, without paying another reward.
                record ??= trials[node] = new();
                record.progress = TrialTarget(node.trial);
            }
            if (record?.progress >= TrialTarget(node.trial)) continue;
            if (MingyuanPowerBalance.Sealed || !TrialUnlocked(node))
            {
                if (record != null)
                {
                    record.combo?.Clear();
                    record.streak = 0;
                }
                continue;
            }
            if (!trialListeners.TryGetValue(node.trial, out var listeners))
                trialListeners[node.trial] = listeners = new();
            listeners.Add(node);
        }
    }

    internal float TrialProgress(MingyuanEmberNodeDef node) => Tree.HasNode(node)
        ? TrialTarget(node.trial) : trials.GetValueOrDefault(node)?.progress ?? 0f;
    internal bool TrialComplete(MingyuanEmberNodeDef node) =>
        node.trial == EmberTrial.None || TrialProgress(node) >= TrialTarget(node.trial);

    internal void ObserveOverburn(bool active)
    {
        if (active && (Pawn.Drafted || InCombat) && CanEarn) AdvanceTrials(EmberTrial.Overburn);
    }

    private void AdvanceTrials(EmberTrial trial, float amount = 1f, AbilityDef ability = null)
    {
        RefreshTrialListeners();
        if (!trialListeners.TryGetValue(trial, out var nodes)) return;
        float target = TrialTarget(trial);
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            var node = nodes[i];
            if (!trials.TryGetValue(node, out var record)) trials[node] = record = new();
            if (trial == EmberTrial.Overburn)
            {
                record.streak = record.lastOverburnTick == Now - 1 ? record.streak + 1 : 1;
                record.lastOverburnTick = Now;
                record.progress = Mathf.Max(record.progress, record.streak);
            }
            else
            {
                if (ability != null && !CompletedCombo(record.combo ??= new(), ability)) continue;
                record.progress = Mathf.Min(target, record.progress + amount);
            }
            if (record.progress < target) continue;
            insight += Config.trialInsightReward;
            ash += Config.trialAshReward;
            nodes.RemoveAt(i);
        }
    }
}
