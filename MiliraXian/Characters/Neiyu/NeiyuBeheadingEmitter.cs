using System;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu;

internal enum NeiyuBeheadingPhase
{
    Warmup,
    Dash,
    HeadCut,
    BodyHit
}

internal sealed class NeiyuBeheadingEmitter : VfxEmitter
{
    private int stateSlot, shapeSlot;
    private int startTick, endTick;
    private float seed, halfLength, halfWidth;
    private NeiyuBeheadingPhase phase;

    public NeiyuBeheadingEmitter() { }

    internal Vector3 Direction { private get; set; }
    internal float WarmupProgress { private get; set; }

    internal static VfxEmitterHandle Play(Map map, VfxDef def, VfxAnchor anchor, NeiyuBeheadingPhase phase,
        Vector3 direction, float halfLength, float halfWidth, int startTick, int seed)
    {
        var host = map.GetComponent<MapComponent_VfxEmitterHost>();
        VfxEmitterHandle handle = default;
        try
        {
            handle = host.Spawn(def, anchor);
            if (!host.TryGetEmitter(handle, out NeiyuBeheadingEmitter emitter))
                return default;

            emitter.Direction = direction;
            emitter.halfLength = halfLength;
            emitter.halfWidth = halfWidth;
            emitter.startTick = startTick;
            emitter.endTick = phase == NeiyuBeheadingPhase.Warmup
                ? int.MaxValue : startTick + def.lifetimeSeconds.SecondsToTicks();
            emitter.phase = phase;
            emitter.seed = (seed & 1023) / 1024f;
            emitter.Emit(emitter.Position, 0f, 1f, Color.white);
            emitter.Emit(emitter.Position, 0f, 1f, Color.white);
            return handle;
        }
        catch (Exception exception)
        {
            host.Destroy(handle);
            Log.ErrorOnce($"[霓羽] 断首特效 {def.defName} 创建失败。{exception}",
                GenText.StableStringHash(def.defName));
            return default;
        }
    }

    internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
    {
        base.Reset(effect, anchor, version, nowTick, position);
        WarmupProgress = 0f;
        stateSlot = effect.RequireVectorSlot("beheadingState");
        shapeSlot = effect.RequireVectorSlot("beheadingShape");
    }

    internal override bool Advance(float deltaSeconds, int nowTick, Map map)
    {
        if (nowTick >= endTick || !base.Advance(deltaSeconds, nowTick, map))
            return false;

        float intensity = NeiyuSwordCombatVfx.Intensity;
        bool visible = !Find.UIRoot.HideMotes && !Find.ScreenshotModeHandler.Active
            && NeiyuSwordCombatVfx.Enabled && intensity > 0f;
        Particles[0].Alive = Particles[1].Alive = visible;
        if (!visible)
            return true;

        Vector3 along = Direction * halfLength;
        Vector3 across = new Vector3(-Direction.z, 0f, Direction.x) * halfWidth;
        Particles[0].Position = Position - along;
        Particles[1].Position = Position + along;
        Particles[0].Side = Particles[1].Side = across;
        float progress = phase == NeiyuBeheadingPhase.Warmup ? WarmupProgress
            : Mathf.Clamp01(VisualClock.TicksSince(startTick) / (endTick - startTick));
        SetVectorChannel(stateSlot, new Vector4(progress, (float)phase, seed, intensity));
        SetVectorChannel(shapeSlot, new Vector4(halfLength, halfWidth, 0f, 0f));
        return true;
    }
}
