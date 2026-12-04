using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu;

internal enum NeiyuBarrageBeat { None, Charge, Opening, Wave, Finale }

internal abstract class NeiyuBarrageEmitter : VfxEmitter
{
    // The Sprite pass sends these indices through the instance frame slot.
    protected enum Shape { Trail, Feather, Ring, Flash }

    protected static readonly Color Ice = new(0.44f, 0.81f, 1f);
    protected static readonly Color Pink = new(1f, 0.57f, 0.79f);
    protected static readonly Color White = new(0.9f, 0.97f, 1f);
    private int shapeSlot;

    internal static VfxEmitterHandle Spawn(Map map, VfxDef def, VfxAnchor anchor)
    {
        if (def == null) return default;
        try
        {
            return map.GetComponent<MapComponent_VfxEmitterHost>().Spawn(def, anchor);
        }
        catch (System.Exception exception)
        {
            Log.ErrorOnce($"[霓羽] 流羽裂界特效 {def.defName} 创建失败。{exception}",
                GenText.StableStringHash(def.defName));
            return default;
        }
    }

    internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
    {
        base.Reset(effect, anchor, version, nowTick, position);
        shapeSlot = effect.RequireParticleFloatSlot("shape");
    }

    protected static bool Visible(Map map, Vector3 position, int padding)
    {
        IntVec3 cell = position.ToIntVec3();
        return map == Find.CurrentMap && DebugViewSettings.drawThingsDynamic && !Find.UIRoot.HideMotes
            && !Find.ScreenshotModeHandler.Active && cell.InBounds(map) && !cell.Fogged(map)
            && Find.CameraDriver.CurrentViewRect.ExpandedBy(padding).Contains(cell);
    }

    protected void Sprite(Shape shape, Vector3 at, float size, float rotation, Color color, float alpha)
    {
        if (alpha <= 0.003f) return;
        color.a = alpha;
        int index = Emit(at, 0f, size, color, particleGroup: 1);
        if (index < 0) return;
        Particles[index].RotationDegrees = rotation;
        SetChannel(index, shapeSlot, (int)shape);
    }
}

internal sealed class NeiyuBarrageCastEmitter : NeiyuBarrageEmitter
{
    private const int WingPoints = 9;
    private int stripSlot;
    private int startTick, endTick;
    private float phase;
    private Vector3 direction;
    private NeiyuBarrageBeat beat;

    internal bool IsChargeOf(Pawn caster, int tick) => Anchor.Pawn == caster && startTick == tick;

    internal static VfxEmitterHandle Play(Map map, VfxAnchor anchor, Vector3 direction, int seed, int now,
        NeiyuBarrageBeat beat, int? endTick = null)
    {
        VfxDef def = beat == NeiyuBarrageBeat.Charge ? NeiyuVisualDefOf.MX_NY_BarrageCharge : NeiyuVisualDefOf.MX_NY_BarrageRelease;
        VfxEmitterHandle handle = Spawn(map, def, anchor);
        if (handle.Host != null && handle.Host.TryGetEmitter(handle, out NeiyuBarrageCastEmitter emitter))
        {
            emitter.direction = direction;
            emitter.phase = (seed & 255) * (Mathf.PI / 128f);
            emitter.startTick = now;
            emitter.endTick = endTick ?? now + def.lifetimeSeconds.SecondsToTicks();
            emitter.beat = beat;
        }
        return handle;
    }

    internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
    {
        base.Reset(effect, anchor, version, nowTick, position);
        stripSlot = effect.RequireParticleFloatSlot("strip");
    }

    internal override bool Advance(float deltaSeconds, int nowTick, Map map)
    {
        Count = 0;
        if (!base.Advance(deltaSeconds, nowTick, map) || nowTick >= endTick) return false;
        if (!Visible(map, Position, 10)) return true;

        float age = Mathf.Clamp01(VisualClock.TicksSince(startTick) / Mathf.Max(1, endTick - startTick));
        Vector3 right = new(direction.z, 0f, -direction.x);
        float aim = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        if (beat == NeiyuBarrageBeat.Charge)
            DrawCharge(age, right, aim);
        else
            DrawRelease(age, right, aim);
        return true;
    }

