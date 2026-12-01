using System;
using System.Collections.Generic;
using System.Linq;
using MiliraXian.Characters.Common.PerkSystem;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common.UI;

internal readonly record struct PerkCanvasState(int Rank, bool Lit);

internal enum PerkPointer { Idle, Hover, Pressed }

internal static class PerkButtonInput
{
    private static Vector2? capturedCenter;

    internal static bool Button(Rect hit, bool interactive, out PerkPointer pointer)
    {
        pointer = PerkPointer.Idle;
        var e = Event.current;
        if (e.type == EventType.MouseDown || e.rawType is EventType.MouseUp or EventType.Ignore) capturedCenter = null;
        if (!interactive || !GUI.enabled) return false;
        bool hover = Mouse.IsOver(hit);
        bool down = hover && e.type == EventType.MouseDown && e.button == 0;
        bool clicked = Widgets.ButtonInvisible(hit);
        if (!hover) return false;
        if (down && e.type == EventType.Used) capturedCenter = GUIUtility.GUIToScreenPoint(hit.center);
        pointer = capturedCenter.HasValue && Input.GetMouseButton(0) && capturedCenter.Value == GUIUtility.GUIToScreenPoint(hit.center)
            ? PerkPointer.Pressed : PerkPointer.Hover;
        return clicked;
    }
}

