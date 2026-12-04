using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common.UI;

/// <summary>Shared native drawing with character-authored colors and nine-slice materials.</summary>
[StaticConstructorOnStartup]
internal sealed class CharacterPerkArt(Texture2D panel, Color ink, Color muted, Color accent, Color rule,
    Color dark, Color iconTint, Color focus, Texture2D button = null, Texture2D activeButton = null)
{
    internal readonly Color Ink = ink, Muted = muted, Gold = accent, Rule = rule, Dark = dark;
    private static readonly Texture2D Disc = CircleMask(false), Rim = CircleMask(true);
    internal void Frame(Rect rect, Color tint, float corner = 24f, bool drawCenter = true) =>
        CharacterUiFrame.Draw(rect, panel, tint, corner, drawCenter);
    internal void Label(Rect rect, string text, Color color, GameFont font = GameFont.Small,
        TextAnchor anchor = TextAnchor.UpperLeft)
    {
        Color old = GUI.color; GameFont oldFont = Text.Font; TextAnchor oldAnchor = Text.Anchor; bool wrap = Text.WordWrap;
        try
        {
            GUI.color = color; Text.Font = font; Text.Anchor = anchor; Text.WordWrap = true;
            Widgets.Label(rect, text ?? "");
        }
        finally { GUI.color = old; Text.Font = oldFont; Text.Anchor = oldAnchor; Text.WordWrap = wrap; }
    }
    internal float Height(string text, float width, GameFont font = GameFont.Small)
    {
        GameFont previous = Text.Font; bool wrap = Text.WordWrap;
        try { Text.Font = font; Text.WordWrap = true; return Mathf.Max(22, Text.CalcHeight(text ?? "", width)); }
        finally { Text.Font = previous; Text.WordWrap = wrap; }
    }
    internal void TextBlock(float width, ref float y, string text, Color color, GameFont font = GameFont.Small)
    {
        float height = Height(text, width, font);
        Label(new Rect(0, y, width, height), text, color, font); y += height + 8;
    }
    internal bool Button(Rect rect, string label, bool active = false, bool enabled = true, bool quiet = false)
    {
        bool clicked = PerkButtonInput.Button(rect, enabled, out var pointer);
        bool hover = pointer != PerkPointer.Idle;
        bool pressed = pointer == PerkPointer.Pressed;
        Rect face = pressed ? rect.ContractedBy(1) : rect;
        if (pressed) face.y += 1;
        Color tint = !enabled ? new Color(.52f, .54f, .57f) : active || hover ? Color.white
            : quiet ? new Color(.74f, .81f, .88f) : new Color(.89f, .92f, .96f);
        Texture2D skin = (active || hover ? activeButton : null) ?? button ?? panel;
        CharacterUiFrame.Draw(face, skin, tint, 12);
        if (hover || active)
        {
            Color wash = Gold;
            wash.a = pressed ? .32f : hover ? .21f : .10f;
            Widgets.DrawBoxSolid(face.ContractedBy(3), wash);
            if (active) Widgets.DrawBoxSolid(new Rect(face.x + 4, face.y + 6, 2, face.height - 12), Gold);
        }
        Rect caption = new(face.x + 4, face.y, face.width - 8, face.height);
        Label(caption, label, enabled ? active || hover ? Ink : Muted : Color.Lerp(Dark, Muted, .60f),
            GameFont.Small, TextAnchor.MiddleCenter);
        return clicked;
    }
    internal void Texture(Rect rect, Texture2D texture, Color tint)
    {
        Color old = GUI.color;
        GUI.color = tint; GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit); GUI.color = old;
    }
    private static Texture2D CircleMask(bool outline)
    {
        const int size = 128;
        const float radius = size * .5f - 1;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + .5f - size * .5f, dy = y + .5f - size * .5f;
                float inward = radius - Mathf.Sqrt(dx * dx + dy * dy);
                float coverage = Mathf.Clamp01((outline ? Mathf.Min(inward, 5f - inward) : inward) + .5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255 * coverage));
            }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = outline ? "Perk rim" : "Perk disc",
            filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
        return texture;
    }

    internal void Node(Rect rect, Texture2D icon, PerkNodeVisual state,
        bool selected, bool dim, PerkPointer pointer)
    {
        if (Event.current.type != EventType.Repaint) return;
        bool hover = pointer != PerkPointer.Idle;
        bool pressed = pointer == PerkPointer.Pressed;
        bool locked = state == PerkNodeVisual.Locked;
        float opacity = dim ? .28f : 1f;
        Color edge = locked ? Color.Lerp(Rule, Muted, .65f) : state == PerkNodeVisual.Available ? focus : Gold;
        if (hover) edge = Ink;
        edge.a = opacity;
        Rect face = pressed ? rect.ContractedBy(1.5f) : rect;
        if (selected || hover)
        {
            Color rim = selected ? focus : Ink;
            rim.a = opacity;
            Texture(face.ExpandedBy(hover ? 4.5f : 3.5f), Rim, rim);
        }
        Color fill = Color.Lerp(Dark, edge, pressed ? .42f : hover ? .28f : selected ? .16f : .04f);
        fill.a = opacity;
        Texture(face, Disc, fill);
        float iconAlpha = opacity * (locked && !hover ? .59f : 1f);
        Texture(face.ContractedBy(face.width * .13f), icon, new Color(iconTint.r, iconTint.g, iconTint.b, iconAlpha));
        Texture(face, Rim, edge);
        float size = Mathf.Clamp(face.width * .31f, 10, 16);
        Rect badge = new(face.xMax - size * .7f, face.yMax - size * .7f, size, size);
        Texture(badge.ExpandedBy(1), Disc, new Color(Dark.r, Dark.g, Dark.b, opacity));
        Symbol(badge, state, edge);
    }

    internal void Ring(Rect rect, Color color)
    {
        if (Event.current.type == EventType.Repaint) Texture(rect, Rim, color);
    }
    internal void Symbol(Rect rect, PerkNodeVisual state, Color color) =>
        CharacterUiSymbols.Draw(rect, state, color);

    internal void Ranks(Vector2 center, int rank, int maximum, Color color)
    {
        float start = center.x - (maximum - 1) * 5;
        for (int i = 0; i < maximum; i++)
        {
            Rect pip = new(start + i * 10 - 2, center.y - 2, 4, 4);
            if (i < rank) Widgets.DrawBoxSolid(pip, color);
            else { Color old = GUI.color; GUI.color = Rule; Widgets.DrawBox(pip); GUI.color = old; }
        }
    }
}
