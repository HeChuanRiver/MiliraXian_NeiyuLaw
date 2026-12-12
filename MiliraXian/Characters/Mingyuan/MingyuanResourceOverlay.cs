using MiliraXian.Characters.Common.Vfx;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

[StaticConstructorOnStartup]
internal sealed class MingyuanResourceOverlay
{
    private const string Folder = "MiliraXianMingyuan/UI/";
    private static readonly Texture2D Ward = ContentFinder<Texture2D>.Get(Folder + "ProtectiveFlame");
    private static readonly Texture2D Flame = ContentFinder<Texture2D>.Get(Folder + "Overburn");
    private static readonly Color Gold = new(1f, .91f, .63f);
    private static readonly Color Scarlet = new(1f, .68f, .55f);

    // Only cache the selected pawn's captions. The artwork always uses the live fractions.
    private (float energy, float capacity) lastWard;
    private (float layers, float threshold, int seconds) lastBurn;
    private string wardText, burnText;

    internal void Draw(Pawn pawn, bool selected)
    {
        float cell = Find.CameraDriver.CellSizePixels;
        float size = Mathf.Clamp(cell * .58f, 18f, 29f) + (selected ? 3f : 0f);
        float offset = Mathf.Max(cell * .8f + size * .5f, selected ? 42f : 23f);
        Vector2 center = GenMapUI.LabelDrawPosFor(pawn, .22f);
        int tick = Find.TickManager.TicksGame;
        float phase = VisualClock.TicksSince(tick - tick % 144) * (Mathf.PI * 2f / 144f) + pawn.thingIDNumber % 31;
        float drift = Mathf.Sin(phase) * size * .055f;
        float top = center.y - size * .5f;
        Rect left = new(center.x - offset - size * .5f, top + drift, size, size);
        Rect right = new(center.x + offset - size * .5f, top - drift, size, size);

        Color color = GUI.color;
        GameFont font = Text.Font;
        TextAnchor anchor = Text.Anchor;
        bool wrap = Text.WordWrap;
        try
        {
            if (selected)
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.WordWrap = false;
            }

            var shield = pawn.health.hediffSet.GetFirstHediffOfDef(MingyuanUtility.ShieldDef)
                ?.TryGetComp<HediffComp_MingyuanProtectiveFlameShield>();
            if (shield != null)
            {
                float energy = shield.GetEnergy(out float capacity);
                DrawWard(left, Mathf.InverseLerp(0f, capacity, energy));
                if (selected)
                {
                    if (lastWard != (energy, capacity))
                    {
                        lastWard = (energy, capacity);
                        wardText = $"{Amount(energy)}/{capacity:0}";
                    }
                    DrawCaption(left.center.x, top + size, wardText, Gold);
                }
            }

            float layers = MingyuanUtility.GetSelfBurnLayers(pawn);
            float threshold = MingyuanUtility.GetSelfBurnOverburnThreshold(pawn);
            bool overburn = layers > threshold;
            float fraction = overburn
                ? Mathf.InverseLerp(threshold, MingyuanUtility.SelfBurnDef.maxSeverity, layers)
                : Mathf.InverseLerp(0f, threshold, layers);
            DrawFlame(right, fraction, overburn, phase);
            if (selected)
            {
                int seconds = overburn ? pawn.health.hediffSet.GetFirstHediffOfDef(MingyuanUtility.SelfBurnDef)
                    .TryGetComp<HediffComp_MingyuanSelfBurn>().OverburnReleaseSeconds : 0;
                if (lastBurn != (layers, threshold, seconds))
                {
                    lastBurn = (layers, threshold, seconds);
                    burnText = overburn ? $"+{Amount(layers - threshold)}  {seconds}s" : $"{Amount(layers)}/{threshold:0}";
                }
                DrawCaption(right.center.x, top + size, burnText, overburn ? new Color(1f, .84f, .89f) : Scarlet);
            }
        }
        finally
        {
            Text.WordWrap = wrap;
            Text.Anchor = anchor;
            Text.Font = font;
            GUI.color = color;
        }
    }

    private static void DrawWard(Rect rect, float fraction)
    {
        GUI.color = new Color(.33f, .31f, .36f, .94f);
        GUI.DrawTexture(rect, Ward);
        if (fraction <= 0f) return;

        // Keep the crest and feathers fixed as the light rises through the shield.
        GUI.color = Color.white;
        Rect lit = new(rect.x, rect.yMax - rect.height * fraction, rect.width, rect.height * fraction);
        Widgets.DrawTexturePart(lit, new Rect(0f, 1f - fraction, 1f, fraction), Ward);
    }

    private static void DrawFlame(Rect rect, float fraction, bool overburn, float phase)
    {
        if (!overburn)
        {
            GUI.color = new Color(.42f, .29f, .39f, .94f);
            GUI.DrawTexture(rect, Flame);
            if (fraction <= 0f) return;
            float height = rect.height * Mathf.Lerp(.18f, 1f, fraction);
            float width = rect.width * Mathf.Lerp(.28f, 1f, fraction);
            GUI.color = new Color(1f, .92f, .76f);
            GUI.DrawTexture(new Rect(rect.center.x - width * .5f, rect.yMax - height, width, height), Flame);
            return;
        }

        // Crossing the threshold lights both side flames, even for a fractional excess.
        float flicker = Mathf.Sin(phase * 3f);
        float small = rect.width * Mathf.Lerp(.29f, .54f, fraction);
        GUI.color = new Color(1f, .75f, .96f);
        for (int side = -1; side <= 1; side += 2)
        {
            float x = rect.center.x + side * rect.width * .48f;
            float y = rect.center.y - rect.height * (.12f + .18f * fraction + side * .05f * flicker);
            GUI.DrawTexture(new Rect(x - small * .5f, y - small * .5f, small, small), Flame);
        }
        GUI.color = Color.white;
        rect.yMin -= rect.height * (.08f + .22f * fraction + .04f * flicker);
        GUI.DrawTexture(rect, Flame);
    }

    private static string Amount(float value) =>
        value is > 0f and < 1f ? "<1" : Mathf.FloorToInt(value).ToStringCached();

    private static void DrawCaption(float center, float bottom, string value, Color tint)
    {
        float x = Mathf.Round(center) - 36f, y = Mathf.Round(bottom) - 2f;
        GUI.color = new Color(.07f, .035f, .08f);
        Widgets.Label(new Rect(x - 1f, y, 72f, 20f), value);
        Widgets.Label(new Rect(x + 1f, y, 72f, 20f), value);
        Widgets.Label(new Rect(x, y - 1f, 72f, 20f), value);
        Widgets.Label(new Rect(x, y + 1f, 72f, 20f), value);
        GUI.color = tint;
        Widgets.Label(new Rect(x, y, 72f, 20f), value);
    }
}