    private void DrawCharge(float age, Vector3 right, float aim)
    {
        float tension = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 0.94f, age));
        float reveal = Mathf.SmoothStep(0f, 1f, age * 4f);
        float reach = Mathf.Lerp(1.1f, 2.25f, reveal);
        Vector3 nock = Position + direction * Mathf.Lerp(0.92f, 0.40f, tension);
        DrawWings(nock, right, reach * Mathf.Lerp(1f, 0.70f, tension), 0.98f, 0.20f,
            reveal * (0.46f + tension * 0.48f), 0f);

        // Pass the particles back through the nock as the bow is drawn.
        for (int i = 0; i < 12; i++)
        {
            float travel = Mathf.Repeat(age * (1.35f + (i % 3) * 0.17f) + i / 12f, 1f);
            float angle = i * 2.399963f + phase - travel * 2.8f;
            float distance = reach * (1f - travel * travel) * (1f - tension * 0.58f);
            Vector3 at = nock + right * (Mathf.Cos(angle) * distance)
                + direction * (Mathf.Sin(angle) * distance * 0.62f);
            float alpha = reveal * Mathf.Sin(travel * Mathf.PI) * (0.40f + tension * 0.48f);
            Sprite(Shape.Feather, at, 0.38f + 0.25f * (1f - travel), aim - angle * Mathf.Rad2Deg,
                i % 2 == 0 ? Ice : Pink, alpha);
        }
        Sprite(Shape.Ring, nock, 1.9f - 1.19f * tension, aim + age * 70f, Pink, reveal * (0.25f + 0.34f * tension));
        Sprite(Shape.Flash, nock, 0.62f + 0.87f * tension, aim, Ice, reveal * (0.36f + 0.64f * tension));
    }

    private void DrawRelease(float age, Vector3 right, float aim)
    {
        bool finale = beat == NeiyuBarrageBeat.Finale;
        float strength = beat == NeiyuBarrageBeat.Opening ? 1f : finale ? 0.92f : 0.57f;
        float sweep = 1f - (1f - age) * (1f - age);
        float dissolve = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.96f, age));
        float sideSlip = beat == NeiyuBarrageBeat.Wave ? Mathf.Cos(phase) * 0.45f : 0f;
        Vector3 front = Position + direction * (0.53f + (3.9f + strength * 2.1f) * sweep) + right * sideSlip;
        float spread = finale ? Mathf.Lerp(2.9f, 0.42f, sweep) : 0.85f + 2.85f * sweep;
        DrawWings(front, right, spread * strength, 0.86f + 1.85f * sweep,
            0.39f * strength, dissolve * (0.63f + strength * 0.37f), sweep);

        Vector3 launch = Position + direction * 0.47f;
        float flash = Mathf.Clamp01(1f - age * 4.8f);
        Sprite(Shape.Flash, launch, 3.4f * strength, aim, finale ? Pink : Ice, flash * strength);
        Sprite(Shape.Ring, launch, (1f + 4.7f * sweep) * strength, aim, finale ? Ice : Pink, dissolve * strength * 0.53f);
        for (int i = 0; i < 14; i++)
        {
            float u = (i + 0.5f) / 14f;
            float drift = Mathf.Sin(i * 2.399963f + phase);
            float lateral = (u * 2f - 1f) * strength;
            Vector3 at = launch + direction * ((2f + 5.5f * u + drift) * sweep)
                + right * (lateral * (1.0f + 3.6f * sweep) + sideSlip);
            Sprite(Shape.Feather, at, (0.42f + 0.46f * strength) * (1f - 0.43f * age),
                aim + lateral * 65f + drift * 26f * age, Color.Lerp(Ice, Pink, u), dissolve * strength * 0.88f);
        }
    }

    private void DrawWings(Vector3 joint, Vector3 right, float spread, float length, float width, float alpha, float sweep)
    {
        for (int wing = 0; wing < 2; wing++)
        {
            float sign = wing == 0 ? -1f : 1f;
            for (int strand = 0; strand < 3; strand++)
            {
                int strip = wing * 3 + strand;
                for (int j = 0; j < WingPoints; j++)
                {
                    float u = j / (float)(WingPoints - 1);
                    float arc = Mathf.Sin(Mathf.PI * u);
                    float tip = u * u;
                    Vector3 at = joint + right * (sign * spread * (0.09f + u * (1f - strand * 0.18f)))
                        + direction * (length * (0.39f * arc - (0.67f + 0.24f * strand) * tip) + sweep * u * 0.5f);
                    Color tint = Color.Lerp(wing == 0 ? Ice : Pink, White, (1f - u) * (strand == 0 ? 0.72f : 0.39f));
                    tint.a = alpha * (strand == 0 ? 0.94f : 0.46f) * (0.18f + arc * 0.82f);
                    int index = Emit(at, 0f, width * (0.12f + arc * (strand == 0 ? 0.88f : 0.42f)), tint);
                    if (index >= 0) SetChannel(index, stripSlot, strip);
                }
            }
        }
    }
}

