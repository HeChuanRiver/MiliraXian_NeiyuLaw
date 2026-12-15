using System.Collections.Generic;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.BladeBody;
using MiliraXian.Characters.Common.Vfx.Emitter;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

public sealed class MingyuanTimeBurnVfxDef : Def
{
    public VfxDef scene, marker;
    public float finisherWidth = 2.15f;
    public float finisherReachFactor = 1.18f;
    public float hourglassSize = 4.4f;
    public float markerSize = 1.25f;
    public int particleCount = 42;
    public int fragmentColumns = 4;
    public int fragmentRows = 4;
    public Color core = new(.97f, .9f, 1f);
    public Color flame = new(.58f, .16f, 1f);
    public Color shadow = new(.16f, .035f, .28f);

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (string error in base.ConfigErrors()) yield return error;
        if (scene == null || marker == null || finisherWidth <= 0f
            || finisherReachFactor <= 0f || hourglassSize <= 0f || markerSize <= 0f
            || particleCount is < 0 or > 80 || fragmentColumns is < 2 or > 8 || fragmentRows is < 2 or > 8)
            yield return "时间燃烧视觉配置缺少发射器，或尺寸/粒子/碎片数量超出范围。";
    }
}

[DefOf]
public static class MingyuanTimeBurnVisualDefOf
{
    public static MingyuanTimeBurnVfxDef MX_Mingyuan_TimeBurnVfx;
}

internal sealed class TimeBurnMesh
{
    internal readonly VfxMeshWriter Writer = new();
    private readonly List<Vector4> states = new();
    internal void Clear() { Writer.Clear(); states.Clear(); }
    private void State(Vector4 state, int count) { for (int i = 0; i < count; i++) states.Add(state); }
    internal void Quad(Vector3 center, Vector3 right, Vector3 up, Color color, Vector4 state)
    {
        Writer.AddQuad(center - right - up, center - right + up, center + right + up, center + right - up,
            Vector2.zero, Vector2.up, Vector2.one, Vector2.right, color);
        State(state, 4);
    }
    internal void Shard(Vector3 center, Quaternion rotation, float size, Vector2 a, Vector2 b, Vector2 c,
        Color color, Vector4 state, float face = 1f)
    {
        Vector2 mid = (a + b + c) / 3f;
        Vector3 Vertex(Vector2 uv) => center + rotation * new Vector3((uv.x - mid.x) * face, 0f, uv.y - mid.y) * size;
        // The second triangle is degenerate; retain the existing mesh writer and its pooled buffers.
        Writer.AddQuad(Vertex(a), Vertex(b), Vertex(c), Vertex(c), a, b, c, c, color);
        State(state, 4);
    }
    internal void Upload(Mesh mesh) { Writer.Upload(mesh); mesh.SetUVs(1, states); }
}

internal sealed class MingyuanTimeBurnEffect : VfxEffect
{
    internal MingyuanTimeBurnEffect(VfxDef def) : base(def) { }
    internal override void Build(VfxDef def)
    {
        base.Build(def);
        var layers = def.GetModExtension<MingyuanMeshLayers>()?.layers;
        if (layers is not [{ name: "hourglass", renderer: "Glass" } glass])
            throw new System.InvalidOperationException($"{def.defName} 需要一个 hourglass 碎片层。");
        Passes.Add(MingyuanMeshLayers.Compile(glass, TimeBurnGlassRenderer.Instance));
    }
}

// The incision can split a triangle across both halves. Its original UVs and
// the per-face cut parameters cannot be recovered from a Sprite quad.
internal sealed class TimeBurnGlassRenderer : IVfxRenderer
{
    internal static readonly TimeBurnGlassRenderer Instance = new();
    private static readonly int TimeId = Shader.PropertyToID("_Time");
    private static readonly int CoreId = Shader.PropertyToID("_Core");
    private static readonly int FlameId = Shader.PropertyToID("_Flame");
    private static readonly int ShadowId = Shader.PropertyToID("_Shadow");

    public void Render(VfxEmitter emitter, VfxPass pass, int index, in VfxRenderContext context)
    {
        var effect = (TimeBurnEmitterBase)emitter;
        if (effect.Glass.Writer.IsEmpty || pass.Material == null) return;
        Mesh mesh = emitter.MeshAt(index);
        effect.Glass.Upload(mesh);
        var block = context.Engine.Block;
        block.Clear();
        block.SetFloat(TimeId, effect.Seconds);
        block.SetColor(CoreId, effect.Style.core);
        block.SetColor(FlameId, effect.Style.flame);
        block.SetColor(ShadowId, effect.Style.shadow);
        context.Engine.Bloom(context.Assets.Bloom(pass), mesh, pass.Material);
        if (!pass.BloomOnly) context.Engine.Draw(mesh, pass.Material, pass.Layer);
        block.Clear();
    }
}

