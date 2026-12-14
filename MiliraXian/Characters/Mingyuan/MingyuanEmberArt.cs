using System.Collections.Generic;
using MiliraXian.Characters.Common;
using MiliraXian.Characters.Common.UI;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

/// <summary>Shared artwork is loaded at startup; labels and interactions remain native UI.</summary>
[StaticConstructorOnStartup]
internal static class MingyuanEmberArt
{
    private const string Folder = "MiliraXianMingyuan/UI/EmberBook/";
    internal static readonly Texture2D Backdrop = ContentFinder<Texture2D>.Get(Folder + "Backdrop");
    private static readonly Texture2D Panel = ContentFinder<Texture2D>.Get(Folder + "Panel");
    private static readonly Dictionary<MingyuanEmberNodeDef, Texture2D> Icons = LoadIcons();
    internal static readonly Color Ink = new(.94f, .87f, .74f);
    internal static readonly Color Muted = new(.67f, .61f, .53f);
    internal static readonly Color Gold = new(.91f, .64f, .32f);
    internal static readonly Color Highlight = new(1f, .84f, .55f);
    internal static readonly Color Rule = new(.34f, .26f, .18f);
    internal static readonly Color Dark = new(.09f, .075f, .065f);
    internal static readonly CharacterPerkArt Theme = new(Panel, Ink, Muted, Gold, Rule, Dark,
        new Color(1, .91f, .78f), Highlight);
    private static GUIStyle headingStyle;
    private static readonly GUIContent HeadingContent = new();

    private static Dictionary<MingyuanEmberNodeDef, Texture2D> LoadIcons()
    {
        Dictionary<MingyuanEmberNodeDef, Texture2D> result = new();
        foreach (var node in MingyuanEmberBook.Config.Nodes) result[node] = node.ResolveIcon(true, out _);
        return result;
    }
    internal static Texture2D Icon(MingyuanEmberNodeDef node) => Icons[node];
    internal static string T(string id, string source) => EmberText.Get(id, source);

    internal static void Heading(Rect rect, string text)
    {
        // 只有能排进一行的中文标题使用楷体，长标题沿用游戏的换行和字号。
        if (!text.NullOrEmpty() && text[0] is >= '\u4e00' and <= '\u9fff' && StoryTextLayout.KaiTi != null)
        {
            headingStyle ??= new GUIStyle(Text.CurFontStyle)
            {
                font = StoryTextLayout.KaiTi, fontSize = 24, wordWrap = false,
                alignment = TextAnchor.MiddleLeft, padding = new RectOffset()
            };
            HeadingContent.text = text;
            Vector2 size = headingStyle.CalcSize(HeadingContent);
            if (size.x <= rect.width && size.y <= rect.height)
            {
                Color old = GUI.color;
                try
                {
                    GUI.color = Highlight;
                    GUI.Label(rect, HeadingContent, headingStyle);
                }
                finally { GUI.color = old; }
                return;
            }
        }
        Label(rect, text, Highlight, GameFont.Medium);
    }

    internal static void Frame(Rect rect, Color tint, float corner = 24f, bool drawCenter = true) =>
        CharacterUiFrame.Draw(rect, Panel, tint, corner, drawCenter);

    internal static void Label(Rect r, string text, Color color, GameFont font = GameFont.Small, TextAnchor anchor = TextAnchor.UpperLeft) => Theme.Label(r, text, color, font, anchor);
    internal static float Height(string text, float width, GameFont font = GameFont.Small) => Theme.Height(text, width, font);
    internal static void TextBlock(float width, ref float y, string text, Color color, GameFont font = GameFont.Small) => Theme.TextBlock(width, ref y, text, color, font);
    internal static bool Button(Rect r, string text, bool active = false, bool enabled = true, bool quiet = false) => Theme.Button(r, text, active, enabled, quiet);
    internal static void Texture(Rect r, Texture2D texture, Color tint) => Theme.Texture(r, texture, tint);
    internal static void Symbol(Rect r, PerkNodeVisual state, Color color) => CharacterUiSymbols.Draw(r, state, color);
}