internal sealed class NeiyuBarrageArrowEmitter : NeiyuBarrageEmitter
{
    private const int MinImpactRingTicks = 24;
    private int flightFrame;
    private int impactTick, burstTicks;
    private float angle, phase;
    private bool accented, hit, shield;

    internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
    {
        base.Reset(effect, anchor, version, nowTick, position);
        flightFrame = -1;
        burstTicks = 0;
    }

    internal void PushFlight(Vector3 head, Quaternion rotation, float distance, bool accent, int seed)
    {
        flightFrame = Time.frameCount;
        Count = 0;
        float size = (accent ? 1.57f : 1.06f) * Mathf.Lerp(0.29f, 1f, distance / 2.4f);
        Vector3 direction = rotation * Vector3.forward;
        Vector3 center = head - direction * (0.35f + size * 1.27f);
        Color tint = Color.Lerp(Ice, Pink, (seed & 7) / 7f);
        Sprite(Shape.Trail, center, size, rotation.eulerAngles.y, tint, accent ? 1f : 0.76f);
    }

    internal static void PlayImpact(Map map, Vector3 position, float rotation, bool accent, bool hit, bool shield, int seed)
    {
        VfxEmitterHandle handle = Spawn(map, NeiyuVisualDefOf.MX_NY_BarrageImpact, VfxAnchor.At(position));
        if (handle.Host == null || !handle.Host.TryGetEmitter(handle, out NeiyuBarrageArrowEmitter emitter)) return;
        emitter.impactTick = Find.TickManager.TicksGame;
        emitter.burstTicks = accent ? 32 : shield || hit ? 23 : 11;
        emitter.angle = rotation;
        emitter.phase = (seed & 255) * (Mathf.PI / 128f);
        emitter.accented = accent;
        emitter.hit = hit;
        emitter.shield = shield;
    }

    internal override bool Advance(float deltaSeconds, int nowTick, Map map)
    {
        if (burstTicks == 0)
        {
            if (flightFrame != Time.frameCount) Count = 0;
            return base.Advance(deltaSeconds, nowTick, map);
        }

        Count = 0;
        int ringTicks = Mathf.Max(MinImpactRingTicks, burstTicks);
        if (!base.Advance(deltaSeconds, nowTick, map) || nowTick >= impactTick + ringTicks) return false;
        if (!Visible(map, Position, 4)) return true;

        float ticks = VisualClock.TicksSince(impactTick);
        float ringAge = Mathf.Clamp01(ticks / ringTicks);
        float ringSpread = ringAge * (2f - ringAge);
        float ringFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.16f, 1f, ringAge));
        float ringSize = Mathf.Lerp(0.72f, accented ? 3.5f : 3.1f, ringSpread);
        float ringLight = accented ? 0.92f : shield ? 0.82f : 0.57f;
        Sprite(Shape.Ring, Position, ringSize, angle, Color.Lerp(Ice, White, 0.32f), ringFade * ringLight);

        if (ticks >= burstTicks) return true;
        float age = Mathf.Clamp01(ticks / burstTicks);
        float strength = accented ? 1f : shield ? 0.82f : hit ? 0.70f : 0.38f;
        float fade = (1f - age) * (1f - age);
        float spread = age * (2f - age);
        Color tint = shield ? Ice : Color.Lerp(Ice, Pink, phase / (2f * Mathf.PI));
        Sprite(Shape.Flash, Position, (1.5f + age * 0.75f) * strength, angle, tint, fade * strength);

        int count = accented ? 6 : hit || shield ? 3 : 1;
        for (int i = 0; i < count; i++)
        {
            float ray = (angle + 180f) * Mathf.Deg2Rad + Mathf.Cos(phase + i * 2.399963f) * 1.48f;
            float travel = 0.08f + (0.75f + 0.22f * (i % 3)) * spread * strength;
            Vector3 at = Position + new Vector3(Mathf.Sin(ray), 0f, Mathf.Cos(ray)) * travel;
            Sprite(Shape.Feather, at, (0.52f + (i % 2) * 0.21f) * strength, ray * Mathf.Rad2Deg + age * 74f,
                i % 2 == 0 ? tint : White, (1f - age) * strength);
        }
        return true;
    }
}