internal abstract class TimeBurnEmitterBase : VfxEmitter
{
    // These ids match particleGroup in the scene and marker defs, independent of pass order.
    protected enum Group { Sparks, FrontSparks, Contrast, Wave, Trail, Body, ReturningBody, Blade, Incision }
    internal readonly TimeBurnMesh Glass = new();
    internal MingyuanTimeBurnVfxDef Style;
    internal float Seconds;
    protected float Altitude => AltitudeLayer.MoteOverhead.AltitudeFor();

    internal override bool Advance(float deltaSeconds, int nowTick, Map map)
    {
        // Positions are sampled from the cast timeline, including the paused frame.
        Count = 0;
        Glass.Clear();
        if (!base.Advance(deltaSeconds, nowTick, map)) return false;
        if (map != Find.CurrentMap || Style == null || !DebugViewSettings.drawThingsDynamic) return true;
        Prepare(map);
        SetVectorChannel("core", Style.core);
        SetVectorChannel("flame", Style.flame);
        SetVectorChannel("shadow", Style.shadow);
        SetEmitterChannel("seconds", Seconds);
        return true;
    }

    internal abstract void Prepare(Map map);
    protected static float Random(int seed, int index) => MingyuanTimeBurnGeometry.Random(seed, index);
    protected void Spark(Vector3 center, float size, float alpha, Vector3 direction = default, bool front = false)
    {
        if (alpha <= .001f || size <= .001f) return;
        int particle = Emit(center.WithY(Altitude), 0f, size, Color.white.WithAlpha(alpha),
            (int)(front ? Group.FrontSparks : Group.Sparks));
        if (particle >= 0 && direction.sqrMagnitude >= .01f)
            Particles[particle].RotationDegrees = -direction.AngleFlat();
    }

