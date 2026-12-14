using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common;

internal sealed class StoryTextLayout(string narrativeColor)
{
    private const int DialogueSize = 17;
    private readonly record struct Run(Rect Bounds, GUIContent Content, GUIStyle Style);

    private readonly List<Run> runs = new();
    private static readonly Lazy<Font> DialogueFont = new(FindDialogueFont);
    internal static Font KaiTi => DialogueFont.Value;
    private string chapter;
    private float layoutWidth, layoutScale, height;

    private static Font FindDialogueFont()
    {
        var installed = new HashSet<string>(Font.GetOSInstalledFontNames(), StringComparer.OrdinalIgnoreCase);
        string[] faces = ["KaiTi", "楷体", "STKaiti", "华文楷体", "Kaiti SC", "Kaiti TC", "AR PL UKai CN"];
        foreach (string face in faces)
        {
            if (!installed.Contains(face)) continue;
            Font font = Font.CreateDynamicFontFromOSFont(face, DialogueSize);
            if (font != null && font.GameFontIndex != Text.CurFontStyle.font.GameFontIndex) return font;
        }
        return null;
    }

    public bool TryDraw(string text, Rect viewport, ref float y)
    {
        if (chapter != text || layoutWidth != viewport.width || layoutScale != Prefs.UIScale)
        {
            // <i> 标出需要楷体的片段。缺少楷体时由调用方保留游戏的斜体排版。
            runs.Clear();
            if (viewport.width > 0 && !text.NullOrEmpty() && text.Contains("<i>") && DialogueFont.Value != null)
                Layout(text, viewport.width);
            chapter = text;
            layoutWidth = viewport.width;
            layoutScale = Prefs.UIScale;
        }
        if (runs.Count == 0) return false;

        if (Event.current.type == EventType.Repaint)
        {
            foreach (Run run in runs)
            {
                Rect rect = run.Bounds;
                rect.x += viewport.x;
                rect.y += y;
                if (rect.yMax < viewport.yMin) continue;
                if (rect.yMin > viewport.yMax) break;
                GUI.Label(rect, run.Content, run.Style);
            }
        }
        y += height;
        return true;
    }

    private void Layout(string text, float width)
    {
        var body = new GUIStyle(Text.CurFontStyle)
        {
            wordWrap = false,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(),
            richText = true
        };
        var dialogue = new GUIStyle(body) { font = DialogueFont.Value, fontSize = DialogueSize };
        float lineHeight = Mathf.Ceil(Mathf.Max(body.lineHeight, dialogue.lineHeight)) + 2f;
        float x = 0, y = 0;
        GUIStyle style = body;
        string color = null;
        // 每行使用两种字体中较高的行距。断行后给每个片段单独闭合颜色标签。
        foreach (string part in Regex.Split(text, @"(</?i>|<color=#[0-9A-Fa-f]{6}>|</color>|\r?\n)"))
        {
            switch (part)
            {
                case "": continue;
                case "<i>": style = dialogue; continue;
                case "</i>": style = body; continue;
                case "</color>": color = null; continue;
                case "\n":
                case "\r\n":
                    x = 0;
                    y += lineHeight;
                    continue;
            }
            if (part.StartsWith("<color=", StringComparison.Ordinal))
            {
                color = part;
                continue;
            }

            string tint = color ?? (style == dialogue ? $"<color={narrativeColor}>" : null);
            for (int start = 0; start < part.Length;)
            {
                int end = FitLine(style, part, start, width - x);
                if (end == start && x == 0) end++;
                if (end > start)
                {
                    string slice = part[start..end];
                    var content = new GUIContent(tint == null ? slice : tint + slice + "</color>");
                    float advance = style.CalcSize(content).x;
                    runs.Add(new Run(new Rect(x, y, advance, lineHeight), content, style));
                    x += advance;
                    start = end;
                }
                if (start < part.Length)
                {
                    x = 0;
                    y += lineHeight;
                }
            }
        }
        height = y + lineHeight;
    }

    private static int FitLine(GUIStyle style, string text, int start, float available)
    {
        var content = new GUIContent(text[start..]);
        if (style.CalcSize(content).x <= available) return text.Length;

        int low = start, high = text.Length;
        while (high - low > 1)
        {
            int mid = (low + high) / 2;
            content.text = text[start..mid];
            if (style.CalcSize(content).x <= available) low = mid;
            else high = mid;
        }
        // 避免行尾只剩开引号，或把句末标点挤到下一行行首。
        while (low > start && ("“‘（【".Contains(text[low - 1]) || "，。！？、：；”’）】…".Contains(text[low])))
            low--;
        return low;
    }
}
