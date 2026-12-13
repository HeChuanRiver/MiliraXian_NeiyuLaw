using System;
using System.Collections.Generic;
using System.IO;
using MiliraXian.Characters.Common.UI;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu.Cultivation;

[StaticConstructorOnStartup]
internal static class CultivationArt
{
    private const string Folder = "MiliraXianNeiyu/UI/Cultivation/";
    internal static readonly Color Ink = new(.93f, .97f, 1f), Muted = new(.69f, .79f, .88f),
        Accent = new(.63f, .9f, 1f), Pink = new(1, .75f, .87f), Gold = new(1, .88f, .67f),
        Rule = new(.31f, .44f, .58f, .65f), Navy = new(.056f, .105f, .18f);
    internal static readonly Texture2D Emblem = ContentFinder<Texture2D>.Get(Folder + "Emblem");
    internal static readonly Texture2D TreeBackdrop = ContentFinder<Texture2D>.Get(Folder + "TreeBackdrop");
    internal static readonly CharacterPerkArt Theme = new(ContentFinder<Texture2D>.Get(Folder + "Panel"),
        Ink, Muted, Accent, Rule, Navy, Color.white, Pink);
    // 立绘左上角的霓羽头像，取景以原图左上角为原点。
    internal static readonly Texture2D Portrait = RoundArt("Artwork/NeiyuIllustration.jpg", Emblem,
        (left: 169, top: 303, size: 512));
    private static readonly Dictionary<NeiyuCultivationNodeDef, Texture2D> Icons = new();

    internal static readonly Texture2D Glow = Mask("Glow", 128, (x, y, r) => Mathf.Pow(Mathf.Max(0, 1 - r * r), 3));
    internal static readonly Texture2D Face = Mask("Face", 128, (x, y, r) => (1 - r) * 64);
    internal static readonly Texture2D Ring = Mask("Ring", 256, (x, y, r) => (1 - Mathf.Abs(r - .973f) * 40) * 2);
    internal static readonly Texture2D Crown = Mask("Crown", 256, (x, y, r) =>
        y > .38f || Mathf.Abs(y) < .24f ? (1 - Mathf.Abs(r - .982f) * 65) * 1.5f : 0);
    internal static readonly Texture2D Star = Mask("Star", 64, (x, y, r) =>
        (1 - Mathf.Sqrt(Mathf.Abs(x)) - Mathf.Sqrt(Mathf.Abs(y))) * 12);
    internal static readonly Texture2D Wash = Mask("Wash", 64, (x, y, r) => (1 - y) * .5f);
    internal static readonly Texture2D Dial = Mask("Dial", 768, DialPixel);
    internal static readonly Texture2D Up = Stroke([5,12,12,5,19,12], [5,20,12,13,19,20]);
    internal static readonly Texture2D Hourglass = Stroke([5,3,19,3,19,7,5,17,5,21,19,21,19,17,5,7,5,3]);
    internal static readonly Texture2D Feather = Stroke([3,21,17,7], [6,18,6,12,14,3,18,2,21,4,22,8,19,12,14,12,17,14,12,18,6,18]);
    internal static readonly Texture2D Search = Stroke([9,3,13,4,16,7,17,11,15,15,11,17,7,16,4,13,3,9,5,5,9,3], [15,15,21,21]);
    internal static readonly Texture2D Scroll = Stroke([6,3,17,3,20,5,20,16,10,16,10,19,8,21,5,21,3,19,3,16,7,16,7,6,5,4,3,6,3,9,7,9],
        [8,21,18,21,20,19,20,16], [11,8,16,8], [11,12,15,12]);
    private static readonly Texture2D Gem = Stroke([2,9,7,3,17,3,22,9,12,21,2,9,22,9], [12,21,8,9,12,3,16,9,12,21]);
    private static readonly Texture2D Chip = Stroke([5,5,19,5,19,19,5,19,5,5], [9,9,15,9,15,15,9,15,9,9],
        [9,2,9,5],[15,2,15,5],[9,19,9,22],[15,19,15,22],[2,9,5,9],[2,15,5,15],[19,9,22,9],[19,15,22,15]);