    protected void Hourglass(Vector3 center, float size, float cutAge, float charge, float alpha, int seed,
        float cutAngle = MingyuanTimeBurnGeometry.SecondaryCutAngle, float tilt = 0f, float squeeze = 1f)
    {
        center.y = Altitude - .01f;
        Vector3 cutAxis = new(Mathf.Sin(cutAngle), 0f, Mathf.Cos(cutAngle));
        Vector3 cutNormal = MingyuanTimeBurnGeometry.Across(cutAxis);
        Color color = new(1f, 1f, 1f, alpha * Alpha);
        if (cutAge < 0f)
        {
            Quaternion turn = Quaternion.AngleAxis(tilt, Vector3.up);
            Glass.Quad(center, turn * Vector3.right * (size * .5f / squeeze), turn * Vector3.forward * (size * .5f * squeeze),
                color, new Vector4(-1f, charge, cutAngle, 0f));
            return;
        }
        const float splitAt = 8f;
        if (cutAge < splitAt)
        {
            float split = Mathf.InverseLerp(2f, splitAt, cutAge);
            float separation = Mathf.SmoothStep(0f, .16f, split) * size;
            for (int side = -1; side <= 1; side += 2)
            {
                Quaternion turn = Quaternion.AngleAxis(side * 12f * split, Vector3.up);
                Glass.Quad(center + cutNormal * (side * separation),
                    turn * Vector3.right * size * .5f, turn * Vector3.forward * size * .5f, color,
                    new Vector4(cutAge, charge, cutAngle, side));
            }
        }
        else if (cutAge < 48f)
        {
            float age = (cutAge - splitAt) / (48f - splitAt);
            int columns = Style.fragmentColumns, rows = Style.fragmentRows;
            Vector2 seamNormal = new(cutNormal.x, cutNormal.z);
            Vector2 Corner(int x, int y)
            {
                int n = x + y * (columns + 1);
                return new Vector2((x + (x > 0 && x < columns ? (Random(seed, n + 601) - .5f) * .65f : 0f)) / columns,
                    (y + (y > 0 && y < rows ? (Random(seed, n + 701) - .5f) * .65f : 0f)) / rows);
            }
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                    for (int triangle = 0; triangle < 2; triangle++)
                    {
                        Vector2 a = Corner(x, y), c = Corner(x + 1, y + 1);
                        Vector2 b = triangle == 0 ? Corner(x, y + 1) : Corner(x + 1, y);
                        Vector2 mid = (a + b + c) / 3f - Vector2.one * .5f;
                        Vector3 local = new(mid.x, 0f, mid.y);
                        int index = (x + y * columns) * 2 + triangle;
                        float da = Vector2.Dot(a - Vector2.one * .5f, seamNormal);
                        float db = Vector2.Dot(b - Vector2.one * .5f, seamNormal);
                        float dc = Vector2.Dot(c - Vector2.one * .5f, seamNormal);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            if (Mathf.Max(da * side, Mathf.Max(db * side, dc * side)) <= 0f) continue;
                            // A facet crossing the incision keeps both clipped portions in their original halves.
                            float random = Random(seed, index * 2 + (side > 0 ? 1 : 0) + 210);
                            float flight = Mathf.Max(0f, age - random * .045f);
                            float burst = 1f - Mathf.Exp(-flight * 4f);
                            Quaternion initial = Quaternion.AngleAxis(side * 12f, Vector3.up);
                            Vector3 drift = cutNormal * side * (.16f + burst * (.10f + random * .24f))
                                + local * burst * .55f + cutAxis * (random - .5f) * burst * .4f
                                + Vector3.forward * (flight * (.16f + random * .16f) - flight * flight * .65f);
                            Quaternion rotation = Quaternion.AngleAxis(side * 12f + flight * (random - .5f) * 350f, Vector3.up);
                            float face = Mathf.Cos(flight * (3f + random * 6f));
                            Glass.Shard(center + (initial * local + drift) * size, rotation, size, a, b, c,
                                color, new Vector4(cutAge, charge, cutAngle, side), face);
                        }
                    }
        }
        if (cutAge < 30f)
        {
            float age = cutAge / 30f;
            for (int i = 0; i < 16; i++)
            {
                float random = Random(seed, i + 300);
                Vector3 direction = (cutNormal * (i % 2 == 0 ? 1f : -1f) + cutAxis * (random - .5f) * 1.5f).normalized;
                float distance = (1f - Mathf.Pow(1f - age, 3f)) * size * (.13f + random * .35f);
                Vector3 from = center + cutAxis * ((Random(seed, 350 + i) - .5f) * size * .52f);
                Spark(from + direction * distance, (.11f + random * .15f) * (1f - age),
                    (1f - age) * alpha, direction, front: true);
            }
        }
    }
}

internal sealed class MingyuanTimeBurnEmitter : TimeBurnEmitterBase
{
    private CompProperties_AbilityMingyuanTimeBurn timing;
    private int startedAt, seed, heldTick;
    private Vector3 origin, landing, center, returnPosition;
    private float aim;
    private int bladeFrame = -1;
    private Vector3 drawnBody;
    private BladePose drawnBlade;
    private int Snapshot, ReturnSnapshot;
    private int strip, stripSlot, uSlot;
    internal void TakeSnapshots(int snapshot, int returningSnapshot)
    {
        if (Snapshot > 0) GameComponent_MxVfxCaptures.Release(Snapshot);
        if (ReturnSnapshot > 0) GameComponent_MxVfxCaptures.Release(ReturnSnapshot);
        Snapshot = snapshot;
        ReturnSnapshot = returningSnapshot;
    }
    protected override void OnRelease()
    {
        if (Snapshot > 0) GameComponent_MxVfxCaptures.Release(Snapshot);
        if (ReturnSnapshot > 0) GameComponent_MxVfxCaptures.Release(ReturnSnapshot);
        Snapshot = ReturnSnapshot = 0;
        bladeFrame = -1;
        timing = null;
        Style = null;
        base.OnRelease();
    }

    internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
    {
        base.Reset(effect, anchor, version, nowTick, position);
        stripSlot = effect.RequireParticleFloatSlot("strip");
        uSlot = effect.RequireParticleFloatSlot("u");
    }

    private void Edge(Group group, Vector3 left, Vector3 right, float u, Color tint, bool link)
    {
        if (!link) strip++;
        int i = Emit((left + right) * .5f, 0f, 1f, tint, (int)group);
        if (i < 0) return;
        Particles[i].Side = (right - left) * .5f;
        SetChannel(i, stripSlot, strip);
        SetChannel(i, uSlot, u);
    }

    private void Contrast(Vector3 at, float radius, float alpha) =>
        Emit(at.WithY(AltitudeLayer.MoteLow.AltitudeFor()), 0f, radius, Color.white.WithAlpha(alpha), (int)Group.Contrast);

