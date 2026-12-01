using System.Collections.Generic;
using MiliraXian.Characters.Common.PerkSystem;
using MiliraXian.Characters.Common.UI;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu.Cultivation
{
    // Resolve shared artwork during startup, never while opening or drawing a window.
    [StaticConstructorOnStartup]
    internal static class CultivationArt
    {
        private const string Folder = "MiliraXianNeiyu/UI/Cultivation/";
        public static readonly Texture2D Emblem = ContentFinder<Texture2D>.Get(Folder + "Emblem");
        public static readonly Texture2D SoftBackdrop = ContentFinder<Texture2D>.Get(Folder + "SoftBackdrop");
        public static readonly Texture2D Panel = ContentFinder<Texture2D>.Get(Folder + "Panel");
        public static readonly Texture2D Button = ContentFinder<Texture2D>.Get(Folder + "Button");
        public static readonly Texture2D ButtonActive = ContentFinder<Texture2D>.Get(Folder + "ButtonActive");
        public static readonly Texture2D TreeBackdrop = ContentFinder<Texture2D>.Get(Folder + "TreeBackdrop");
        internal static readonly Color Ink = new(.89f, .94f, .98f), Muted = new(.66f, .77f, .83f),
            Accent = new(.72f, .88f, .99f), Pink = new(.94f, .72f, .85f), Rule = new(.32f, .43f, .52f);
        internal static readonly CharacterPerkArt Theme = new(Panel, Ink, Muted, Accent, Rule,
            new Color(.11f, .17f, .23f), Color.white, new Color(.64f, .74f, .94f, .12f), Button, ButtonActive);
        private static readonly Texture2D Disc = CircleMask(false), Rim = CircleMask(true);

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
                name = outline ? "Neiyu perk rim" : "Neiyu perk disc",
                filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return texture;
        }

        internal static void DrawNode(Rect rect, NeiyuCultivationNodeDef node, PerkNodeVisual state,
            bool selected, bool dim, PerkPointer pointer)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool hover = pointer != PerkPointer.Idle;
            bool pressed = pointer == PerkPointer.Pressed;
            bool locked = state == PerkNodeVisual.Locked;
            float opacity = dim ? .28f : 1f;
            Color edge = locked ? Color.Lerp(Rule, Muted, .65f) : state == PerkNodeVisual.Available ? Pink : Accent;
            if (hover) edge = Ink;
            edge.a = opacity;
            Rect face = pressed ? rect.ContractedBy(1.5f) : rect;
            if (selected || hover)
            {
                Color rim = selected ? Pink : Ink;
                rim.a = opacity;
                Theme.Texture(face.ExpandedBy(hover ? 4.5f : 3.5f), Rim, rim);
            }
            Color fill = Color.Lerp(Theme.Dark, edge, pressed ? .42f : hover ? .28f : selected ? .16f : .04f);
            fill.a = opacity;
            Theme.Texture(face, Disc, fill);
            float iconAlpha = opacity * (locked && !hover ? .59f : 1f);
            Theme.Texture(face.ContractedBy(face.width * .13f), Icon(node), new Color(1, 1, 1, iconAlpha));
            Theme.Texture(face, Rim, edge);
            float size = Mathf.Clamp(face.width * .31f, 10, 16);
            Rect badge = new(face.xMax - size * .7f, face.yMax - size * .7f, size, size);
            Theme.Texture(badge.ExpandedBy(1), Disc, new Color(Theme.Dark.r, Theme.Dark.g, Theme.Dark.b, opacity));
            Theme.Symbol(badge, state, edge);
        }

        private static readonly Dictionary<NeiyuCultivationNodeDef, Texture2D> NodeIcons = LoadNodeIcons();
        private static Dictionary<NeiyuCultivationNodeDef, Texture2D> LoadNodeIcons()
        {
            Dictionary<NeiyuCultivationNodeDef, Texture2D> icons = new();
            foreach (var node in CultivationService.Nodes) icons[node] = node.ResolveIcon(true, out _);
            return icons;
        }
        internal static Texture2D Icon(NeiyuCultivationNodeDef node) => NodeIcons[node];
        private static readonly Dictionary<CharacterPerkCategoryDef, Texture2D> CategoryIcons = LoadCategoryIcons();
        private static Dictionary<CharacterPerkCategoryDef, Texture2D> LoadCategoryIcons()
        {
            Dictionary<CharacterPerkCategoryDef, Texture2D> icons = new();
            foreach (var category in DefDatabase<CharacterPerkCategoryDef>.AllDefsListForReading)
                if (!category.iconPath.NullOrEmpty()) icons[category] = ContentFinder<Texture2D>.Get(category.iconPath);
            return icons;
        }
        public static Texture2D ForCategory(CharacterPerkCategoryDef category) =>
            category != null && CategoryIcons.TryGetValue(category, out var icon) ? icon : Emblem;

        public static void DrawFrame(Rect rect, Texture2D texture, Color tint, float corner = 28f) =>
            Common.UI.CharacterUiFrame.Draw(rect, texture, tint, corner);
    }
}
