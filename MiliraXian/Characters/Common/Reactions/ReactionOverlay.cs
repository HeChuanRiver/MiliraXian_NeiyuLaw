using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common.Reactions;

[StaticConstructorOnStartup]
internal static class ReactionTextures
{
    // 镜头只决定角色的屏幕位置，所有尺寸按界面单位计算。
    private const int BodyWidth = 60, BodyHeight = 54, Tail = 14, Padding = 4, FaceSize = 42;
    private const int Width = BodyWidth + Tail + Padding * 2, Height = BodyHeight + Padding * 2;
    private static readonly Texture2D Frame = MakeFrame();
    internal static Texture2D[] Load(string path)
    {
        var faces = new Texture2D[(int)ReactionFace.Ouch + 1];
        foreach (var face in Enum.GetValues<ReactionFace>())
            if (face != ReactionFace.None)
                faces[(int)face] = ContentFinder<Texture2D>.Get($"{path}_{(int)face:00}_{face}");
        return faces;
    }

    // 框体和尖尾使用同一条轮廓，避免接缝处出现横线。
    private static float Outline(float x, float y)
    {
        const float radius = 9f;
        float dx = Mathf.Abs(x - BodyWidth * .5f) - BodyWidth * .5f + radius;
        float dy = Mathf.Abs(y - BodyHeight * .5f) - BodyHeight * .5f + radius;
        float box = new Vector2(Mathf.Max(0, dx), Mathf.Max(0, dy)).magnitude
            + Mathf.Min(0, Mathf.Max(dx, dy)) - radius;
        float u = x + Tail, v = BodyHeight - y;
        float wedge = Mathf.Max((v - 1.2f * u) * .64f, (.4f * u - v) * .93f);
        return Mathf.Min(box, Mathf.Max(wedge, x - radius));
    }

    private static Texture2D MakeFrame()
    {
        const int scale = 3, w = Width * scale, h = Height * scale;
        Color ink = new Color32(40, 48, 65, 255);
        Color rim = new Color32(192, 219, 234, 255);
        Color baseTint = new Color32(236, 246, 253, 255);
        var pixels = new Color32[w * h];
        for (int row = 0; row < h; row++)
        {
            float y = (row + .5f) / scale - Padding;
            Color paper = Color.Lerp(Color.white, baseTint, y / BodyHeight);
            for (int col = 0; col < w; col++)
            {
                float x = (col + .5f) / scale - Padding - Tail;
                float d = Outline(x, y);
                Color fill = Color.Lerp(rim, paper, (-d - 2f) * 1.6f);
                Color pixel = Color.Lerp(ink, fill, (-d - 1.05f) * 3f);
                if (d > 0f)
                {
                    float shadow = .32f * Mathf.Clamp01(1f - Outline(x, y - 1.5f) * .5f);
                    pixel.a = Mathf.Lerp(1f, shadow, d * 2f);
                }
                pixels[(h - 1 - row) * w + col] = pixel;
            }
        }
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, true)
        {
            name = "Character speech bubble", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
        return texture;
    }

    internal static Rect Bounds(Vector2 head, bool left)
    {
        const float tipGap = 22f;
        float edge = head.x + (left ? -1 : 1) * (tipGap - Padding);
        float top = head.y + 9f - BodyHeight - Padding;
        return new Rect(Snap(left ? edge - Width : edge), Mathf.Max(0f, Snap(top)), Width, Height);
    }

    private static float Snap(float value) => Mathf.Round(value * Prefs.UIScale) / Prefs.UIScale;

    internal static void Draw(Rect bounds, bool left, Texture2D texture)
    {
        // 左侧只翻转底框，让发饰和符号保持原来的方向。
        GUI.DrawTextureWithTexCoords(bounds, Frame, left ? new Rect(1, 0, -1, 1) : new Rect(0, 0, 1, 1), true);
        float x = bounds.x + Padding + (left ? 0 : Tail) + (BodyWidth - FaceSize) * .5f;
        float y = bounds.y + Padding + (BodyHeight - FaceSize) * .5f;
        GUI.DrawTexture(new Rect(Snap(x), Snap(y), FaceSize, FaceSize), texture);
    }
}

public sealed class MapComponent_ReactionBubbles : MapComponent
{
    public MapComponent_ReactionBubbles(Map map) : base(map) { }

    // 观察者由角色状态在入图时登记。绘制列表只保留正在显示的气泡。
    private readonly List<Pawn> observers = new();
    internal IReadOnlyList<Pawn> Observers => observers;

    internal void Register(Pawn pawn)
    {
        if (!observers.Contains(pawn)) observers.Add(pawn);
    }

    internal void Forget(Pawn pawn) => observers.Remove(pawn);