    private void Ring(Vector3 center, float radius, float alpha, int waveSeed, float progress = 0f, float mode = 2f)
    {
        SetVectorChannel("wave", new Vector4(mode, progress, waveSeed, 0f));
        Emit(center.WithY(AltitudeLayer.MoteLow.AltitudeFor()), 0f, radius, Color.white.WithAlpha(alpha), (int)Group.Wave);
    }

    private void Flash(Vector3 a, Vector3 b, float width, float alpha)
    {
        if (alpha <= .001f) return;
        Vector3 normal = new Vector3(-(b - a).z, 0f, (b - a).x).normalized;
        SetVectorChannel("blade", new Vector4(1f, 0f, seed % 997, 0f));
        for (int j = 0; j <= 12; j++)
        {
            float u = j / 12f;
            float taper = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(u * Mathf.PI)), .65f);
            Vector3 point = Vector3.Lerp(a, b, u).WithY(Altitude);
            Vector3 side = normal * (width * .5f * taper);
            Edge(Group.Blade, point - side, point + side, u, Color.white.WithAlpha(alpha), j > 0);
        }
    }

    private void FlowTrail(Vector3 a, Vector3 b, float width, float alpha, int trailSeed, float phase)
    {
        if (alpha <= .001f || width <= .001f || (b - a).sqrMagnitude < .0001f) return;
        Vector3 normal = new Vector3(-(b - a).z, 0f, (b - a).x).normalized;
        for (int j = 0; j <= 24; j++)
        {
            float u = j / 24f;
            float envelope = Mathf.Max(0f, Mathf.Sin(u * Mathf.PI));
            float curl = Mathf.Sin(u * 10f - phase * 14f + trailSeed % 13) * envelope;
            Vector3 point = (Vector3.Lerp(a, b, u) + normal * curl * width * .65f).WithY(Altitude);
            Vector3 side = normal * (width * .5f * Mathf.Pow(envelope, .75f) * (.45f + .55f * u));
            // Red selects the second trail's seed within the same Ribbon pass.
            Edge(Group.Trail, point - side, point + side, u,
                new Color(trailSeed - seed, 1f, 1f, alpha * (.25f + .75f * u)), j > 0);
        }
    }

    internal void PushBlade(Vector3 body, BladePose pose)
    { drawnBody = body; drawnBlade = pose; bladeFrame = Time.frameCount; }
    internal void Push(CompProperties_AbilityMingyuanTimeBurn props, int start, int randomSeed, Vector3 from, Vector3 to,
        Vector3 attackCenter, Vector3 returningTo, float facing, int chargingTick)
    {
        timing = props; Style = props.vfx; startedAt = start; seed = randomSeed; origin = from; landing = to;
        center = attackCenter; returnPosition = returningTo; aim = facing; heldTick = chargingTick;
    }

    internal override void Prepare(Map map)
    {
        strip = 0;
        var view = Find.CameraDriver.CurrentViewRect.ExpandedBy(Mathf.CeilToInt(
            Mathf.Max(Style.hourglassSize * 1.5f, timing.radius * Style.finisherReachFactor + Style.finisherWidth)));
        int minX = Mathf.FloorToInt(Mathf.Min(Mathf.Min(origin.x, center.x), returnPosition.x));
        int maxX = Mathf.CeilToInt(Mathf.Max(Mathf.Max(origin.x, center.x), returnPosition.x));
        int minZ = Mathf.FloorToInt(Mathf.Min(Mathf.Min(origin.z, center.z), returnPosition.z));
        int maxZ = Mathf.CeilToInt(Mathf.Max(Mathf.Max(origin.z, center.z), returnPosition.z));
        if (maxX < view.minX || minX > view.maxX || maxZ < view.minZ || minZ > view.maxZ) return;
        if (origin.ToIntVec3().Fogged(map) && center.ToIntVec3().Fogged(map) && returnPosition.ToIntVec3().Fogged(map)) return;
        float tick = heldTick >= 0 ? heldTick : Mathf.Clamp(VisualClock.TicksSince(startedAt), 0f, timing.EndAt);
        Seconds = tick / 60f;
        SetVectorChannel("trail", new Vector4(0f, 0f, seed % 997, 0f));
        SetEmitterChannel("seed", seed % 997);
        GameComponent_MxVfxCaptures.TryGetTexture(Snapshot, out RenderTexture outgoing);
        SetTextureChannel("outbound", outgoing);
        SetTextureChannel("returning", ReturnSnapshot > 0
            ? GameComponent_MxVfxCaptures.TryGetTexture(ReturnSnapshot, out RenderTexture back) ? back : null
            : outgoing);
        if (tick < timing.chargeTicks) Charge(tick);
        else if (tick < timing.PrepareAt + 9f) Dash(tick);
        if (tick >= timing.PrepareAt)
        {
            float age = tick - timing.CutAt;
            float form = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(
                timing.PrepareAt, timing.PrepareAt + timing.preparationTicks * .72f, tick));
            float tension = MingyuanTimeBurnGeometry.DrawBack(timing, tick)
                * (1f - Mathf.InverseLerp(timing.FinisherAt, timing.CutAt, tick));
            float shadow = .37f * form * (1f - Mathf.InverseLerp(1f, 18f, age));
            if (shadow > .001f) Contrast(center, timing.radius * 1.3f, shadow);
            if (age < 48f)
                Hourglass(center, Style.hourglassSize * Mathf.Lerp(.64f, 1f, form), age, form, .95f * form,
                    seed, MingyuanTimeBurnGeometry.CutAngle(aim), tilt: -9f * tension, squeeze: 1f - .11f * tension);
            if (tick < timing.RewindAt) Finisher(tick);
        }
        if (tick >= timing.RewindAt) Rewind(tick);
        DrawBladeFire(tick);
    }

    private void Charge(float tick)
    {
        float p = tick / timing.chargeTicks;
        float strength = p * p;
        BladePose pose = MingyuanTimeBurnGeometry.BladePose(timing, tick, aim);
        Vector3 bladeTip = origin + MingyuanTimeBurnGeometry.BodyOffset(timing, tick, aim)
            + pose.grip + pose.dir * (MingyuanTimeBurnGeometry.BladeFlameLength * p);
        Contrast(origin, 1.45f, strength * .2f);
        Ring(origin, Mathf.Lerp(1.25f, .42f, strength), .25f + .5f * strength, seed);
        for (int i = 0; i < Style.particleCount / 2; i++)
        {
            float random = Random(seed, i);
            float u = Mathf.Repeat(p * 1.4f + random, 1f);
            float a = i * 2.4f + u * 1.8f;
            Vector3 radial = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 point = Vector3.Lerp(origin + radial * 1.7f, bladeTip, u * u);
            Spark(point, .10f + strength * .10f, Mathf.Sin(u * Mathf.PI) * p, bladeTip - point);
        }
        if (p > .65f)
        {
            Ghost(origin + Vector3.right * .16f, .28f * Mathf.Sin((p - .65f) / .35f * Mathf.PI), 1f, seed);
            Ghost(origin - Vector3.right * .16f, .24f * strength, 1f, seed + 1);
        }
    }

    private void Dash(float tick)
    {
        float p = Mathf.Clamp01((tick - timing.chargeTicks) / timing.dashTicks);
        Vector3 head = MingyuanTimeBurnGeometry.DashPosition(timing, origin, landing, tick, aim);
        float tail = Mathf.Clamp01((tick - timing.PrepareAt) / 9f);
        Vector3 rear = Vector3.Lerp(MingyuanTimeBurnGeometry.DashPosition(timing, origin, landing,
            tick - timing.dashTicks * .55f, aim), head, tail * tail);
        FlowTrail(rear, head, .88f * (1f - tail), .9f * (1f - tail), seed, p + tail);
        Vector3 perpendicular = new Vector3(-(landing - origin).z, 0f, (landing - origin).x).normalized;
        FlowTrail(rear + perpendicular * .28f, head, .20f, .55f * (1f - tail), seed + 1, p + tail + .4f);
        for (int i = 0; i < 6; i++)
        {
            float at = (i + .5f) / 6f;
            float age = (tick - timing.chargeTicks - at * timing.dashTicks) / 12f;
            if (age >= 0f && age < 1f)
                Ghost(MingyuanTimeBurnGeometry.DashPosition(timing, origin, landing,
                    timing.chargeTicks + at * timing.dashTicks, aim), .55f * (1f - age), 1f, seed + i);
        }
        if (p < 1f) Ring(origin, .4f + p * 1.3f, (1f - p) * .8f, seed, p);
        else Ring(center, Mathf.Lerp(2f, .45f, tail), .8f * (1f - tail), seed + 1);
    }

    private void Finisher(float tick)
    {
        float cutAngle = MingyuanTimeBurnGeometry.CutAngle(aim);
        Vector3 axis = new(Mathf.Sin(cutAngle), 0f, Mathf.Cos(cutAngle));
        Vector3 normal = MingyuanTimeBurnGeometry.Across(axis);
        BladePose poised = MingyuanTimeBurnGeometry.BladePose(timing, timing.FinisherAt, aim);
        Vector3 start = landing + MingyuanTimeBurnGeometry.BodyOffset(timing, timing.FinisherAt, aim)
            + poised.grip + poised.dir * MingyuanTimeBurnGeometry.BladeFlameLength;

        if (tick < timing.FinisherAt)
        {
            float windup = MingyuanTimeBurnGeometry.DrawBack(timing, tick);
            BladePose current = MingyuanTimeBurnGeometry.BladePose(timing, tick, aim);
            Vector3 tip = landing + MingyuanTimeBurnGeometry.BodyOffset(timing, tick, aim)
                + current.grip + current.dir * MingyuanTimeBurnGeometry.BladeFlameLength;
            for (int i = 0; i < 12; i++)
            {
                float phase = (tick - timing.PrepareAt - i * .65f) / Mathf.Max(1f, timing.preparationTicks * .55f);
                if (phase <= 0f || phase >= 1f) continue;
                float side = i % 2 == 0 ? 1f : -1f;
                Vector3 from = center + axis * ((Random(seed, i + 800) - .5f) * 2.8f);
                Vector3 position = Vector3.Lerp(from, tip, phase * phase)
                    + normal * (side * Mathf.Sin(phase * Mathf.PI) * .55f);
                Spark(position, .14f, Mathf.Sin(phase * Mathf.PI) * (.25f + .6f * windup), tip - position);
            }
            float glint = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(timing.FinisherAt - 4, timing.FinisherAt, tick));
            Spark(tip, .40f * glint, glint, current.dir, front: true);
            return;
        }

        float age = tick - timing.CutAt;
        float head = MingyuanTimeBurnGeometry.FinisherTravel(timing, tick);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 21f, age));
        float tail = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 19f, age));
        if (head - tail > .003f && fade > 0f)
            DrawFinisherSweep(start, axis, normal, head, tail, age, fade);
        if (age < 0f) return;

        float cutGlow = 1f - Mathf.SmoothStep(0f, 1f, age / 12f);
        if (cutGlow > 0f)
        {
            SetVectorChannel("incision", new Vector4(7f, age, seed % 997, 0f));
            Vector3 mid = center.WithY(Altitude);
            Vector3 reachAlong = axis * (Style.hourglassSize * .49f);
            Vector3 across = normal * .46f;
            Color tint = Color.white.WithAlpha(cutGlow);
            Edge(Group.Incision, mid - reachAlong - across, mid - reachAlong + across, 0f, tint, false);
            Edge(Group.Incision, mid + reachAlong - across, mid + reachAlong + across, 1f, tint, true);
        }
        if (age >= 20f) return;

        float recoil = age / 20f;
        float expand = 1f - Mathf.Pow(1f - recoil, 3f);
        float reach = Mathf.Lerp(.4f, timing.radius, expand) / .90f;
        Ring(center, reach, .72f * (1f - recoil), seed % 997, recoil, 8f);
    }

    private void DrawFinisherSweep(Vector3 start, Vector3 axis, Vector3 normal, float head, float tail, float age, float opacity)
    {
        float reach = timing.radius * Style.finisherReachFactor;
        Vector3 approach = center - axis * ((center - start).magnitude * .56f);
        Vector3 Point(float u)
        {
            if (u <= .5f)
            {
                float t = u * 2f;
                return Vector3.Lerp(Vector3.Lerp(start, approach, t), Vector3.Lerp(approach, center, t), t);
            }
            float through = u * 2f - 1f;
            return center + reach * (axis * through + normal * (.60f * through * through));
        }

        float release = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(timing.FinisherAt - timing.CutAt, 8f, age));
        float width = Style.finisherWidth * Mathf.Lerp(.55f, 1f, release);
        SetVectorChannel("blade", new Vector4(4f, Mathf.Clamp01(age / 21f), seed % 997, head));
        for (int layer = 0; layer < 2; layer++)
        {
            bool wake = layer == 0;
            float end = wake ? Mathf.Max(tail, head - .11f) : head;
            if (end - tail <= .003f) continue;
            for (int j = 0; j <= 38; j++)
            {
                float strip = j / 38f;
                float u = Mathf.Lerp(tail, end, strip);
                Vector3 point = Point(u).WithY(Altitude);
                Vector3 tangent = (Point(u + .002f) - Point(u)).normalized;
                Vector3 across = MingyuanTimeBurnGeometry.Across(tangent);
                float taper = Mathf.Pow(Mathf.Clamp01(1f - strip), .49f) * Mathf.SmoothStep(0f, 1f, strip * 4f);
                float thickness = width * taper * (wake ? 1.24f : 1f) * Mathf.Lerp(.42f, 1f, u);
                float alpha = opacity * Mathf.SmoothStep(0f, 1f, strip * 6f) * (wake ? .46f : 1f);
                // The sharp edge stays on the path. The wider flame trails inside the swing.
                Edge(Group.Blade, point - across * thickness * .10f, point + across * thickness,
                    u, new Color(wake ? 1f : 0f, 1f, 1f, alpha), j > 0);
            }
        }
    }

    private void DrawBladeFire(float tick)
    {
        BladePose pose = MingyuanTimeBurnGeometry.BladePose(timing, tick, aim);
        Vector3 body = tick < timing.chargeTicks ? origin : tick < timing.PrepareAt
            ? MingyuanTimeBurnGeometry.DashPosition(timing, origin, landing, tick, aim) : landing;
        body += MingyuanTimeBurnGeometry.BodyOffset(timing, tick, aim);
        float returning = Mathf.Clamp01((tick - timing.RewindAt) / timing.rewindTicks);
        if (tick >= timing.RewindAt)
            body = Vector3.Lerp(landing, returnPosition, MingyuanTimeBurnGeometry.RewindProgress(returning));
        if (bladeFrame == Time.frameCount) { pose = drawnBlade; body = drawnBody; }
        float cooling = 1f - Mathf.SmoothStep(0f, 1f, returning / .8f);
        float reveal = Mathf.Clamp01(tick / timing.chargeTicks) * cooling;
        Vector3 grip = body + pose.grip;
        Vector3 tip = grip + pose.dir * (MingyuanTimeBurnGeometry.BladeFlameLength * reveal);
        FlowTrail(grip, tip, .38f * cooling, (.40f + .55f * reveal) * cooling, seed, tick / 24f);
        if (tick > timing.chargeTicks - 4 && tick < timing.chargeTicks + 2)
        {
            float flash = 1f - Mathf.Abs(tick - timing.chargeTicks + 1f) / 3f;
            Flash(tip - pose.edge * .65f, tip + pose.edge * .65f, .18f, flash);
        }
    }

    private void Ghost(Vector3 position, float alpha, float remaining, int randomSeed, bool returning = false)
    {
        if (Snapshot <= 0 || alpha <= 0f) return;
        // Per-echo coverage and noise offset accompany the texture bound by the Sprite pass.
        Emit(position.WithY(Altitude - .02f), 0f, 1f,
            new Color(remaining, (randomSeed - seed) / 6f, 1f, alpha),
            (int)(returning ? Group.ReturningBody : Group.Body));
    }

    private void Rewind(float tick)
    {
        float p = Mathf.Clamp01((tick - timing.RewindAt) / timing.rewindTicks);
        float progress = MingyuanTimeBurnGeometry.RewindProgress(p);
        Vector3 head = Vector3.Lerp(landing, returnPosition, progress);
        Vector3 direction = (returnPosition - landing).normalized;
        float energy = Mathf.Sin(p * Mathf.PI);
        // Follow the same route as the visible pawn. Echoes trail its current position, never jump ahead.
        for (int i = 1; i <= 6; i++)
        {
            float sample = Mathf.Max(0f, p - i * .045f);
            float at = MingyuanTimeBurnGeometry.RewindProgress(sample);
            float facing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, .75f, sample));
            Vector3 position = Vector3.Lerp(landing, returnPosition, at);
            float alpha = energy * (.58f - i * .065f);
            Ghost(position, alpha * (1f - facing), 1f - i * .07f, seed + i);
            Ghost(position, alpha * facing, 1f - i * .07f, seed + i, returning: true);
        }
        Vector3 tail = Vector3.Lerp(landing, returnPosition, MingyuanTimeBurnGeometry.RewindProgress(Mathf.Max(0f, p - .2f)));
        FlowTrail(tail, head, .46f * energy, .75f * energy, seed, 1f - p);
        Ring(returnPosition, Mathf.Lerp(1.5f, .35f, progress), .7f * energy, seed);
        for (int i = 0; i < Style.particleCount; i++)
        {
            float random = Random(seed, i + 400);
            float a = random * Mathf.PI * 2f;
            float at = MingyuanTimeBurnGeometry.RewindProgress(Mathf.Clamp01(p + (random - .5f) * .18f));
            Vector3 radial = new(Mathf.Cos(a - at * 3.2f), 0f, Mathf.Sin(a - at * 3.2f));
            Vector3 position = Vector3.Lerp(landing, returnPosition, at) + radial * Mathf.Lerp(1.1f, .12f, at);
            Spark(position, .12f + random * .14f, energy * .8f, direction - radial * .4f);
        }
    }
}