    static CultivationArt()
    {
        var spellIcons = new Dictionary<string, Texture2D>();
        foreach (var node in CultivationService.Nodes)
        {
            var texture = node.ResolveIcon(true, out _);
            if (node.ability != null && !node.iconActive.NullOrEmpty())
            {
                if (!spellIcons.TryGetValue(node.iconActive, out var round))
                    spellIcons[node.iconActive] = round = RoundArt("Textures/" + node.iconActive + ".png", texture);
                texture = round;
            }
            Icons[node] = Glyph(node.effect) ?? texture;
        }
    }

    internal static string Caption(string id, string source)
    {
        string key = "MX_Cultivation_" + id;
        return key.CanTranslate() ? key.Translate().ToString() : source;
    }
    internal static Texture2D Icon(NeiyuCultivationNodeDef node) => Icons[node];
    internal static Texture2D MaterialIcon(ThingDef def) => def.defName switch
    {
        "Milira_Feather" => Feather, "Jade" => Gem, "ComponentSpacer" => Chip, _ => def.uiIcon
    };
    internal static Color Alpha(Color color, float opacity) => new(color.r, color.g, color.b, opacity);
    internal static Rect Square(Vector2 center, float diameter) =>
        new(center.x - diameter / 2, center.y - diameter / 2, diameter, diameter);

