using System;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu;

internal enum NeiyuFlowerArrayPhase
{
    PrayerWarmup = 0,
    PrayerBloom = 1,
    Blessed = 2,
    ToxinWarmup = 3,
    ToxinBloom = 4,
    Poisoned = 5,
    Berserk = 6,
}

internal sealed class NeiyuFlowerArrayEmitter : VfxEmitter
{
    private readonly struct Petal(float angle, float distance, float delay, float life, float size, Color tint)
    {
        internal readonly float Angle = angle, Distance = distance, Delay = delay, Life = life, Size = size;
        internal readonly Color Tint = tint;
    }

    private static readonly Color Ice = new(0.52f, 0.89f, 1f);
    private static readonly Color Pink = new(1f, 0.62f, 0.81f);
    private Petal[] petals;
    private int stateSlot, phaseSlot, startTick, endTick;
    private float radius, phaseOffset;

    public NeiyuFlowerArrayEmitter() { }

    internal static VfxEmitterHandle Play(Map map, VfxDef def, VfxAnchor anchor, NeiyuFlowerArrayPhase phase,
        float radius, int seed, int startTick, int? endTick = null)
    {
        var host = map.GetComponent<MapComponent_VfxEmitterHost>();
        VfxEmitterHandle handle = default;
        try
        {
            handle = host.Spawn(def, anchor);
            if (!host.TryGetEmitter(handle, out NeiyuFlowerArrayEmitter emitter))
                return default;
            emitter.startTick = startTick;
            emitter.endTick = endTick ?? startTick + def.lifetimeSeconds.SecondsToTicks();
            emitter.radius = Mathf.Max(0.05f, radius);
            emitter.phaseOffset = (seed & 1023) * (2f * Mathf.PI / 1024f);
            emitter.SetEmitterChannel(emitter.phaseSlot, (float)phase);
            emitter.SetEmitterChannel(VfxChannels.Radius, emitter.radius);
            if (phase == NeiyuFlowerArrayPhase.PrayerBloom)
                emitter.SpawnPetals(seed);
            return handle;
        }
        catch (Exception exception)
        {
            host.Destroy(handle);
            Log.ErrorOnce($"[霓羽] 花阵特效 {def.defName} 创建失败：{exception}",
                GenText.StableStringHash(def.defName));
            return default;
        }
    }

    internal static void PlayRecipient(Pawn pawn, NeiyuFlowerArrayPhase phase, int casterId, int now)
    {
        if (pawn.Spawned)
            Play(pawn.Map, NeiyuVisualDefOf.MX_NY_FlowerArrayRecipient, VfxAnchor.Follow(pawn),
                phase, 0.67f, unchecked(casterId * 397) ^ pawn.thingIDNumber ^ now, now);
    }

    internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
    {
        base.Reset(effect, anchor, version, nowTick, position);
        stateSlot = effect.RequireVectorSlot("flowerArray");
        phaseSlot = effect.RequireEmitterFloatSlot("flowerArrayPhase");
    }

    internal override bool Advance(float deltaSeconds, int nowTick, Map map)
    {
        if (nowTick >= endTick || !base.Advance(deltaSeconds, nowTick, map))
            return false;

        float ticks = Mathf.Max(0f, VisualClock.TicksSince(startTick));
        float seconds = ticks / 60f;
        float progress = Mathf.Clamp01(ticks / Mathf.Max(1, endTick - startTick));
        SetVectorChannel(stateSlot, new Vector4(radius, seconds, progress, phaseOffset));

        for (int i = 0; i < Count; i++)
        {
            ref VfxParticle particle = ref Particles[i];
            Petal petal = petals[i];
            float age = (seconds - petal.Delay) / petal.Life;
            if (age <= 0f || age >= 1f)
            {
                particle.Alive = false;
                continue;
            }

            float easeOut = age * (2f - age);
            float angle = petal.Angle + easeOut * 0.58f + Mathf.Sin(age * 7f + petal.Angle) * 0.10f;
            float distance = petal.Distance * Mathf.Lerp(0.65f, 1.10f, easeOut);
            var offset = new Vector3(Mathf.Sin(angle) * distance, 0f,
                Mathf.Cos(angle) * distance + Mathf.Sin(age * Mathf.PI) * 0.48f);
            particle.Alive = true;
            particle.Position = Position + offset;
            particle.RotationDegrees = angle * Mathf.Rad2Deg + age * 138f;
            particle.Size = petal.Size * (0.88f + 0.22f * Mathf.Sin(age * 9f + petal.Angle));
            particle.Color = petal.Tint;
            particle.Color.a = Mathf.SmoothStep(0f, 1f, age / 0.18f) *
                (1f - Mathf.SmoothStep(0f, 1f, (age - 0.52f) / 0.48f));
        }
        return true;
    }

    private void SpawnPetals(int seed)
    {
        int count = Mathf.Min(Effect.Capacity, Mathf.RoundToInt(22f + radius * 4f));
        if (petals == null || petals.Length < count)
            petals = new Petal[count];
        var random = new System.Random(seed);
        for (int i = 0; i < count; i++)
        {
            float angle = phaseOffset + i * 2.399963f;
            float distance = radius * Mathf.Lerp(0.22f, 0.92f, Mathf.Sqrt(random.NextSingle()));
            float delay = 0.10f + 0.42f * distance / radius + random.NextSingle() * 0.12f;
            float life = Mathf.Lerp(0.62f, 1.01f, random.NextSingle());
            float size = Mathf.Lerp(0.14f, 0.34f, random.NextSingle());
            Color tint = Color.Lerp(Ice, Pink, random.NextSingle());
            petals[i] = new Petal(angle, distance, delay, life, size, tint);
            int index = Emit(Position, 0f, size, tint);
            Particles[index].Alive = false;
        }
    }
}