public sealed class HediffCompProperties_MingyuanTimeBurnVisual : HediffCompProperties
{
    public HediffCompProperties_MingyuanTimeBurnVisual() => compClass = typeof(HediffComp_MingyuanTimeBurnVisual);
}

public sealed class HediffComp_MingyuanTimeBurnVisual : HediffComp
{
    private int cutAt = -1, seed, visualStart = -1;
    private bool primary;
    private VfxEmitterHandle visual;
    internal void Cut(int tick, int randomSeed, bool main)
    {
        cutAt = tick;
        seed = randomSeed;
        primary = main;
        Maintain();
    }
    public override void CompPostTick(ref float severityAdjustment) { base.CompPostTick(ref severityAdjustment); Maintain(); }
    public override void Notify_Spawned()
    {
        base.Notify_Spawned();
        LongEventHandler.ExecuteWhenFinished(() =>
        {
            if (Pawn?.health?.hediffSet?.hediffs.Contains(parent) == true) Maintain();
        });
    }

    private void Maintain()
    {
        if (Pawn is not { Spawned: true, Dead: false }) { visual.Host?.Destroy(visual); visual = default; return; }
        if (visualStart < 0) visualStart = Find.TickManager.TicksGame;
        var style = MingyuanTimeBurnVisualDefOf.MX_Mingyuan_TimeBurnVfx;
        var host = Pawn.Map.GetComponent<MapComponent_VfxEmitterHost>();
        if (visual.Host != host || !host.TryGetEmitter(visual, out MingyuanTimeBurnMarkerEmitter emitter))
        {
            visual.Host?.Destroy(visual);
            visual = host.Spawn(style.marker, VfxAnchor.Follow(Pawn));
            if (!host.TryGetEmitter(visual, out emitter)) return;
        }
        host.Maintain(visual);
        emitter.Push(style, visualStart, cutAt, primary, seed == 0 ? Pawn.thingIDNumber : seed);
    }
    public override void CompPostPostRemoved() { visual.Host?.Destroy(visual); visual = default; base.CompPostPostRemoved(); }
    public override void CompExposeData()
    {
        base.CompExposeData();
        Scribe_Values.Look(ref cutAt, "timeBurnVisualCut", -1);
        Scribe_Values.Look(ref seed, "timeBurnVisualSeed");
        Scribe_Values.Look(ref primary, "timeBurnVisualPrimary");
        Scribe_Values.Look(ref visualStart, "timeBurnVisualStart", -1);
    }
}

