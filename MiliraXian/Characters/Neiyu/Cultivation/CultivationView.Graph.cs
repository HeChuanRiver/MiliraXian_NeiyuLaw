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
    private enum Mark { Done, Upgrade, Learn, Locked, Trial }
    private readonly Dictionary<Node, Vector2> points = new();
    private Mark Status(Node n)
    {
        if (NeiyuPowerBalance.PassivesDisabled) return Mark.Locked;
        int rank = model.Rank(n);
        if (rank >= model.Max(n)) return Mark.Done;
        var state = model.States[model.At(n, rank + 1)];
        if (state.CanLearn) return rank == 0 ? Mark.Learn : Mark.Upgrade;
        return state.HasTrialReason ? Mark.Trial : Mark.Locked;
    }

    private static Color Tint(Mark mark) => mark switch
    {
        Mark.Done => Gold, Mark.Upgrade or Mark.Learn => Accent, Mark.Trial => Pink, _ => Muted
    };
    private static void Symbol(Rect r, Mark mark, Color color)
    {
        if (mark is Mark.Upgrade or Mark.Trial)
            Theme.Texture(r, mark == Mark.Upgrade ? Up : Hourglass, color);
        else Theme.Symbol(r, mark switch
        {
            Mark.Done => PerkNodeVisual.Mastered,
            Mark.Learn => PerkNodeVisual.Available,
            _ => PerkNodeVisual.Locked
        }, color);
    }

    private void Graph(Rect stage)
    {
        float w = stage.width, h = stage.height;
        bool spells = Current == model.Root?.category;
        float diameter = Mathf.Min(80, Mathf.Min(w * (spells ? .112f : .093f), h * (spells ? .139f : .133f)));
        float portrait = Mathf.Min(156, Mathf.Min(h * .233f, w * .173f));
        Vector2 center = new(w * .5f, h * .44f);
        GUI.BeginGroup(stage);
        try
        {
            if (Repaint)
            {
                Theme.Texture(Square(center, w * 1.15f), Glow, new Color(.51f, .72f, 1, .126f));
                if (spells)
                    Theme.Texture(Square(center, Mathf.Min(w * .69f, h * .88f)), Dial, new Color(.8f, .91f, 1, .88f));
                for (int i = 0; i < 54; i++)
                {
                    Vector2 p = new(w * (.03f + i * .3718f % .94f), h * (.04f + i * i * .13157f % .89f));
                    Theme.Texture(Square(p, i % 9 == 0 ? 12 : i % 3 == 0 ? 7 : 4), Star, Alpha(Ink, .21f + i % 6 * .08f));
                }
            }

            points.Clear();
            if (spells)
            {
                points[model.Root] = center;
                int rows = (model.Spokes.Length + 1) / 2;
                for (int i = 0; i < model.Spokes.Length; i++)
                {
                    int side = i % 2 == 0 ? -1 : 1;
                    float row = rows == 1 ? 0 : (i / 2) * 2f / (rows - 1) - 1;
                    points[model.Spokes[i]] = center + new Vector2(side * (.36f - .08f * Mathf.Abs(row)) * w, h * row * .29f);
                }
            }
            else if (Foundation)
            {
                float row = h / model.Foundations.Count;
                diameter = Mathf.Min(diameter, row * .38f);
                for (int j = 0; j < model.Foundations.Count; j++)
                {
                    Branch category = model.Foundations[j];
                    var nodes = model.Branches[category];
                    float top = j * row;
                    Theme.Label(new Rect(9, top + 3, 140, 24), category.LabelCap, Muted, GameFont.Tiny, TextAnchor.MiddleLeft);
                    RuleAt(70, top + 16, w - 80, Alpha(Rule, .43f));
                    for (int i = 0; i < nodes.Length; i++)
                        points[nodes[i]] = new Vector2(w * (i + .5f) / nodes.Length, top + row * .47f);
                }
            }
            else
            {
                var nodes = model.Branches[Current];
                float first = nodes[0].position.x, last = nodes[^1].position.x;
                float mid = nodes[0].position.y;
                foreach (var node in nodes)
                {
                    float x = Mathf.InverseLerp(first, last, node.position.x);
                    float y = Math.Sign(node.position.y - mid);
                    points[node] = new Vector2(w * (.09f + .82f * x), h * (.44f + .25f * y));
                }
            }

            Node hover = null;
            float spacing = spells ? .25f : Foundation ? .19f : .159f;
            float labelWidth = Mathf.Min(w * spacing, 146);
            Rect Hit(Node node, Vector2 p)
            {
                float d = node == model.Root ? portrait : diameter;
                float width = Mathf.Max(d + 6, Mathf.Min(labelWidth, 110));
                return new Rect(p.x - width / 2, p.y - d / 2 - 4, width, d + 34);
            }
            foreach (var (node, p) in points)
                if (Mouse.IsOver(Hit(node, p))) { hover = node; break; }

            if (Repaint)
            {
                foreach (var (n, p) in points)
                {
                    if (spells)
                    {
                        if (n == model.Root) continue;
                        int sign = Math.Sign(p.x - center.x), row = Math.Sign(p.y - center.y);
                        var a = center + new Vector2(w * .15f * sign, h * .06f * row);
                        var b = p - new Vector2(w * .12f * sign, h * .02f * row);
                        Wire(model.Root, n, center, a, b, p, hover, Selected == model.Finale || Same(n, Selected));
                    }
                    else if (n.prerequisites != null)
                    {
                        foreach (var req in n.prerequisites)
                        {
                            if (req.node is not Node parent || !points.TryGetValue(parent, out Vector2 start)) continue;
                            float bend = (start.x + p.x) * .5f;
                            Wire(parent, n, start, new(bend, start.y), new(bend, p.y), p, hover,
                                canvas.SelectedPath.Contains(parent) && canvas.SelectedPath.Contains(n));
                        }
                    }
                }
            }
            foreach (var (node, p) in points)
            {
                Rect hit = Hit(node, p);
                bool clicked = PerkButtonInput.Button(hit, true, out var pointer);
                if (Repaint) Medal(node, p, node == model.Root ? portrait : diameter, labelWidth, pointer);
                if (hover == node)
                {
                    int lv = Same(Selected, node) ? model.Preview : model.Next(node);
                    TooltipHandler.TipRegion(hit, Name(node) + "  " + model.Rank(node) + " / " + model.Max(node)
                        + "  ·  " + StatusText(node, lv) + "\n" + model.At(node, lv).EffectText(lv));
                }
                if (clicked) { Pick(node); return; }
            }
            if (spells && model.Finale != null)
            {
                Node n = model.Finale;
                Rect r = new(w / 2 - 104, h * .919f - 19, 208, 38);
                string count = n.prerequisites.Count(model.Met) + " / " + n.prerequisites.Count;
                if (Button(r, Name(n) + "    " + count, Selected == n)) Pick(n);
                Symbol(new Rect(r.x + 12, r.y + 9, 20, 20), Status(n), Tint(Status(n)));
            }
        }
        finally { GUI.EndGroup(); }
    }

    private void Wire(Node from, Node to, Vector2 p, Vector2 a, Vector2 b, Vector2 q, Node hover, bool focused)
    {
        bool live = model.Rank(from) > 0 && model.Rank(to) > 0 && !NeiyuPowerBalance.PassivesDisabled;
        bool dashed = focused ? model.Rank(from) == 0 : !live;
        Color color = hover == to ? Ink : focused ? Pink : live ? Alpha(Accent, .84f) : Alpha(Muted, .49f);
        float width = focused || hover == to ? 2.2f : live ? 1.6f : 1.25f;
        float distance = (q - p).magnitude;
        int steps = dashed ? Mathf.Max(6, Mathf.RoundToInt(distance / 9)) : p.y == q.y ? 1 : 22;
        Vector2 Point(float t)
        {
            float u = 1 - t;
            return p * (u*u*u) + a * (3*u*u*t) + b * (3*u*t*t) + q * (t*t*t);
        }
        Vector2 start = p;
        for (int i = 1; i <= steps; i++)
        {
            Vector2 end = Point((float)i / steps);
            Vector2 tip = dashed ? Vector2.Lerp(start, end, .47f) : end;
            if (focused) Widgets.DrawLine(start, tip, Alpha(Pink, .14f), 6);
            Widgets.DrawLine(start, tip, color, width);
            start = end;
        }
        float sweep = (Time.realtimeSinceStartup - selectedAt) / .52f;
        if (focused && sweep < 1 && (Same(to, Selected) || Selected == model.Finale))
        {
            Vector2 glint = Point(sweep);
            Theme.Texture(Square(glint, 26), Glow, Pink);
            Theme.Texture(Square(glint, 15), Star, Color.white);
        }
    }

    private static void Stamp(Node node, Rect rect, Color edge, float opacity = 1f)
    {
        if (!Repaint) return;
        Theme.Texture(rect, Face, Navy);
        Theme.Texture(rect, Glow, Alpha(edge, .26f));
        Theme.Texture(rect.ContractedBy(rect.width * (HasGlyph(node) ? .213f : .066f)), Icon(node),
            Alpha(HasGlyph(node) ? edge : Color.white, opacity));
        Theme.Texture(rect, Ring, edge);
    }

    private void Medal(Node node, Vector2 p, float d, float labelWidth, PerkPointer pointer)
    {
        bool chosen = Same(Selected, node), central = node == model.Root;
        bool hover = pointer != PerkPointer.Idle;
        var mark = Status(node);
        int rank = model.Rank(node), max = model.Max(node);
        bool dim = rank == 0 && mark is Mark.Locked or Mark.Trial;
        Color edge = chosen ? Pink : hover ? Ink : central ? Gold : dim ? Muted : mark == Mark.Done ? Gold : Accent;
        if (pointer == PerkPointer.Pressed) d *= .96f;
        else if (hover) { d *= 1.04f; p.y -= 1; }
        Rect r = Square(p, d);
        Theme.Texture(Square(p, d * 1.95f), Glow, Alpha(edge, chosen ? .58f : hover || central ? .39f : dim ? .08f : .27f));
        Theme.Texture(r.ExpandedBy(5), Face, chosen ? new Color(.24f,.12f,.23f) : Navy);
        Theme.Texture(r.ExpandedBy(central ? 6 : 4), Ring, Alpha(edge, chosen ? 1 : dim ? .32f : .73f));
        if (central)
        {
            Theme.Texture(r.ExpandedBy(12), Ring, Alpha(Accent, .39f));
            Theme.Texture(r.ContractedBy(d * .04f), Portrait, Color.white);
            Theme.Texture(r, Ring, Ink);
        }
        else
        {
            Stamp(node, r, chosen ? Ink : edge, dim && !hover ? .62f : 1);
            float badge = Mathf.Clamp(d * .34f, 16, 24);
            Rect tag = Square(p + new Vector2(.37f, .37f) * d, badge);
            Theme.Texture(tag.ExpandedBy(1.5f), Face, Navy);
            Theme.Texture(tag, Face, Tint(mark));
            Symbol(tag.ContractedBy(1), mark, Navy);
        }
        if (chosen)
        {
            Theme.Texture(r.ExpandedBy(9), Crown, Pink);
            var jewel = new Vector2(p.x, r.y - 9);
            Theme.Texture(Square(jewel, 22), Glow, Alpha(Pink, .7f));
            Theme.Symbol(Square(jewel, 20), PerkNodeVisual.Learned, Pink);
            Theme.Symbol(Square(jewel, 12), PerkNodeVisual.Learned, Color.white);
            float age = (Time.realtimeSinceStartup - learnedAt) / .85f;
            if (age < 1)
            {
                Theme.Texture(r.ExpandedBy(age * 26), Ring, Alpha(Gold, 1 - age));
                for (int i = 0; i < 9; i++)
                {
                    float angle = i * 2.4f;
                    Vector2 spark = p + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (d * .48f + age * 32);
                    spark.y -= 14 * age;
                    Theme.Texture(Square(spark, 12 - age * 6), Star, Alpha(i % 2 == 0 ? Pink : Gold, 1 - age));
                }
            }
        }
        Rect label = new(p.x - labelWidth / 2, r.yMax + (central ? 12 : 5), labelWidth, 24);
        GameFont font = central && labelWidth >= 102 ? GameFont.Medium : labelWidth < 82 ? GameFont.Tiny : GameFont.Small;
        string name = Name(node);
        if (font == GameFont.Small && Text.CalcSize(name).x > labelWidth) font = GameFont.Tiny;
        Center(new Rect(label.x, label.y + 1, label.width, label.height), name, Navy, font);
        Center(label, name, chosen ? Pink : central ? Gold : dim ? Muted : Ink, font);
        if (max <= 1) return;
        for (int i = 0; i < max; i++)
        {
            Vector2 dot = new(p.x + (i - (max - 1) / 2f) * 12, label.yMax + 6);
            Theme.Symbol(Square(dot, 14), PerkNodeVisual.Learned, i < rank ? edge : Muted);
            if (i >= rank) Theme.Symbol(Square(dot, 9), PerkNodeVisual.Learned, Navy);
        }
    }

    private void Index(Rect stage)
    {
        float h = stage.height / (model.Categories.Count + .82f);
        Rect root = new(stage.center.x - 94, stage.y + h * .41f - 29, 188, 58);
        if (Button(root, Name(model.Origin), icon: Emblem, active: true, tint: Gold)) Pick(model.Origin);
        for (int i = 0; i < model.Categories.Count; i++)
        {
            Branch branch = model.Categories[i];
            Rect row = new(stage.x + 4, stage.y + h * (i + .82f), stage.width - 8, h);
            RuleAt(row.x, row.y, row.width);
            float indent = Mathf.Clamp(stage.width * .21f, 100, 173);
            Rect title = new(row.x, row.y + 4, indent - 6, h - 8);
            if (PerkButtonInput.Button(title, true, out var pointer)) { Choose(branch); return; }
            Center(new Rect(title.x, row.center.y - 28, title.width, 26), branch.LabelCap, pointer == PerkPointer.Idle ? Ink : Pink);
            Center(new Rect(title.x, row.center.y + 1, title.width, 24), model.Investment(branch), Accent, GameFont.Tiny);
            var nodes = model.Branches[branch];
            float step = (row.width - indent) / nodes.Length;
            for (int j = 0; j < nodes.Length; j++)
            {
                var n = nodes[j];
                var pos = new Vector2(row.x + indent + (j + .5f) * step, row.center.y);
                Rect rect = Square(pos, Mathf.Min(60, Mathf.Min(h * .54f, step * .87f)));
                if (PerkButtonInput.Button(rect, true, out var over)) { Pick(n); return; }
                Mark mark = Status(n);
                Stamp(n, rect, over == PerkPointer.Idle ? Tint(mark) : Pink, mark == Mark.Locked ? .53f : 1);
                if (over != PerkPointer.Idle)
                    TooltipHandler.TipRegion(rect, Name(n) + " · " + StatusText(n, model.Next(n)));
            }
        }
    }
}
