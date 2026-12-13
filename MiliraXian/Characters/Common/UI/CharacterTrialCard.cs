using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common.UI;

internal readonly record struct CharacterTrialObjective(string Label, float Current, float Target, string Value)
{
    internal bool Complete => Current >= Target;
    internal float Fraction => Complete ? 1f : Mathf.Clamp01(Current / Target);
}

internal readonly record struct CharacterTrialCard(string Title, string Status, PerkNodeVisual Visual,
    CharacterTrialObjective Primary, CharacterTrialObjective? Secondary = null, Texture2D Icon = null, string Note = null)
{
    internal static string CompleteLabel => Caption("Complete", "已完成");
    internal static string ActiveLabel => Caption("InProgress", "进行中");

    internal static string Caption(string id, string source)
    {
        string key = "MX_Trial_" + id;
        return key.CanTranslate() ? key.Translate().ToString() : source;
    }

    internal float Draw(CharacterPerkArt theme, Rect rect, Color completeColor, bool draw = true)
    {
        const float pad = 12, iconSize = 30;
        float width = rect.width - pad * 2;
        float x = rect.x + pad, y = rect.y + pad;
        float indent = Icon == null ? 0 : iconSize + 9;
        float titleHeight = theme.Height(Title, width - indent);
        float statusHeight = theme.Height(Status, width - indent - 19, GameFont.Tiny);
        float statusY = y + titleHeight + 1;
        float bodyY = statusY + statusHeight + 9;
        Color statusColor = Visual == PerkNodeVisual.Mastered ? completeColor
            : Visual == PerkNodeVisual.Locked ? theme.Muted : theme.Gold;
        float end = Objective(theme, x, bodyY, width, Primary, completeColor, draw: false);
        if (Secondary is { } second) end = Objective(theme, x, end + 8, width, second, completeColor, draw: false);
        float noteHeight = Note.NullOrEmpty() ? 0 : theme.Height(Note, width, GameFont.Tiny) + 7;
        float height = end + noteHeight + pad - rect.y;
        if (!draw) return height;

        rect.height = Mathf.Max(rect.height, height);
        Color surface = Color.Lerp(theme.Dark, statusColor, .075f);
        Widgets.DrawBoxSolid(rect, surface);
        Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 1), theme.Rule);
        Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 1, rect.width, 1), theme.Rule);
        Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, 2, rect.height), statusColor);
        if (Icon != null)
        {
            Rect portrait = new(x, y + 4, iconSize, iconSize);
            theme.Ring(portrait, theme.Rule);
            theme.Texture(portrait.ContractedBy(3), Icon, Color.white);
        }
        theme.Label(new Rect(x + indent, y, width - indent, titleHeight), Title, theme.Ink);
        theme.Symbol(new Rect(x + indent, statusY + 4, 14, 14), Visual, statusColor);
        theme.Label(new Rect(x + indent + 19, statusY, width - indent - 19, statusHeight), Status,
            statusColor, GameFont.Tiny, TextAnchor.MiddleLeft);
        end = Objective(theme, x, bodyY, width, Primary, completeColor, draw: true);
        if (Secondary is { } extra) end = Objective(theme, x, end + 8, width, extra, completeColor, draw: true);
        if (noteHeight > 0)
            theme.Label(new Rect(x, end + 7, width, noteHeight - 7), Note, theme.Muted, GameFont.Tiny);
        return height;
    }

    internal static float Objective(CharacterPerkArt theme, float x, float y, float width,
        CharacterTrialObjective objective, Color completeColor, bool draw)
    {
        bool hasLabel = !objective.Label.NullOrEmpty();
        float valueWidth = Mathf.Clamp(width * .42f, 80, 120);
        bool columns = hasLabel && width >= 172 && theme.Height(objective.Value, valueWidth, GameFont.Tiny) <= 22;
        float labelWidth = columns ? width - valueWidth - 8 : width;
        float labelHeight = hasLabel ? theme.Height(objective.Label, labelWidth, GameFont.Tiny) : 0;
        float valueHeight = columns ? labelHeight : theme.Height(objective.Value, width, GameFont.Tiny);
        float valueY = columns ? y : y + labelHeight;
        float trackY = valueY + valueHeight + 3;
        if (draw)
        {
            Color color = objective.Complete ? completeColor : theme.Gold;
            if (hasLabel)
                theme.Label(new Rect(x, y, labelWidth, labelHeight), objective.Label, theme.Ink,
                    GameFont.Tiny, TextAnchor.MiddleLeft);
            theme.Label(new Rect(columns ? x + width - valueWidth : x, valueY, columns ? valueWidth : width, valueHeight),
                objective.Value, color, GameFont.Tiny, TextAnchor.MiddleRight);
            ProgressBar(theme, new Rect(x, trackY, width, 4), objective.Fraction, color);
        }
        return trackY + 4;
    }

    internal static void ProgressBar(CharacterPerkArt theme, Rect rect, float fraction, Color color)
    {
        Widgets.DrawBoxSolid(rect, theme.Rule);
        if (fraction > 0)
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width * fraction, rect.height), color);
    }

    internal static float DrawGrid(CharacterPerkArt theme, IReadOnlyList<CharacterTrialCard> cards,
        float width, Color completeColor, bool draw)
    {
        const float gap = 10, minCardWidth = 246;
        int columns = Mathf.Clamp(Mathf.FloorToInt((width + gap) / (minCardWidth + gap)), 1, 3);
        float cardWidth = (width - gap * (columns - 1)) / columns;
        int complete = 0;
        foreach (var card in cards)
            if (card.Visual == PerkNodeVisual.Mastered) complete++;
        string summary = $"{CompleteLabel}  {complete} / {cards.Count}";
        float summaryHeight = theme.Height(summary, width, GameFont.Tiny);
        if (draw)
        {
            theme.Label(new Rect(0, 0, width, summaryHeight), summary, theme.Ink, GameFont.Tiny);
            ProgressBar(theme, new Rect(0, summaryHeight + 2, width, 3), (float)complete / Mathf.Max(1, cards.Count), completeColor);
        }

        float y = summaryHeight + 16;
        for (int first = 0; first < cards.Count; first += columns)
        {
            int count = Mathf.Min(columns, cards.Count - first);
            float rowHeight = 0;
            for (int i = 0; i < count; i++)
                rowHeight = Mathf.Max(rowHeight, cards[first + i].Draw(theme, new Rect(0, 0, cardWidth, 0), completeColor, draw: false));
            if (draw)
                for (int i = 0; i < count; i++)
                    cards[first + i].Draw(theme, new Rect(i * (cardWidth + gap), y, cardWidth, rowHeight), completeColor);
            y += rowHeight + gap;
        }
        return y;
    }
}