internal sealed class MingyuanTimeBurnMarkerEmitter : TimeBurnEmitterBase
{
    private int visualStart, cutAt, seed;
    private bool primary;
    internal void Push(MingyuanTimeBurnVfxDef style, int start, int cut, bool main, int randomSeed)
    { Style = style; visualStart = start; cutAt = cut; primary = main; seed = randomSeed; }
    internal override void Prepare(Map map)
    {
        if (Position.ToIntVec3().Fogged(map)
            || !Find.CameraDriver.CurrentViewRect.ExpandedBy(3).Contains(Position.ToIntVec3())) return;
        float age = cutAt >= 0 ? Mathf.Max(0f, VisualClock.TicksSince(cutAt)) : -1f;
        Seconds = VisualClock.TicksSince(visualStart) / 60f;
        if (age >= 0 && age < 90f)
        {
            // Main glass belongs to the cast; secondary marks fracture at their own smaller scale.
            if (!primary) Hourglass(Position, Style.markerSize * .7f, age, 1f, .55f, seed);
            for (int i = 0; i < 3; i++)
                Spark(Position + Vector3.forward * (.18f + i * .12f), .06f,
                    .35f * Mathf.Sin(Mathf.Clamp01(age / 90f) * Mathf.PI));
            return;
        }
        float alpha = age < 0 ? 1f : Mathf.SmoothStep(0f, 1f, (age - 90f) / 35f);
        Hourglass(Position, Style.markerSize, -1f, .25f, alpha * .6f, seed);
    }
}
