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
    private static string Level(int value) => Caption("PreviewLevel", "{0} 级").Formatted(value).ToString();

    private string StatusText(Node n, int lv)
    {
        var state = model.States[model.At(n, lv)];
        if (NeiyuPowerBalance.PassivesDisabled) return state.Status;
        int rank = model.Rank(n);
        if (lv <= rank) return rank == model.Max(n) && lv == rank
            ? "MX_Cultivation_Mastered".Translate() : "MX_Cultivation_Learned".Translate();
        if (lv > rank + 1) return Caption("PreviousFirst", "先领悟 {0} 级").Formatted(lv - 1).ToString();
        if (!state.CanLearn) return state.Status;
        return rank > 0 ? "MX_Cultivation_UpgradeAvailable".Translate() : Caption("Ready", "可领悟");
    }

    private static void Panel(Rect r)
    {
        if (!Repaint) return;
        Widgets.DrawBoxSolid(r, new Color(.041f, .089f, .157f, .93f));
        Border(r, Rule);
        Border(r.ContractedBy(4), Alpha(Rule, .25f));
        for (int i = 0; i < 4; i++)
        {
            bool right = i % 2 != 0, bottom = i >= 2;
            float x = right ? r.xMax - 1 : r.x, y = bottom ? r.yMax - 1 : r.y;
            Color gold = Alpha(Gold, .84f);
            RuleAt(x - (right ? 18 : 0), y, 19, gold);
            Widgets.DrawBoxSolid(new Rect(x, y - (bottom ? 18 : 0), 1, 19), gold);
        }
    }

    private void Details(Rect r)
    {
        Panel(r);
        Node n = Selected;
        int rank = model.Rank(n), max = model.Max(n), lv = model.Preview;
        if (confirmation != n || confirmLevel != lv || !model.CanBuy) confirmation = null;
        float pad = Mathf.Clamp(r.width * .055f, 14, 24);
        Rect inner = r.ContractedBy(pad);
        float d = Mathf.Min(61, inner.width * .19f);
        Stamp(n, new Rect(inner.x, inner.y, d, d), Pink);
        string title = Name(n);
        float x = inner.x + d + 13, w = inner.xMax - x;
        bool dev = Prefs.DevMode && model.States[n].Rank < n.maxLevel;
        float nameWidth = w - (dev ? 47 : 0);
        string meta = n == model.Origin ? "MX_Cultivation_Path".Translate() : n.ability == null ? n.category.LabelCap
            : Hediff_NeiyuCultivation.SpellForm(n.ability) switch
            {
                1 => Caption("FlowerForm", "花形态"), 2 => Caption("SwordForm", "剑形态"),
                4 => Caption("BowForm", "弓形态"), _ => n.category.LabelCap.ToString()
            };
        var font = Theme.Height(title, nameWidth, GameFont.Medium) <= 37 ? GameFont.Medium : GameFont.Small;
        Theme.Label(new Rect(x, inner.y - 3, nameWidth, 33), title, Ink, font, TextAnchor.MiddleLeft);
        if (dev && Button(new Rect(inner.xMax - 46, inner.y, 46, 27), "DEV"))
        {
            DevLearn(n);
            return;
        }
        string status = StatusText(n, lv);
        Color tone = model.CanBuy ? Accent : lv <= rank && !NeiyuPowerBalance.PassivesDisabled ? Gold : Pink;
        float split = Mathf.Clamp(w * .43f, 64, 100);
        Theme.Label(new Rect(x, inner.y + 29, split, 24), meta, Muted, GameFont.Tiny, TextAnchor.MiddleLeft);
        Theme.Label(new Rect(x + split, inner.y + 29, w - split, 24), status, tone, GameFont.Tiny, TextAnchor.MiddleLeft);
        float top = inner.y + Mathf.Max(d, 54) + 11;
        if (max > 1)
        {
            float step = (inner.width + 6) / max;
            for (int i = 1; i <= max; i++)
            {
                Rect tab = new(inner.x + (i - 1) * step, top, step - 6, 32);
                if (Button(tab, Level(i), lv == i))
                {
                    Pick(n, i);
                    return;
                }
                if (i <= rank || i > rank + 1)
                    Symbol(new Rect(tab.x + 3, tab.y + 8, 16, 16), i <= rank ? Mark.Done : Mark.Locked, i <= rank ? Gold : Muted);
            }
            top += 43;
        }
        Rect action = new(inner.x, inner.yMax - 43, inner.width, 43);
        float bottom = action.y - 10;
        if (confirmation != null || !model.Result.NullOrEmpty())
        {
            string note = confirmation != null
                ? Caption("ConfirmCost", "消耗所列材料，领悟「{0}」{1}。").Formatted(title, max > 1 ? Level(lv) : "").ToString()
                : model.Result;
            float height = Mathf.Min(54, Theme.Height(note, inner.width, GameFont.Tiny));
            Theme.Label(new Rect(inner.x, bottom - height, inner.width, height), note, confirmation != null ? Pink : Accent,
                GameFont.Tiny, TextAnchor.MiddleCenter);
            bottom -= height + 6;
        }
        Rect scroll = new(inner.x, top, inner.width + 8, bottom - top);
        float width = scroll.width - 17;
        Rect content = new(0, 0, width, Mathf.Max(scroll.height, contentHeight));
        if (confirmation != null) detailsScroll.y = Mathf.Max(0, content.height - scroll.height);
        Widgets.BeginScrollView(scroll, ref detailsScroll, content);
        Node jump = null;
        int jumpLevel = 0;
        int route = -1;
        try
        {
            float y = 0;
            string summary = model.At(n, 1).bookSummary;
            Theme.TextBlock(width, ref y, summary.NullOrEmpty() ? n.EffectText(lv) : summary, Ink);
            if (model.Effects.Count > 0) Effects(width, ref y, n, rank, lv);
            if (n == model.Origin)
            {
                Section(width, ref y, Caption("Progress", "修行进度"), "MX_Cultivation_Invested".Translate());
                for (int i = 0; i <= model.Categories.Count; i++)
                {
                    Branch branch = i < model.Categories.Count ? model.Categories[i] : null;
                    string name = branch == null ? "MX_Cultivation_Foundation".Translate() : branch.LabelCap;
                    if (Button(new Rect(0, y, width, 38), name + "      " + model.Investment(branch))) route = i;
                    y += 45;
                }
            }
            else
            {
                Requirements(n, width, ref y, ref jump, ref jumpLevel);
                if (!n.story.NullOrEmpty())
                {
                    Section(width, ref y, Caption("Memory", "记忆"));
                    Theme.TextBlock(width, ref y, n.story, Muted, GameFont.Tiny);
                }
                var state = model.States[n];
                if (lv == rank + 1 && !state.CanLearn && !state.HasTrialReason && !state.Reason.NullOrEmpty()
                    && n.prerequisites?.Any(p => !model.Met(p)) != true && n.requiresAll?.Any(c => !c.IsSatisfied(model.Pawn, null)) != true)
                    Theme.TextBlock(width, ref y, state.Reason, Muted, GameFont.Tiny);
                var costs = n.CostsAt(n.ability != null ? 0 : lv - 1);
                if (lv > rank && !costs.NullOrEmpty())
                {
                    y = Mathf.Max(y, scroll.height - 44 - costs.Count * 28);
                    Section(width, ref y, Caption("Cost", "所需材料"), Caption("Stock", "持有 / 需要"));
                    foreach (var cost in costs)
                    {
                        ThingDef def = cost.thingDef;
                        int? count = model.Available(def);
                        Color color = !count.HasValue ? Muted : count < cost.count ? Pink : Accent;
                        Theme.Texture(new Rect(0, y + 4, 20, 20), MaterialIcon(def), Accent);
                        LineText(new Rect(27, y, width - 125, 28), def.LabelCap, Ink);
                        LineText(new Rect(width - 101, y, 101, 28), model.InventoryText(count) + " / " + cost.count,
                            color, TextAnchor.MiddleRight);
                        y += 28;
                    }
                }
            }
            contentHeight = y + 2;
        }
        finally { Widgets.EndScrollView(); }

        if (route >= 0)
        {
            trials = expanded = false;
            Choose(route < model.Categories.Count ? model.Categories[route] : null);
            return;
        }
        if (jump != null)
        {
            trials = expanded = false;
            Pick(jump, jumpLevel);
            return;
        }
        if (confirmation != null)
        {
            float cancel = action.width * .31f;
            if (Button(new Rect(action.x, action.y, cancel, action.height), Caption("Cancel", "取消")))
                confirmation = null;
            else if (Button(new Rect(action.x + cancel + 7, action.y, action.width - cancel - 7, action.height),
                         rank > 0 ? Caption("ConfirmUpgrade", "确认升级") : Caption("ConfirmLearn", "确认领悟"),
                         filled: true, tint: Pink))
            {
                bool success = model.ConfirmLearn(confirmation, confirmLevel);
                ResetSelection();
                if (success) learnedAt = selectedAt;
            }
        }
        else
        {
            string actionText = !model.CanBuy ? status : rank > 0
                ? Caption("UpgradeTo", "升级至 {0} 级").Formatted(lv).ToString() : "MX_Cultivation_Learn".Translate();
            if (Button(action, actionText, enabled: model.CanBuy, icon: model.CanBuy ? Feather : null, filled: true))
            {
                confirmation = n;
                confirmLevel = lv;
            }
            if (!model.CanBuy && !model.States[n].Reason.NullOrEmpty())
                TooltipHandler.TipRegion(action, model.States[n].Reason);
        }
    }

    private void DevLearn(Node n)
    {
        bool success = model.LearnForDev(n);
        ResetSelection();
        if (success) learnedAt = selectedAt;
    }

    private static void Section(float width, ref float y, string title, string extra = null)
    {
        y += 6;
        RuleAt(0, y, width);
        y += 6;
        Theme.Label(new Rect(0, y, width * .59f, 24), title, Muted, GameFont.Tiny, TextAnchor.MiddleLeft);
        if (extra != null)
            Theme.Label(new Rect(width * .55f, y, width * .45f, 24), extra, Muted, GameFont.Tiny, TextAnchor.MiddleRight);
        y += 29;
    }

    private void Effects(float width, ref float y, Node n, int rank, int lv)
    {
        bool compare = n.OnMainTree ? rank > 0 && lv > rank : rank == 0;
        float labelWidth = width * .39f, column = (width - labelWidth - 18) * .5f;
        if (!NeiyuPowerBalance.PassivesDisabled)
        {
            y += 4;
            RuleAt(0, y, width);
            y += 6;
            Theme.Label(new Rect(0, y, labelWidth, 24), "MX_Cultivation_Effects".Translate(), Muted, GameFont.Tiny, TextAnchor.MiddleLeft);
            if (compare)
                Theme.Label(new Rect(labelWidth, y, column, 24), n.OnMainTree ? Level(rank) : Caption("Current", "当前"),
                    Muted, GameFont.Tiny, TextAnchor.MiddleRight);
            Theme.Label(new Rect(width - column, y, column, 24), n.OnMainTree ? Level(lv) : Caption("ThisTier", "本阶"),
                Muted, GameFont.Tiny, TextAnchor.MiddleRight);
            y += 26;
        }
        foreach (var row in model.Effects)
        {
            if (!row.HasValues)
            {
                Theme.TextBlock(width, ref y, row.Label, row.Heading ? Gold : Muted, GameFont.Tiny);
                continue;
            }
            bool changed = compare && row.Before != row.After;
            float textWidth = changed ? labelWidth : width * .51f;
            float valueWidth = changed ? column : width * .48f;
            GameFont font = Text.CalcSize(row.Label).x <= textWidth - 3 && Text.CalcSize(row.After).x <= valueWidth
                && (!changed || Text.CalcSize(row.Before).x <= column) ? GameFont.Small : GameFont.Tiny;
            float height = Mathf.Max(27, Theme.Height(row.Label, textWidth - 2, font));
            height = Mathf.Max(height, Theme.Height(row.After, valueWidth, font));
            if (changed) height = Mathf.Max(height, Theme.Height(row.Before, column, font));
            Theme.Label(new Rect(0, y, textWidth - 2, height), row.Label, Ink, font, TextAnchor.MiddleLeft);
            if (changed)
            {
                Theme.Label(new Rect(labelWidth, y, column, height), row.Before, Muted, font, TextAnchor.MiddleRight);
                Center(new Rect(labelWidth + column, y, 18, height), "→", Accent);
            }
            Theme.Label(new Rect(width - valueWidth, y, valueWidth, height), row.After,
                compare && !changed ? Muted : Accent, font, TextAnchor.MiddleRight);
            y += height;
        }
    }

    private void Requirements(Node n, float width, ref float y, ref Node jump, ref int jumpLevel)
    {
        if (n.prerequisites is { Count: > 0 })
        {
            bool Visible(CharacterPerkNodeRef req) => req.node is Node parent && (!Same(n, parent) || !model.Met(req));
            int total = n.prerequisites.Count(Visible);
            if (total > 0)
            {
                int done = n.prerequisites.Count(p => Visible(p) && model.Met(p));
                Section(width, ref y, Caption("Parents", "前置节点"), done + " / " + total);
                int columns = total > 1 && width >= 238 ? 2 : 1;
                float step = (width + 6) / columns;
                int i = 0;
                foreach (var req in n.prerequisites)
                {
                    if (!Visible(req)) continue;
                    Node parent = (Node)req.node;
                    int needed = parent.ability == null ? req.minLevel : parent.rank;
                    bool met = model.Met(req);
                    Rect r = new(i % columns * step, y + i / columns * 38, step - 6, 32);
                    bool click = PerkButtonInput.Button(r, true, out var pointer);
                    if (Repaint)
                    {
                        Widgets.DrawBoxSolid(r, Alpha(met ? Accent : Pink, pointer == PerkPointer.Idle ? .06f : .18f));
                        Border(r, pointer != PerkPointer.Idle ? Ink : Rule);
                    }
                    LineText(new Rect(r.x + 7, r.y, r.width - 40, 32), Name(parent), met ? Ink : Pink);
                    if (met) Symbol(new Rect(r.xMax - 25, r.y + 7, 18, 18), Mark.Done, Accent);
                    else Center(new Rect(r.xMax - 35, r.y, 33, 32), needed > 1 ? model.Rank(parent) + "/" + needed : "›", Pink, GameFont.Tiny);
                    if (click)
                    {
                        jump = parent;
                        jumpLevel = met ? needed : model.Next(parent);
                    }
                    i++;
                }
                y += (total + columns - 1) / columns * 38;
            }
        }
        if (model.Preview > model.Rank(n) && n.requiresAll != null)
            foreach (var condition in n.requiresAll)
                Theme.TextBlock(width, ref y, condition.GetProgressText(model.Pawn, null),
                    condition.IsSatisfied(model.Pawn, null) ? Accent : Pink, GameFont.Tiny);
        if (n.trial != CultivationTrial.None)
        {
            var card = Card(model.State, n);
            Section(width, ref y, "MX_Cultivation_TrialLog".Translate(), card.Status);
            y = Objectives(card, 0, y, width, true) + 8;
        }
    }
}
