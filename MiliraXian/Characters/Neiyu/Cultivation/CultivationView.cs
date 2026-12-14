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
    private readonly CultivationViewModel model;
    private readonly CharacterPerkCanvas<Node> canvas;
    private readonly Dictionary<Node, string> searchText;
    private readonly ThingDef[] stock;
    private Vector2 detailsScroll, listScroll, windowScroll;
    private bool narrow, detailOnly, trials, expanded;
    private string search = "";
    private Vector2 lastSize;
    private Node confirmation;
    private int confirmLevel;
    private float selectedAt = -10, learnedAt = -10;
    private float contentHeight;
    private Node Selected => model.Selected;
    private Branch Current => Selected.category;
    private bool Overview => Selected == model.Origin;
    private bool Foundation => !Selected.OnMainTree;
    private static bool Repaint => Event.current.type == EventType.Repaint;

    internal CultivationView(CultivationViewModel model)
    {
        this.model = model;
        searchText = model.Nodes.ToDictionary(n => n,
            n => (n.label + " " + n.description + " " + n.category.label).StripTags());
        stock = new[] { "Milira_Feather", "Jade", "ComponentSpacer" }.Select(s => DefDatabase<ThingDef>.GetNamed(s)).ToArray();
        canvas = new(model.Nodes, n => model.Positions[n],
            n => new PerkCanvasState(model.States[n].Rank, model.State.Tree.EffectiveNodeLevel(n) > 0),
            n => n.LabelCap + "  " + model.States[n].Rank + "/" + n.maxLevel + " · " + model.States[n].Status
                + "\n" + n.EffectText(Math.Max(1, model.States[n].Rank)),
            (r, n, chosen, dim, pointer) => Theme.Node(r, Icon(n), model.States[n].Visual, chosen, dim, pointer),
            Ink, Muted, Rule, Accent, horizontal: true, focusColor: Pink);
        canvas.Select(Selected);
    }

    internal bool Draw(Rect rect)
    {
        Color color = GUI.color;
        GameFont font = Text.Font;
        TextAnchor anchor = Text.Anchor;
        bool wrap = Text.WordWrap;
        bool scroll = rect.width < 480 || rect.height < 560;
        try
        {
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = true;
            if (scroll)
            {
                Rect area = new(0, 0, Mathf.Max(480, rect.width - 20), Mathf.Max(560, rect.height - 20));
                Widgets.BeginScrollView(rect, ref windowScroll, area);
                rect = area;
            }
            return Book(rect);
        }
        finally
        {
            if (scroll) Widgets.EndScrollView();
            GUI.color = color;
            Text.Font = font;
            Text.Anchor = anchor;
            Text.WordWrap = wrap;
        }
    }

    private bool Book(Rect rect)
    {
        if (Repaint)
        {
            GUI.DrawTexture(rect, TreeBackdrop, ScaleMode.StretchToFill);
            Widgets.DrawBoxSolid(rect.ContractedBy(5), new Color(.027f, .066f, .13f, .47f));
        }
        if (model.State == null || Selected == null)
        {
            Center(rect, "MX_Cultivation_NotReady".Translate(), Ink);
            return Button(new Rect(rect.xMax - 60, 20, 36, 32), "×");
        }
        float pad = rect.width < 950 ? 14 : 22;
        float header = Mathf.Clamp(rect.height * .103f, 69, 90);
        Rect body = new(rect.x + pad, rect.y + header + 9, rect.width - 2 * pad, rect.height - header - 9 - pad);
        narrow = body.width < 765;
        if (Header(new Rect(body.x, rect.y, body.width, header))) return true;
        if (narrow && detailOnly)
        {
            if (Button(new Rect(body.x, body.y, 120, 31), "MX_Cultivation_BackToTree".Translate()))
            {
                detailOnly = false;
                confirmation = null;
            }
            Details(new Rect(body.x, body.y + 38, body.width, body.height - 38));
            return false;
        }
        float side = Mathf.Clamp(body.width * .317f, 286, 450);
        Rect chart = new(body.x, body.y, narrow ? body.width : body.width - side - 14, body.height);
        if (expanded) FullTree(chart);
        else
        {
            float tabHeight = Mathf.Clamp(chart.height * .08f, 38, 52);
            Tabs(new Rect(chart.x, chart.y, chart.width, tabHeight));
            Rect stage = new(chart.x, chart.y + tabHeight, chart.width, chart.height - tabHeight - 40);
            if (trials) TrialList(stage.ContractedBy(7));
            else if (Overview) Index(stage);
            else Graph(stage);
            Footer(new Rect(chart.x, chart.yMax - 38, chart.width, 38));
        }
        if (!narrow) Details(new Rect(body.xMax - side, body.y, side, body.height));
        return false;
    }

    private bool Header(Rect r)
    {
        float d = Mathf.Min(56, r.height * .65f);
        Theme.Texture(new Rect(r.x + 3, r.center.y - d * .5f, d, d), Emblem, Color.white);
        float x = r.x + d + 14;
        Theme.Label(new Rect(x, r.center.y - 29, 200, 35), "MX_Cultivation_BookTitle".Translate(), Ink,
            GameFont.Medium, TextAnchor.MiddleLeft);
        Theme.Label(new Rect(x, r.center.y + 5, 203, 24), model.Pawn.LabelShortCap + "  ·  " + "MX_Cultivation_Path".Translate(), Muted, GameFont.Tiny);
        Rect close = new(r.xMax - 38, r.center.y - 18, 36, 36);
        Rect trial = new(close.x - 137, close.y, 125, 36);
        Rect lookup = new(trial.x - 46, close.y, 36, 36);
        if (Button(lookup, "", expanded, icon: Search))
        {
            expanded = !expanded;
            trials = detailOnly = false;
            lastSize = Vector2.zero;
            search = "";
            confirmation = null;
        }
        TooltipHandler.TipRegion(lookup, expanded ? "MX_Cultivation_BackToTree".Translate().ToString()
            : Caption("SearchTree", "查找节点 · 完整图谱"));
        if (Button(trial, trials ? "MX_Cultivation_BackToTree".Translate() : "MX_Cultivation_TrialLog".Translate(), trials, icon: Scroll))
        {
            expanded = detailOnly = false;
            trials = !trials;
            listScroll = Vector2.zero;
            confirmation = null;
            if (trials && (Overview || Foundation || Selected.trial == CultivationTrial.None))
                Choose(Overview || Foundation ? model.Categories[0] : Current);
        }
        float slot = Mathf.Min(158, (lookup.x - x - 188) / stock.Length);
        if (slot > 66)
        {
            for (int i = 0; i < stock.Length; i++)
            {
                ThingDef def = stock[i];
                Rect cell = new(lookup.x - slot * (stock.Length - i) - 6, close.y, slot - 5, 36);
                Theme.Texture(new Rect(cell.x, cell.y + 8, 20, 20), MaterialIcon(def), i == 0 ? Pink : Accent);
                string count = model.InventoryText(model.Available(def));
                string name = def.LabelCap;
                LineText(new Rect(cell.x + 24, cell.y, cell.width - 24, 36), slot > 129 ? name + "  " + count : count, Ink);
                TooltipHandler.TipRegion(cell, name + "  " + count);
            }
        }
        RuleAt(r.x, r.yMax, r.width);
        return Button(close, "×");
    }

    private void Tabs(Rect r)
    {
        RuleAt(r.x, r.yMax - 1, r.width);
        int count = model.Categories.Count + (trials ? 0 : 2);
        float w = r.width / count;
        for (int i = 0; i < count; i++)
        {
            int index = trials ? i : i - 1;
            bool all = index < 0, basePage = index == model.Categories.Count;
            Branch branch = all || basePage ? null : model.Categories[index];
            bool active = all ? Overview : basePage ? Foundation : !Overview && Current == branch;
            Rect hit = new(r.x + w * i, r.y, w, r.height);
            string label = all ? Caption("Overview", "总览") : basePage ? "MX_Cultivation_Foundation".Translate() : branch.LabelCap;
            bool clicked = PerkButtonInput.Button(hit, true, out var pointer);
            if (Repaint && (active || pointer != PerkPointer.Idle))
            {
                GUI.color = Alpha(Accent, active ? .18f : .08f);
                GUI.DrawTexture(hit, Wash, ScaleMode.StretchToFill);
                GUI.color = Color.white;
                if (active)
                {
                    RuleAt(hit.x + 6, hit.yMax - 2, w - 12, Accent, 2);
                    Vector2 p = new(hit.center.x, hit.yMax - 1);
                    Theme.Texture(Square(p, 36), Glow, Alpha(Accent, .42f));
                    Theme.Symbol(Square(p, 16), PerkNodeVisual.Learned, Ink);
                }
            }
            LineText(hit.ContractedBy(3), label, active ? Ink : Muted, TextAnchor.MiddleCenter);
            if (!clicked || active) continue;
            if (all) Pick(model.Origin, inspect: false);
            else Choose(branch);
            return;
        }
    }

    private void Choose(Branch branch)
    {
        listScroll = Vector2.zero;
        var nodes = model.Branches[branch ?? model.Foundations[0]];
        Node n = trials ? TrialNodes(branch).FirstOrDefault() :
            branch == model.Root?.category ? model.DefaultSpell
            : nodes.FirstOrDefault(t => model.States[model.At(t, model.Next(t))].CanLearn)
                ?? nodes.FirstOrDefault(t => model.Rank(t) < model.Max(t));
        Pick(n ?? nodes.FirstOrDefault(), inspect: false);
    }

    private void Pick(Node node, int level = 0, bool inspect = true)
    {
        if (node == null) return;
        model.Select(node, level);
        ResetSelection();
        detailOnly = narrow && inspect;
    }

    private void ResetSelection()
    {
        canvas.Select(Selected);
        detailsScroll = Vector2.zero;
        contentHeight = 0;
        confirmation = null;
        selectedAt = Time.realtimeSinceStartup;
        learnedAt = -10;
    }

    private void Footer(Rect r)
    {
        RuleAt(r.x, r.y, r.width);
        if (trials)
        {
            if (Button(new Rect(r.x + 3, r.y + 5, 154, 30), Caption("Locate", "在图谱中查看"))) trials = false;
        }
        else
        {
            int marks = r.width >= 535 && !Foundation ? 5 : 4;
            float step = Mathf.Min(102, (r.width - 127) / marks);
            for (int i = 0; i < marks; i++)
            {
                float x = r.x + step * i + 3;
                var mark = (Mark)i;
                Symbol(Square(new Vector2(x + 8, r.center.y), 17), mark, Tint(mark));
                string text = mark switch
                {
                    Mark.Done => "MX_Cultivation_Mastered".Translate(),
                    Mark.Upgrade => "MX_Cultivation_UpgradeAvailable".Translate(),
                    Mark.Learn => Caption("Ready", "可领悟"),
                    Mark.Trial => "MX_Cultivation_TrialRequired".Translate(),
                    _ => "MX_Cultivation_Locked".Translate()
                };
                Theme.Label(new Rect(x + 19, r.y, step - 19, r.height), text, Muted, GameFont.Tiny, TextAnchor.MiddleLeft);
            }
        }
        if (!Overview)
            Theme.Label(new Rect(r.xMax - 130, r.y, 126, r.height), "MX_Cultivation_Invested".Translate()
                + "  " + model.Investment(Foundation ? null : Current), Accent, GameFont.Tiny, TextAnchor.MiddleRight);
    }

    private bool Matches(Node node) => string.IsNullOrWhiteSpace(search)
        || searchText[node].Contains(search.Trim(), StringComparison.OrdinalIgnoreCase);

    private void FullTree(Rect r)
    {
        GUI.BeginGroup(r);
        try
        {
            Rect viewport = new(0, 43, r.width, r.height - 84);
            canvas.Size = viewport.size;
            if (lastSize != viewport.size)
            {
                lastSize = viewport.size;
                canvas.Fit(model.Nodes);
            }
            LineText(new Rect(3, 0, 49, 32), "MX_Cultivation_Search".Translate(), Muted);
            string entered = Widgets.TextField(new Rect(54, 2, r.width - 178, 30), search);
            if (entered != search)
            {
                search = entered;
                var match = model.Nodes.FirstOrDefault(Matches);
                if (string.IsNullOrWhiteSpace(search)) canvas.Fit(model.Nodes);
                else if (match != null)
                {
                    Pick(match, match.ability == null ? 0 : match.rank, inspect: false);
                    canvas.Focus(match);
                }
            }
            if (Button(new Rect(r.width - 114, 2, 112, 30), "MX_Cultivation_BackToTree".Translate())) expanded = false;
            GUI.BeginGroup(viewport);
            try
            {
                var clicked = canvas.Draw(Selected, n => !Matches(n) && !canvas.SelectedPath.Contains(n), out var devClicked, _ => true);
                if (devClicked != null) DevLearn(devClicked);
                else if (clicked != null) Pick(clicked, clicked.ability == null ? 0 : clicked.rank);
            }
            finally { GUI.EndGroup(); }
            Theme.Label(new Rect(4, r.height - 30, r.width - 154, 28), "MX_Cultivation_PanZoomHint".Translate(), Muted, GameFont.Tiny);
            if (Button(new Rect(r.width - 141, r.height - 34, 32, 30), "−")) canvas.ZoomAt(.83f, canvas.Size * .5f);
            if (Button(new Rect(r.width - 104, r.height - 34, 66, 30), "MX_Cultivation_Fit".Translate())) canvas.Fit(model.Nodes);
            if (Button(new Rect(r.width - 33, r.height - 34, 32, 30), "+")) canvas.ZoomAt(1.2f, canvas.Size * .5f);
        }
        finally { GUI.EndGroup(); }
    }

    private static void RuleAt(float x, float y, float width, Color? color = null, float height = 1)
    {
        if (Repaint) Widgets.DrawBoxSolid(new Rect(x, y, width, height), color ?? Rule);
    }
    private static void Border(Rect rect, Color color, int thickness = 1)
    {
        if (!Repaint) return;
        Color old = GUI.color;
        GUI.color = color;
        Widgets.DrawBox(rect, thickness);
        GUI.color = old;
    }
    private static void Center(Rect r, string label, Color color, GameFont font = GameFont.Small) =>
        Theme.Label(r, label, color, font, TextAnchor.MiddleCenter);

    private static void LineText(Rect r, string label, Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
    {
        bool small = Text.CalcSize(label).x > r.width - 1;
        if (small) TooltipHandler.TipRegion(r, label);
        Theme.Label(r, label, color, small ? GameFont.Tiny : GameFont.Small, anchor);
    }

    private static bool Button(Rect r, string label, bool active = false, bool enabled = true,
        Texture2D icon = null, bool filled = false, Color? tint = null)
    {
        bool click = PerkButtonInput.Button(r, enabled, out var pointer);
        bool hover = pointer != PerkPointer.Idle;
        Color edge = tint ?? (active ? Pink : Accent);
        if (pointer == PerkPointer.Pressed) r = r.ContractedBy(1);
        if (Repaint)
        {
            Color fill = filled && enabled ? Color.Lerp(edge, Ink, hover ? .58f : .16f)
                : Color.Lerp(Navy, edge, hover ? .24f : active ? .16f : .044f);
            Widgets.DrawBoxSolid(r, fill);
            if (filled && enabled)
            {
                GUI.color = Alpha(Color.white, .38f);
                GUI.DrawTexture(r.ContractedBy(1), Wash, ScaleMode.StretchToFill);
                GUI.color = Color.white;
                Border(r.ContractedBy(3), Alpha(Navy, .2f));
            }
            Border(r, hover ? Ink : active || filled && enabled ? edge : Rule);
        }
        Color text = !enabled ? Muted : filled ? Navy : active ? edge : hover ? Ink : Accent;
        if (icon != null)
        {
            if (label.NullOrEmpty()) Theme.Texture(Square(r.center, 20), icon, text);
            else
            {
                Theme.Texture(new Rect(r.x + 10, r.center.y - 10, 20, 20), icon, text);
                r.xMin += 24;
            }
        }
        if (!label.NullOrEmpty()) LineText(r.ContractedBy(2), label, text, TextAnchor.MiddleCenter);
        return click;
    }
}