    public override void MapComponentTick()
    {
        for (int i = observers.Count - 1; i >= 0; i--)
            if (observers[i].Map != map || observers[i].Dead) observers.RemoveAt(i);
    }

    internal int LastLoss { get; set; } = -1;
    private readonly List<PawnReactions> reactions = new();
    private readonly List<Rect> drawn = new();

    internal void ShowReaction(PawnReactions item)
    {
        if (!reactions.Contains(item)) reactions.Add(item);
    }

    public override void MapComponentUpdate()
    {
        for (int i = reactions.Count - 1; i >= 0; i--)
            if (!reactions[i].Update(map)) reactions.RemoveAt(i);
    }

    public override void MapComponentOnGUI()
    {
        if (reactions.Count == 0 || Event.current.type != EventType.Repaint) return;
        drawn.Clear();
        Color original = GUI.color;
        Matrix4x4 originalMatrix = GUI.matrix;
        try
        {
            // 与 Verse.UI.ApplyUIScale 一致，只保留玩家设置的界面缩放。
            float scale = Prefs.UIScale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            for (int i = reactions.Count - 1; i >= 0; i--)
                if (!reactions[i].Draw(map, drawn)) reactions.RemoveAt(i);
        }
        finally
        {
            GUI.matrix = originalMatrix;
            GUI.color = original;
        }
    }
}

internal abstract partial class PawnReactions
{
    private Pawn speaker;

    internal bool Update(Map map)
    {
        if (displayMap != map) return false;
        // 倍速只折算气泡在画面上的停留时间，触发和冷却仍按实际游戏刻处理。
        int now = Now;
        if (displayed && now > lastFrameTick)
            remaining -= (now - lastFrameTick) / Mathf.Max(1f, Find.TickManager.TickRateMultiplier);
        lastFrameTick = now;
        if (remaining <= 0f || Pawn.Map != map || map != Find.CurrentMap || !WorldRendererUtility.DrawingMap || !Pawn.Spawned || Pawn.Dead
            || preview && (!Prefs.DevMode || !DebugSettings.ShowDevGizmos))
            return Dismiss("已结束或离开地图");
        if (!preview && StateBlock(current, scene) is { } reason) return Dismiss(reason);
        return true;
    }

    private bool Dismiss(string reason)
    {
        if (!displayed)
        {
            if (preview) PreviewResult(reason);
            else RecordDecision(current, reason);
        }
        displayMap = null;
        return false;
    }

    internal bool Draw(Map map, List<Rect> drawn)
    {
        if (displayMap != map) return false;
        if (Pawn.Map != map || !Pawn.Spawned || Pawn.Dead) return Dismiss("角色已离图或死亡");
        if (!preview && StateBlock(current, scene) is { } reason) return Dismiss(reason);
        if (!DebugViewSettings.drawThingsDynamic || Find.ScreenshotModeHandler.Active || Find.UIRoot.HideMotes)
            return Dismiss("当前界面隐藏地图效果");
        if (!Find.CameraDriver.CurrentViewRect.Contains(Pawn.Position) || Pawn.IsHiddenFromPlayer() || Pawn.Position.Fogged(map))
            return Dismiss("角色不在可见范围内");
        Vector2 anchor = GenMapUI.LabelDrawPosFor(Pawn, .55f);
        bool talking = interactionUntil > Now;
        Rect speech = default;
        if (talking && speaker is { Spawned: true } && speaker.Map == map)
        {
            // 原版 InteractionMoteBase 偏移 (0.75, 0.75)，对话图标宽 1.25 格。
            float cell = Verse.UI.CurUICellSize();
            Vector2 pos = GenMapUI.LabelDrawPosFor(speaker, .75f);
            speech = new Rect(pos.x + .125f * cell, pos.y - .625f * cell, 1.25f * cell, 1.25f * cell);
        }
        bool left = talking;
        Rect rect = ReactionTextures.Bounds(anchor, left);
        if (!Free(rect, drawn) || rect.Overlaps(speech))
        {
            left = !left;
            rect = ReactionTextures.Bounds(anchor, left);
            if ((talking && speaker == null) || !Free(rect, drawn) || rect.Overlaps(speech))
                return Dismiss("屏幕边缘或对话气泡遮挡");
        }

        GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(remaining / 9f));
        ReactionTextures.Draw(rect, left, Faces[(int)current]);
        drawn.Add(rect);
        if (!displayed)
        {
            if (preview) PreviewResult("已绘制");
            BeginInterval();
        }
        return true;
    }

    private static bool Free(Rect area, List<Rect> drawn)
    {
        if (area.x < 0 || area.y < 0 || area.xMax > Verse.UI.screenWidth || area.yMax > Verse.UI.screenHeight) return false;
        foreach (Rect other in drawn)
            if (area.Overlaps(other)) return false;
        return true;
    }
}