    // Sample the source once. Game textures may have already discarded their CPU pixels.
    private static Texture2D RoundArt(string relativePath, Texture2D fallback,
        (int left, int top, int size)? region = null)
    {
        string root = NeiyuLawMod.Instance?.Content?.RootDir;
        if (root.NullOrEmpty()) return fallback;
        string path = Path.Combine(root, "Content", relativePath);
        if (!File.Exists(path)) return fallback;
        Texture2D source = new(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!source.LoadImage(File.ReadAllBytes(path))) return fallback;
            var pixels = source.GetPixels32();
            int w = source.width, h = source.height;
            int side = region?.size ?? Mathf.Min(h, Mathf.RoundToInt(w / 1.11f));
            int left = region?.left ?? Mathf.RoundToInt((w - side) * .5f);
            int bottom = region is { } frame ? h - frame.top - side : Mathf.RoundToInt((h - side) * .5f);
            if (left < 0 || bottom < 0 || left + side > w || bottom + side > h) return fallback;
            var circle = new Color32[side * side];
            for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                {
                    var color = pixels[(bottom + y) * w + left + x];
                    float radius = new Vector2(x + .5f - side * .5f, y + .5f - side * .5f).magnitude;
                    color.a = (byte)(color.a * Mathf.Clamp01(side * .5f - radius));
                    circle[y * side + x] = color;
                }
            return Upload(relativePath, side, circle);
        }
        catch (Exception e)
        {
            Log.Warning($"[Neiyu] 无法读取修行图标 {relativePath}，使用原图标。{e.Message}");
            return fallback;
        }
        finally { UnityEngine.Object.DestroyImmediate(source); }
    }

    private static float DialPixel(float x, float y, float r)
    {
        if (r > 1f || r < .62f) return 0;
        float line = Mathf.Max(0, 1 - Mathf.Abs(r - .993f) * 270) * .26f;
        float angle = Mathf.Atan2(y, x);
        if (Mathf.Cos(angle * 144) > 0)
            line += Mathf.Max(0, 1 - Mathf.Abs(r - .88f) * 260) * .36f;
        if (r > .92f && r < .98f && Mathf.Cos(angle * 96) > .983f) line += .36f;
        return line + Mathf.Max(0, 1 - Mathf.Abs(r - .64f) * 265) * .35f;
    }

    private static Texture2D Mask(string name, int size, Func<float, float, float, float> opacity)
    {
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (2 * x + 1f) / size - 1, v = (2 * y + 1f) / size - 1;
                float alpha = opacity(u, v, Mathf.Sqrt(u * u + v * v));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(alpha)));
            }
        return Upload(name, size, pixels);
    }

    private static Texture2D Upload(string name, int size, Color32[] pixels)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "Neiyu " + name, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
        return texture;
    }

    // Each path uses a 24-unit square, with the origin at the top left.
    private static Texture2D Stroke(params int[][] paths)
    {
        List<(Vector2, Vector2)> lines = new();
        foreach (var p in paths)
            for (int i = 2; i < p.Length; i += 2)
                lines.Add((new Vector2(p[i-2], p[i-1]) / 24, new Vector2(p[i], p[i+1]) / 24));
        return CharacterUiSymbols.Bake("Neiyu symbol", lines.ToArray(), .038f);
    }

    internal static bool HasGlyph(NeiyuCultivationNodeDef n) =>
        n.IsExtension && n.effect is not (CultivationEffect.Origin or CultivationEffect.SwordFocus or CultivationEffect.SpellRoot);

    private static Texture2D Glyph(CultivationEffect effect) => effect switch
    {
        CultivationEffect.BowFocus => Stroke([4,12,5,8,8,5,12,4,16,5,19,8,20,12,19,16,16,19,12,20,8,19,5,16,4,12],
            [12,1,12,8],[12,16,12,23],[1,12,8,12],[16,12,23,12],[11,12,13,12]),
        CultivationEffect.MoveSpeed => Stroke([3,8,12,8,14,6,13,3,10,3,9,4],[2,12,19,12,21,10,21,8,19,6,18,6],[5,16,15,16,17,18,16,21,13,21]),
        CultivationEffect.ArmorFocus or CultivationEffect.ParryCounter => Stroke([3,3,8,4,18,15,15,18,4,8,3,3],[12,19,19,12],[17,17,21,21],
            [21,3,16,4,12,9],[21,3,20,8,15,12],[5,12,12,19],[7,17,3,21]),
        CultivationEffect.ApparelProtection => Stroke([9,3,11,6,13,6,15,3,22,6,20,11,17,10,17,21,7,21,7,10,4,11,2,6,9,3]),
        CultivationEffect.BowCooldown => Stroke([3,5,9,5,15,8,19,14,19,21,3,5],[3,21,21,3],[14,3,21,3,21,10]),
        CultivationEffect.SteadyHeart => Stroke([3,10,3,7,6,4,9,4,12,7,15,4,18,4,21,7,21,10,19,14,12,21,6,15],
            [1,12,7,12,9,9,12,16,14,12,18,12]),
        CultivationEffect.SwordResonance => Stroke([3,14,6,9,12,5,18,4,21,6,21,10,17,15,10,19,5,20,3,18,3,14],
            [8,4,12,6,18,13,19,18,16,21,11,19,5,12,4,7,6,4,8,4],[11,12,13,12]),
        CultivationEffect.FirstStrike or CultivationEffect.Finale => Stroke([10,3,12,10,19,12,12,14,10,21,8,14,1,12,8,10,10,3],
            [17,2,17,8],[14,5,20,5],[19,16,19,22],[16,19,22,19]),
        CultivationEffect.SwitchShield => Stroke([3,10,5,6,9,4,14,4,18,6,21,10,15,10],[21,10,21,4],
            [21,14,19,18,15,20,10,20,6,18,3,14,9,14],[3,14,3,20]),
        CultivationEffect.DodgeStep => Stroke([5,15,3,9,4,5,7,3,10,6,9,10,9,14,5,15],[6,18,9,17,9,20,7,21,6,18],
            [15,10,14,6,16,2,19,2,21,5,20,11,15,10],[15,13,19,14,18,17,15,16,15,13]),
        CultivationEffect.QuietShield => Stroke([12,2,20,5,20,12,18,17,12,22,6,17,4,12,4,5,12,2],[8,11,16,11],[12,7,12,15]),
        CultivationEffect.ShieldOverload => Stroke([12,2,20,5,20,12,18,17,12,22,6,17,4,12,4,5,12,2],[12,7,12,12],[12,15,12,16]),
        CultivationEffect.FlowerSword => Stroke([12,7,15,3,18,4,17,8,21,10,20,14,16,14,15,18,12,16,9,18,8,14,4,14,3,10,7,8,6,4,9,3,12,7],
            [10,11,12,9,14,11,12,13,10,11],[12,16,12,22],[12,22,6,19]),
        CultivationEffect.BreakStep => Stroke([3,3,21,21],[8,4,12,2,20,5,20,12,19,15],[4,8,4,12,6,17,12,22,16,19]),
        CultivationEffect.SwitchCooldown => Stroke([3,11,3,8,5,6,20,6],[16,2,20,6,16,10],[21,13,21,16,19,18,4,18],[8,14,4,18,8,22]),
        CultivationEffect.LastFeather => Feather,
        _ => null
    };
}