/// <summary>The shared tree viewport owns navigation only. Purchases stay in the perk handler.</summary>
internal sealed class CharacterPerkCanvas<T>(IReadOnlyList<T> nodes, Func<T, Vector2> position,
    Func<T, PerkCanvasState> state, Func<T, string> tooltip, Action<Rect, T, bool, bool, PerkPointer> drawNode,
    Color ink, Color muted, Color rule, Color accent, bool horizontal = false, Color? focusColor = null) where T : CharacterPerkNodeDef
{
    private readonly Dictionary<T, Rect> hits = new();
    private readonly Dictionary<T, PerkCanvasState> nodeStates = new();
    private readonly Dictionary<string, TaggedString> captionsAtWidth = new();
    private float cachedCaptionWidth;
    private readonly List<Segment> segments = new();
    private enum EdgeLayer { Faded, Locked, Learned, Selected, Hover }
    private readonly record struct Segment(Vector2 Start, Vector2 End, EdgeLayer Layer);
    internal readonly HashSet<T> SelectedPath = new();
    private Vector2 pan, dragStart, panStart;
    private bool dragging;
    internal Vector2 Size { get; set; }
    internal float Zoom { get; private set; } = .5f;

    internal void Select(T selected)
    {
        SelectedPath.Clear();
        void Visit(T node)
        {
            if (node == null || !SelectedPath.Add(node) || node.prerequisites == null) return;
            foreach (var parent in node.prerequisites) Visit(parent.node as T);
        }
        Visit(selected);
    }
    internal void Fit(IEnumerable<T> shown)
    {
        var visible = shown.ToList();
        if (visible.Count == 0) return;
        Vector2 min = new(visible.Min(n => position(n).x), visible.Min(n => position(n).y));
        Vector2 max = new(visible.Max(n => position(n).x), visible.Max(n => position(n).y));
        Zoom = Mathf.Clamp(Mathf.Min((Size.x - 126) / Mathf.Max(230, max.x - min.x),
            (Size.y - 112) / Mathf.Max(200, max.y - min.y)), .18f, .84f);
        pan = Size * .5f - (min + max) * .5f * Zoom - new Vector2(0, 12);
    }
    internal void Focus(T node) { Zoom = .70f; pan = Size * .5f - position(node) * Zoom; }
    internal void ZoomAt(float factor, Vector2 point)
    {
        float previous = Zoom; Zoom = Mathf.Clamp(Zoom * factor, .18f, 1.5f);
        pan = point - (point - pan) * (Zoom / previous);
    }
    internal T Draw(T selected, Predicate<T> dim, out T devClicked, Predicate<T> shown = null)
    {
        devClicked = null;
        Rect viewport = new(0, 0, Size.x, Size.y);
        bool showDev = Prefs.DevMode;
        bool captions = Zoom >= .29f;
        bool ranks = captions && (!horizontal || Zoom >= .40f);
        // 双行分支的行距为 150，给名称、等级点和选中环留出底部空间。
        float diameter = horizontal
            ? Mathf.Clamp(Zoom * 150 - 33, 20, 62)
            : Mathf.Clamp(Zoom * 92, 26, 62);
        float labelWidth = Mathf.Min(116, Mathf.Max(70, Zoom * 220));
        if (horizontal) labelWidth = Mathf.Min(labelWidth, Zoom * 230 - 4);
        if (cachedCaptionWidth != labelWidth)
        {
            captionsAtWidth.Clear();
            cachedCaptionWidth = labelWidth;
        }
        hits.Clear();
        nodeStates.Clear();
        foreach (T node in nodes)
        {
            if (shown != null && !shown(node)) continue;
            Vector2 c = pan + position(node) * Zoom;
            float width = captions ? labelWidth : Mathf.Max(32, diameter);
            float footer = !captions ? 5 : horizontal ? (ranks && node.maxLevel > 1 ? 25 : 20) : 32;
            hits[node] = new Rect(c.x - width * .5f, c.y - diameter * .5f, width, diameter + footer);
            nodeStates[node] = state(node);
        }
        Event e = Event.current;
        T hovered = null;
        if (Mouse.IsOver(viewport))
            foreach (var (node, hit) in hits)
                if (hit.Contains(e.mousePosition) && !dim(node)) { hovered = node; break; }
        bool overDevButton = showDev && hits.Any(p => !p.Key.displayOnly && !dim(p.Key) && DevButton(p.Value).Contains(e.mousePosition));
        if (e.type == EventType.ScrollWheel && viewport.Contains(e.mousePosition))
        { ZoomAt(e.delta.y < 0 ? 1.12f : 1 / 1.12f, e.mousePosition); e.Use(); }
        if (e.type == EventType.MouseDown && viewport.Contains(e.mousePosition) && (e.button == 2 || e.button == 0 && hovered == null && !overDevButton))
        { dragging = true; dragStart = e.mousePosition; panStart = pan; GUI.FocusControl(null); e.Use(); }
        if (dragging && e.type == EventType.MouseDrag) { pan = panStart + e.mousePosition - dragStart; e.Use(); }
        if (dragging && e.rawType == EventType.MouseUp) { dragging = false; e.Use(); }
        if (e.type == EventType.Ignore) dragging = false;
        if (dragging || overDevButton) hovered = null;
        if (e.type == EventType.Repaint) DrawConnections(diameter, captions, dim, hovered);
        T clicked = null;
        foreach (T node in nodes)
        {
            if (!hits.TryGetValue(node, out Rect hit) || !hit.Overlaps(viewport)) continue;
            bool faded = dim(node);
            PerkCanvasState view = nodeStates[node];
            Rect icon = new(hit.center.x - diameter * .5f, hit.y, diameter, diameter);
            bool interactive = !dragging && !faded && (e.rawType != EventType.MouseDown || node == hovered);
            if (PerkButtonInput.Button(hit, interactive, out var pointer) && node == hovered) clicked = node;
            if (node != hovered) pointer = PerkPointer.Idle;
            drawNode(icon, node, node == selected, faded, pointer);
            if (captions)
            {
                Color old = GUI.color; GameFont font = Text.Font; TextAnchor anchor = Text.Anchor;
                GUI.color = faded ? rule : view.Lit || horizontal && (node == hovered || node == selected) ? ink : muted;
                Text.Font = GameFont.Tiny; Text.Anchor = TextAnchor.MiddleCenter;
                Rect caption = new(hit.x, icon.yMax + (horizontal ? 1 : 6), hit.width, horizontal ? 18 : 20);
                Widgets.Label(caption, horizontal ? node.LabelCap.Truncate(caption.width, captionsAtWidth) : node.LabelCap);
                Text.Anchor = anchor; Text.Font = font; GUI.color = old;
                if (ranks && node.maxLevel > 1)
                    for (int i = 0; i < node.maxLevel; i++)
                    {
                        Rect pip = new(hit.center.x - (node.maxLevel - 1) * 5 + i * 10 - 2, caption.yMax + (horizontal ? 1 : 3), 4, 4);
                        Widgets.DrawBoxSolid(pip, i < view.Rank && !faded ? accent : rule);
                    }
            }
            if (node == hovered) TooltipHandler.TipRegion(hit, tooltip(node));
        }

        if (showDev)
        {
            GameFont font = Text.Font;
            Text.Font = GameFont.Tiny;
            foreach (var (node, hit) in hits)
            {
                if (node.displayOnly || dim(node)) continue;
                Rect button = DevButton(hit);
                if (!button.Overlaps(viewport)) continue;
                bool canLearn = nodeStates[node].Rank < node.maxLevel;
                bool active = canLearn && !dragging;
                if (Widgets.ButtonText(button, "DEV", active: active) && active) devClicked = node;
                if (canLearn) TooltipHandler.TipRegion(button, "免费提升一级，并补齐必要前置。");
            }
            Text.Font = font;
        }
        return clicked;

        Rect DevButton(Rect hit) => new(hit.center.x + diameter * .5f - 17, hit.y - 10, 32, 18);
    }

    private void DrawConnections(float diameter, bool captions, Predicate<T> dim, T hovered)
    {
        segments.Clear();
        foreach (var (node, hit) in hits)
        {
            if (node.prerequisites == null) continue;
            foreach (var requirement in node.prerequisites)
            {
                if (requirement.node is not T parent || !hits.TryGetValue(parent, out var source)) continue;
                Vector2 a = new(source.center.x, source.y + diameter * .5f);
                Vector2 b = new(hit.center.x, hit.y + diameter * .5f);
                bool learned = nodeStates[node].Lit && nodeStates[parent].Lit;
                bool path = SelectedPath.Contains(node) && SelectedPath.Contains(parent);
                if (!horizontal)
                {
                    a.y += diameter * .5f + (captions ? 31 : 4);
                    b.y -= diameter * .5f + 5;
                    float mid = Mathf.Lerp(a.y, b.y, .45f);
                    Color color = path ? accent : learned ? Color.Lerp(rule, accent, .65f) : rule;
                    if (dim(node)) color.a = .18f;
                    Connection(a, new Vector2(a.x, mid), new Vector2(b.x, mid), b, color, path || learned);
                    continue;
                }

                var layer = dim(parent) || dim(node) ? EdgeLayer.Faded
                    : node == hovered || parent == hovered ? EdgeLayer.Hover
                    : path ? EdgeLayer.Selected : learned ? EdgeLayer.Learned : EdgeLayer.Locked;
                float radius = diameter * .5f;
                Vector2 from = position(parent), to = position(node);
                if (requirement.rowPassage is Vector2 passage)
                {
                    // 名称在圆环下、DEV 按钮在圆环上，横线取两排可用空隙的中点。
                    Vector2 joint = pan + passage * Zoom;
                    joint.y += ((captions ? 20f : 0f) - (Prefs.DevMode ? 10f : 0f)) * .5f;
                    float side = Mathf.Sign(passage.y - to.y);
                    Vector2 port = b + new Vector2(-.8f, side * .6f) * radius;
                    AddElbow(new Vector2(a.x + radius, a.y), joint, joint.x, layer);
                    AddElbow(joint, port, b.x - radius - Mathf.Max(6f, radius * .5f), layer);
                }
                else if (from.x == to.x)
                {
                    // 同列前置纵向相接，线段在节点名称处留白。
                    bool down = to.y > from.y;
                    float lowerEdge = captions ? source.yMax + 2 : a.y + radius;
                    float targetLowerEdge = captions ? hit.yMax + 2 : b.y + radius;
                    AddSegment(new Vector2(a.x, down ? lowerEdge : a.y - radius),
                        new Vector2(a.x, down ? b.y - radius : targetLowerEdge), layer);
                }
                else
                {
                    float direction = Mathf.Sign(to.x - from.x);
                    float rail = pan.x + (from.x + to.x) * .5f * Zoom;
                    AddElbow(new Vector2(a.x + direction * radius, a.y),
                        new Vector2(b.x - direction * radius, b.y), rail, layer);
                }
            }
        }
        if (!horizontal) return;
        // 先画所有底边，再让当前路径和鼠标指向的共用线段覆盖普通分支。
        foreach (var segment in segments)
            if (segment.Layer != EdgeLayer.Faded) Stroke(segment, new Color(.07f, .11f, .16f), 4.5f);
        for (EdgeLayer layer = EdgeLayer.Faded; layer <= EdgeLayer.Hover; layer++)
        {
            (Color color, float width) = layer switch
            {
                EdgeLayer.Faded => (new Color(rule.r, rule.g, rule.b, .55f), 1f),
                EdgeLayer.Locked => (Color.Lerp(rule, muted, .68f), 1.5f),
                EdgeLayer.Learned => (accent, 2f),
                EdgeLayer.Selected => (focusColor ?? ink, 2.7f),
                _ => (Color.white, 3f)
            };
            foreach (var segment in segments)
                if (segment.Layer == layer) Stroke(segment, color, width);
        }
    }

    private void AddElbow(Vector2 start, Vector2 end, float rail, EdgeLayer layer)
    {
        if (start.y == end.y) { AddSegment(start, end, layer); return; }
        Vector2 first = new(rail, start.y), second = new(rail, end.y);
        AddSegment(start, first, layer);
        AddSegment(first, second, layer);
        AddSegment(second, end, layer);
    }

    private void AddSegment(Vector2 start, Vector2 end, EdgeLayer layer)
    {
        if (start != end) segments.Add(new Segment(start, end, layer));
    }

    private static void Stroke(Segment segment, Color color, float width)
    {
        // 对齐物理像素，直角处共用端点。树的缩放只改变端点位置。
        float scale = Prefs.UIScale;
        float thickness = Mathf.Max(1, Mathf.Round(width * scale));
        float Snap(float value) => Mathf.Round(value * scale - thickness * .5f) / scale;
        float x1 = Snap(segment.Start.x), x2 = Snap(segment.End.x);
        float y1 = Snap(segment.Start.y), y2 = Snap(segment.End.y), w = thickness / scale;
        Widgets.DrawBoxSolid(new Rect(Mathf.Min(x1, x2), Mathf.Min(y1, y2),
            Mathf.Abs(x2 - x1) + w, Mathf.Abs(y2 - y1) + w), color);
    }

    private static void Connection(Vector2 a, Vector2 bendA, Vector2 bendB, Vector2 b, Color color, bool lit)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (lit)
        {
            Color glow = new(color.r, color.g, color.b, color.a * .12f);
            Widgets.DrawLine(a, bendA, glow, 3); Widgets.DrawLine(bendA, bendB, glow, 3); Widgets.DrawLine(bendB, b, glow, 3);
        }
        Widgets.DrawLine(a, bendA, color, lit ? 1.2f : .65f);
        Widgets.DrawLine(bendA, bendB, color, lit ? 1.2f : .65f);
        Widgets.DrawLine(bendB, b, color, lit ? 1.2f : .65f);
    }
}
