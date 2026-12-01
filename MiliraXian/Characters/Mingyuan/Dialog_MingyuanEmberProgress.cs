using System;
using System.Linq;
using MiliraXian.Characters.Common.UI;
using UnityEngine;
using Verse;
using static MiliraXian.Characters.Mingyuan.MingyuanEmberArt;

namespace MiliraXian.Characters.Mingyuan;

internal sealed class Dialog_MingyuanEmberProgress : CharacterTrialWindow
{
    private static readonly EmberTrial[] Trials = Enum.GetValues<EmberTrial>().Where(trial => trial != EmberTrial.None).ToArray();
    private readonly MingyuanEmberBook book;
    private readonly string[] relatedNodes;
    private readonly CharacterTrialCard[] cards = new CharacterTrialCard[Trials.Length];
    private readonly string resourceRules, experienceRules, castRewardInterval;

    internal Dialog_MingyuanEmberProgress(MingyuanEmberBook book)
        : base(Theme, Backdrop, Icon(MingyuanEmberBook.Config.Nodes.First(n => n.effect == EmberEffect.Origin)),
            T("Trials", "试炼与资源"), book.Pawn)
    {
        this.book = book;
        var config = MingyuanEmberBook.Config;
        relatedNodes = Trials.Select(trial => string.Join("、", config.Nodes.Where(n => n.trial == trial)
            .Select(n => n.LabelCap.ToString()))).ToArray();
        resourceRules = T("ResourceRules", "每施法{0}次、用生命燃烧造成{1}点伤害，或在战斗中用护焰治好{2}点伤势，各得1灰烬。\n每积累{3}点战斗经历，获得1焰识。\n每项试炼奖励{4}焰识、{5}灰烬。")
            .Formatted(config.castsPerAsh, config.burnDamagePerAsh, config.shieldRepairPerAsh,
                config.experiencePerInsight, config.trialInsightReward, config.trialAshReward).ToString();
        experienceRules = T("ExperienceRules", "战斗中每次计入奖励的施法、靠伤害或治疗拿到的每点灰烬，以及每名带有生命燃烧的敌人死亡，各增加1点战斗经历。");
        castRewardInterval = T("CastRewardInterval", "战斗中施法每{0}秒最多计入一次资源奖励，试炼按实际施法次数计算。")
            .Formatted((config.resourceEventCooldownTicks / 60f).ToString("0.#")).ToString();
    }

    protected override int PageCount => 2;
    protected override string PageLabel(int page) => page == 0 ? T("TrialEntry", "试炼") : T("ResourcePage", "资源");

    protected override float DrawPage(float width, bool draw)
    {
        if (Page == 1) return DrawResources(width, draw);
        if (!draw)
        {
            for (int i = 0; i < Trials.Length; i++)
            {
                string note = relatedNodes[i].NullOrEmpty() ? null
                    : T("RelatedTrialNodes", "关联节点  {0}").Formatted(relatedNodes[i]).ToString();
                cards[i] = Card(book, Trials[i], note);
            }
        }
        return CharacterTrialCard.DrawGrid(Theme, cards, width, Highlight, draw);
    }

    internal static CharacterTrialCard Card(MingyuanEmberBook book, EmberTrial trial, string note = null)
    {
        float current = book.TrialProgress(trial), target = book.TrialTarget(trial);
        string currentText = current.ToString("0.##"), targetText = target.ToString("0.##");
        if (current < target && currentText == targetText) currentText = "< " + targetText;
        CharacterTrialObjective objective = new(null, current, target, currentText + " / " + targetText);
        string status = objective.Complete ? CharacterTrialCard.CompleteLabel
            : MingyuanPowerBalance.Sealed ? T("SealedState", "已封印") : CharacterTrialCard.ActiveLabel;
        PerkNodeVisual visual = objective.Complete ? PerkNodeVisual.Mastered
            : MingyuanPowerBalance.Sealed ? PerkNodeVisual.Locked : PerkNodeVisual.Learned;
        return new CharacterTrialCard(book.TrialDescription(trial), status, visual, objective, Note: note);
    }

    private float DrawResources(float width, bool draw)
    {
        const float gap = 10, padding = 12;
        var metrics = new[]
        {
            (T("Insight", "焰识"), book.Insight), (T("Ash", "灰烬"), book.Ash), (T("Experience", "累计战斗经历"), book.Experience)
        };
        float tileWidth = (width - gap * (metrics.Length - 1)) / metrics.Length;
        float labelWidth = tileWidth - padding * 2;
        float labelHeight = 0, valueHeight = 0;
        foreach (var (label, value) in metrics)
        {
            labelHeight = Mathf.Max(labelHeight, Height(label, labelWidth, GameFont.Tiny));
            valueHeight = Mathf.Max(valueHeight, Height(value.ToString(), labelWidth, GameFont.Medium));
        }
        float tileHeight = padding * 2 + labelHeight + valueHeight + 4;
        if (draw)
        {
            for (int i = 0; i < metrics.Length; i++)
            {
                var (label, value) = metrics[i];
                float x = (tileWidth + gap) * i;
                Widgets.DrawBoxSolid(new Rect(x, 0, tileWidth, tileHeight), Dark);
                Widgets.DrawBoxSolid(new Rect(x, 0, tileWidth, 2), Rule);
                Label(new Rect(x + padding, padding, labelWidth, labelHeight), label, Muted, GameFont.Tiny);
                Label(new Rect(x + padding, padding + labelHeight + 4, labelWidth, valueHeight), value.ToString(), Highlight, GameFont.Medium);
            }
        }

        float y = tileHeight + 14;
        y += ResourceSection(width, y, T("ResourceSources", "资源获取"), resourceRules, null, draw);
        y += 10;
        y += ResourceSection(width, y, T("CombatExperience", "战斗经历"), experienceRules, castRewardInterval, draw);
        return y;
    }

    private static float ResourceSection(float width, float y, string title, string text, string note, bool draw)
    {
        const float pad = 14;
        float labelWidth = width - pad * 2;
        float titleHeight = Height(title, labelWidth);
        float textHeight = Height(text, labelWidth);
        float noteHeight = note == null ? 0 : Height(note, labelWidth, GameFont.Tiny) + 8;
        float height = pad * 2 + titleHeight + 6 + textHeight + noteHeight;
        if (draw)
        {
            Widgets.DrawBoxSolid(new Rect(0, y, width, height), Dark);
            Widgets.DrawBoxSolid(new Rect(0, y, 2, height), Gold);
            Label(new Rect(pad, y + pad, labelWidth, titleHeight), title, Highlight);
            float textY = y + pad + titleHeight + 6;
            Label(new Rect(pad, textY, labelWidth, textHeight), text, Ink);
            if (noteHeight > 0)
                Label(new Rect(pad, textY + textHeight + 8, labelWidth, noteHeight - 8), note, Muted, GameFont.Tiny);
        }
        return height;
    }
}
