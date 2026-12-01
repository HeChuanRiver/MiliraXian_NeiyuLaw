using System;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu;

internal enum NeiyuSkyfallEffect
{
    Warmup,
    Takeoff,
    Warning,
    Ascent,
    Dive,
    Impact
}

internal sealed class NeiyuSkyfallEmitter : VfxEmitter
{
    private int timingSlot, startTick, endTick;
    private float phaseOffset;

    public NeiyuSkyfallEmitter() { }

    internal static VfxEmitterHandle Play(Map map, VfxAnchor anchor, NeiyuSkyfallEffect phase,
        float radius, int seed, int startTick, int endTick)
    {
        VfxDef def = phase switch
        {
            NeiyuSkyfallEffect.Ascent or NeiyuSkyfallEffect.Dive => NeiyuVisualDefOf.MX_NY_SkyfallFlight,
            NeiyuSkyfallEffect.Impact => NeiyuVisualDefOf.MX_NY_SkyfallImpact,
            _ => NeiyuVisualDefOf.MX_NY_SkyfallGround
        };
        var host = map.GetComponent<MapComponent_VfxEmitterHost>();
        VfxEmitterHandle handle = default;
        try
        {
            handle = host.Spawn(def, anchor);
            if (!host.TryGetEmitter(handle, out NeiyuSkyfallEmitter emitter))
            {
                host.Destroy(handle);
                return default;
            }

            emitter.startTick = startTick;
            emitter.endTick = endTick;
            emitter.phaseOffset = (seed & 1023) * (2f * Mathf.PI / 1024f);
            emitter.SetEmitterChannel(VfxChannels.Radius, radius);
            emitter.SetEmitterChannel("skyfallPhase", (float)phase);
            return handle;
        }
        catch (Exception exception)
        {
            host.Destroy(handle);
            Log.ErrorOnce($"[霓羽] 天坠特效创建失败。{exception}", GenText.StableStringHash("MX_NY_SkyfallEmitter"));
            return default;
        }
    }

    internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
    {
        base.Reset(effect, anchor, version, nowTick, position);
        timingSlot = effect.RequireVectorSlot("skyfallTiming");
    }

    internal override bool Advance(float deltaSeconds, int nowTick, Map map)
    {
        if (nowTick >= endTick || !base.Advance(deltaSeconds, nowTick, map))
            return false;

        float elapsed = Mathf.Max(0f, VisualClock.TicksSince(startTick));
        float progress = Mathf.Clamp01(elapsed / Mathf.Max(1, endTick - startTick));
        SetVectorChannel(timingSlot, new Vector4(progress, phaseOffset, 0f, 0f));
        return true;
    }
}
