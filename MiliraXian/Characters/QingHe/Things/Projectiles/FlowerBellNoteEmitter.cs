using System.Collections.Generic;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things.Projectiles
{
    /// <summary>Season colour of a note, on each Flower Bell projectile def.</summary>
    public class FlowerBellNoteExtension : DefModExtension
    {
        public Color color = new(0.95f, 0.92f, 0.95f, 1f);
    }

    /// <summary>
    /// Visual emitter for one flying Flower Bell note: two mirrored sound-print ribbons,
    /// the bell sprite and its season-tinted bloom halo, petals shed along the path and on impact,
    /// plus launch and impact flashes.
    ///
    /// Receives positions and impact notifications pushed from <see cref="Projectile_FlowerBell"/>;
    /// keeps no reference to the projectile and stays alive after impact until trails, petals and
    /// flashes finish naturally.
    /// </summary>
    internal sealed class FlowerBellNoteEmitter : VfxEmitter
    {
        private const int GroupTrails = 0;
        private const int GroupPetals = 1;
        private const int GroupBell = 2;
        private const int GroupBellBloom = 3;
        private const int GroupFlashes = 4;

        private const float FilLife = 0.5f;
        private const float FilAmp = 0.13f;
        private const float FilWavelength = 2f;
        private const float FilOpen = 0.06f;
        private const float FilWidth = 0.06f;
        private const float FilGain = 0.5f;
        private const int FilSubdivisions = 4;
        private const float PetalEvery = 0.06f;
        private const float PetalChance = 0.3f;
        private const float WaveSaturation = 1.8f;
        private const float FlashRise = 0.03f;
        private const float FlashHold = 0.06f;
        private const float FlashFall = 0.33f;
        private const float AlphaScale = 4f;
        private const float PreviewPixelsPerCell = 60f;
        private const int PetalAtlasFrames = 64;

        private static readonly Color White = new(1f, 0.95f, 0.98f, 1f);

        private struct Petal
        {
            public float t0;
            public Vector3 pos;
            public Vector3 vel;
            public float life;
            public float size;
            public float angle;
            public float spin;
            public float frame0;
            /// <summary>Phase of sideways sway; negative for impact burst (no sway).</summary>
            public float sway;
            public float drag;
            public float fall;
        }

        private readonly List<Vector3> points = new();
        private readonly List<int> ticks = new();
        private readonly List<float> dist = new();
        private readonly List<Petal> petals = new();

        private readonly List<Vector3> samplePos = new();
        private readonly List<Vector3> sampleDir = new();
        private readonly List<float> sampleDist = new();
        private readonly List<float> sampleTime = new();

        private int uSlot = -1;
        private int ribbonIdSlot = -1;
        private int frameSlot = -1;

        private Color color;
        private int seed;
        private float phase;
        private int startTick;
        private Vector3 launchDir;
        private int petalSlot;
        private int impactTick;
        private Vector3 impactAt;
        private bool ended;
        private bool configured;

        private bool Flying => impactTick < 0 && !ended;

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);
            uSlot = effect.RequireParticleFloatSlot("u");
            ribbonIdSlot = effect.RequireParticleFloatSlot("ribbonId");
            frameSlot = effect.RequireParticleFloatSlot("frame");

            points.Clear();
            ticks.Clear();
            dist.Clear();
            petals.Clear();
            color = new Color(0.95f, 0.92f, 0.95f, 1f);
            seed = 0;
            phase = 0f;
            startTick = nowTick;
            launchDir = Vector3.forward;
            petalSlot = 0;
            impactTick = -1;
            impactAt = Vector3.zero;
            ended = false;
            configured = false;
        }

        internal void Configure(Color noteColor, int noteSeed, int nowTick, Vector3 initialDir, Vector3 initialPos)
        {
            color = noteColor;
            seed = noteSeed;
            startTick = nowTick;
            launchDir = initialDir.sqrMagnitude > 1e-6f ? initialDir.normalized : Vector3.forward;
            Rand.PushState(seed);
            phase = Rand.Range(0f, Mathf.PI * 2f);
            Rand.PopState();
            configured = true;

            AddPoint(initialPos, nowTick);
            RebuildParticles(VisualClock.Ticks);
        }

        internal void AddPoint(Vector3 pos, int tick)
        {
            pos.y = 0f;
            if (ticks.Count > 0 && tick <= ticks[ticks.Count - 1])
            {
                points[points.Count - 1] = pos;
                return;
            }
            dist.Add(points.Count == 0 ? 0f : dist[dist.Count - 1] + (pos - points[points.Count - 1]).magnitude);
            points.Add(pos);
            ticks.Add(tick);
            EmitPathPetals(pos, tick);
            PruneOldPoints(tick);
        }

        internal void OnImpact(Vector3 at, int tick)
        {
            if (impactTick >= 0)
            {
                return;
            }
            at.y = 0f;
            AddPoint(at, tick);
            impactTick = tick;
            impactAt = at;

            const int burstCount = 6;
            float s = (tick - startTick) / 60f;
            for (int k = 0; k < burstCount; k++)
            {
                Rand.PushState(Gen.HashCombineInt(seed, 0x6b1 + k));
                float a = 2f * Mathf.PI * (k + Rand.Range(-0.3f, 0.3f)) / burstCount;
                float v = Rand.Range(1.8f, 3f);
                petals.Add(new Petal
                {
                    t0 = s,
                    pos = at,
                    vel = new Vector3(Mathf.Cos(a) * v, 0f, Mathf.Sin(a) * v * 0.55f),
                    life = Rand.Range(0.6f, 0.9f),
                    size = Rand.Range(0.20f, 0.26f),
                    angle = Rand.Range(0f, 360f),
                    spin = Rand.Range(-400f, 400f),
                    frame0 = Rand.Range(0f, PetalAtlasFrames),
                    sway = -1f,
                    drag = 4f,
                    fall = 0.4f,
                });
                Rand.PopState();
            }
        }

        internal void EndFlight()
        {
            if (impactTick < 0)
            {
                ended = true;
            }
        }

        internal override bool Advance(float deltaSeconds, int nowTick, Map map)
        {
            if (!base.Advance(deltaSeconds, nowTick, map))
            {
                return false;
            }
            if (!configured)
            {
                return true;
            }

            float vt = VisualClock.Ticks;
            float t = (vt - startTick) / 60f;
            if (!Flying && t > EndSeconds())
            {
                return false;
            }

            RebuildParticles(vt);
            return true;
        }

        private void RebuildParticles(float vt)
        {
            Count = 0;
            if (points.Count == 0)
            {
                return;
            }
            float t = (vt - startTick) / 60f;
            BuildStrands(vt, t);
            BuildBell(vt);
            BuildPetals(t);
            BuildFlashes(vt, t);
        }

        private Vector3 HeadingAt(int i)
        {
            if (points.Count >= 2)
            {
                int a = Mathf.Clamp(i - 1, 0, points.Count - 2);
                Vector3 d = points[a + 1] - points[a];
                if (d.sqrMagnitude > 1e-8f)
                {
                    return d.normalized;
                }
            }
            return launchDir;
        }

        private Vector3 HeadAt(float vt, out Vector3 heading)
        {
            int last = points.Count - 1;
            heading = launchDir;
            if (last >= 1)
            {
                Vector3 d = points[last] - points[last - 1];
                if (d.sqrMagnitude > 1e-8f)
                {
                    heading = d.normalized;
                }
                int t1 = ticks[last];
                int t0 = ticks[last - 1];
                if (vt < t1)
                {
                    float f = Mathf.Clamp01((vt - t0) / Mathf.Max(1, t1 - t0));
                    return Vector3.Lerp(points[last - 1], points[last], f);
                }
            }
            return points[last];
        }

        private void EmitPathPetals(Vector3 p, int tick)
        {
            float s = (tick - startTick) / 60f;
            Vector3 h = HeadingAt(points.Count - 1);
            while (petalSlot * PetalEvery <= s)
            {
                Rand.PushState(Gen.HashCombineInt(seed, petalSlot));
                if (Rand.Value < PetalChance)
                {
                    float side = Rand.Range(-1f, 1f);
                    petals.Add(new Petal
                    {
                        t0 = petalSlot * PetalEvery,
                        pos = p,
                        vel = new Vector3(-h.x * 0.4f - h.z * side * 0.9f, 0f, -h.z * 0.4f + h.x * side * 0.9f),
                        life = Rand.Range(0.9f, 1.4f),
                        size = Rand.Range(0.20f, 0.26f),
                        angle = Rand.Range(0f, 360f),
                        spin = Rand.Range(-200f, 200f),
                        frame0 = Rand.Range(0f, PetalAtlasFrames),
                        sway = Rand.Range(0f, Mathf.PI * 2f),
                        drag = 3f,
                        fall = 0.35f,
                    });
                }
                Rand.PopState();
                petalSlot++;
            }
        }

        private void PruneOldPoints(int tick)
        {
            int cutoff = tick - Mathf.CeilToInt((FilLife + 0.15f) * 60f);
            int drop = 0;
            while (points.Count - drop > 2 && ticks[drop + 1] < cutoff)
            {
                drop++;
            }
            if (drop > 0)
            {
                points.RemoveRange(0, drop);
                ticks.RemoveRange(0, drop);
                dist.RemoveRange(0, drop);
            }
        }

        private float EndSeconds()
        {
            float end = ticks.Count > 0 ? (ticks[ticks.Count - 1] - startTick) / 60f + FilLife : 0f;
            for (int i = 0; i < petals.Count; i++)
            {
                end = Mathf.Max(end, petals[i].t0 + petals[i].life);
            }
            if (impactTick >= 0)
            {
                end = Mathf.Max(end, (impactTick - startTick) / 60f + FlashRise + FlashHold + FlashFall);
            }
            return end;
        }

        private void BuildStrands(float vt, float t)
        {
            samplePos.Clear();
            sampleDir.Clear();
            sampleDist.Clear();
            sampleTime.Clear();

            int count = 0;
            for (int i = 0; i < points.Count && ticks[i] <= vt; i++)
            {
                count = i + 1;
            }
            Vector3 head = Vector3.zero;
            float headDist = 0f;
            float headTime = 0f;
            bool hasHead = false;
            if (Flying && count >= 1 && count < points.Count)
            {
                head = HeadAt(vt, out _);
                headDist = dist[count - 1] + (head - points[count - 1]).magnitude;
                headTime = t;
                hasHead = true;
            }
            int total = count + (hasHead ? 1 : 0);
            for (int i = 0; i + 1 < total; i++)
            {
                Vector3 a = points[i];
                Vector3 b = i + 1 < count ? points[i + 1] : head;
                float da = dist[i];
                float db = i + 1 < count ? dist[i + 1] : headDist;
                float ta = (ticks[i] - startTick) / 60f;
                float tb = i + 1 < count ? (ticks[i + 1] - startTick) / 60f : headTime;
                Vector3 dir = b - a;
                dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : launchDir;
                int sub = i + 1 == total - 1 ? FilSubdivisions + 1 : FilSubdivisions;
                for (int s = 0; s < sub; s++)
                {
                    float f = s / (float)FilSubdivisions;
                    samplePos.Add(Vector3.Lerp(a, b, f));
                    sampleDir.Add(dir);
                    sampleDist.Add(Mathf.Lerp(da, db, f));
                    sampleTime.Add(Mathf.Lerp(ta, tb, f));
                }
            }
            if (samplePos.Count < 2)
            {
                return;
            }

            int nextRibbonId = 0;
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                bool inRun = false;
                int runId = nextRibbonId++;
                for (int i = 0; i < samplePos.Count; i++)
                {
                    float age = t - sampleTime[i];
                    if (age < 0f || age >= FilLife)
                    {
                        if (inRun)
                        {
                            runId = nextRibbonId++;
                            inRun = false;
                        }
                        continue;
                    }
                    float amp = FilAmp * Mathf.Clamp01(age / FilOpen) * Mathf.Clamp01(1f - age / FilLife);
                    float af = Mathf.Pow(Mathf.Clamp01(1f - age / FilLife), 1.2f);
                    Vector3 d = sampleDir[i];
                    Vector3 normal = new(-d.z, 0f, d.x);
                    float off = sgn * amp * Mathf.Sin(2f * Mathf.PI * sampleDist[i] / FilWavelength + phase);
                    Vector3 p = samplePos[i] + normal * off;
                    int idx = Emit(p, 0f, 1f, WithIntensity(color, af * FilGain), GroupTrails);
                    if (idx >= 0)
                    {
                        Particles[idx].Side = normal * (FilWidth * 0.5f);
                        SetChannel(idx, uSlot, 0.5f);
                        SetChannel(idx, ribbonIdSlot, runId);
                        inRun = true;
                    }
                }
            }
        }

        private void BuildBell(float vt)
        {
            if (!Flying)
            {
                return;
            }
            Vector3 p = HeadAt(vt, out Vector3 h);
            float angle = Mathf.Atan2(-h.x, h.z) * Mathf.Rad2Deg;

            int spriteIdx = Emit(p, 0f, 1f, Mix(White, color, 0.18f), GroupBell);
            if (spriteIdx >= 0)
            {
                Particles[spriteIdx].RotationDegrees = angle;
            }

            int bloomIdx = Emit(p, 0f, 1f, Mix(White, Saturate(color, WaveSaturation), 0.7f), GroupBellBloom);
            if (bloomIdx >= 0)
            {
                Particles[bloomIdx].RotationDegrees = angle;
            }
        }

        private void BuildPetals(float t)
        {
            Color tint = Mix(Color.white, color, 0.3f);
            for (int i = 0; i < petals.Count; i++)
            {
                Petal p = petals[i];
                float a = t - p.t0;
                if (a < 0f || a > p.life)
                {
                    continue;
                }
                float drag = (1f - Mathf.Exp(-p.drag * a)) / p.drag;
                Vector3 pos = p.pos + p.vel * drag;
                pos.z -= p.fall * a;
                if (p.sway >= 0f)
                {
                    pos.x += 0.12f * Mathf.Sin(p.sway + 2f * a);
                }
                float x = a / p.life;
                float alpha = p.sway >= 0f
                    ? Mathf.Min(1f, a / 0.06f) * Mathf.Pow(1f - x, 1.2f)
                    : Mathf.Pow(1f - x, 1.2f);
                int frame = Mathf.FloorToInt(p.frame0 + (PetalAtlasFrames - 1) * x);
                frame = ((frame % PetalAtlasFrames) + PetalAtlasFrames) % PetalAtlasFrames;

                int idx = Emit(pos, 0f, p.size, new Color(tint.r, tint.g, tint.b, alpha), GroupPetals);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = p.angle + p.spin * a;
                    SetChannel(idx, frameSlot, frame);
                }
            }
        }

        private void BuildFlashes(float vt, float t)
        {
            if (t >= 0f && t < 0.08f && points.Count > 0)
            {
                float a = Mathf.Exp(-t / 0.03f) * 0.8f;
                EmitFlash(points[0], 4f / PreviewPixelsPerCell, 40f * a, color);
            }
            if (impactTick < 0)
            {
                return;
            }
            float age = (vt - impactTick) / 60f;
            float total = FlashRise + FlashHold + FlashFall;
            if (age < 0f || age >= total)
            {
                return;
            }
            float fl = age < FlashRise ? age / FlashRise
                : age < FlashRise + FlashHold ? 1f
                : Mathf.Pow(1f - (age - FlashRise - FlashHold) / FlashFall, 2f);
            float grow = 1f + 0.6f * Mathf.Min(1f, age / total);
            EmitFlash(impactAt, 0.20f * grow, fl * 110f, White);
            EmitFlash(impactAt, 0.45f * grow, fl * 140f, color);
        }

        private void EmitFlash(Vector3 at, float sigma, float amp, Color c)
        {
            float sigmaPx = sigma * PreviewPixelsPerCell;
            float peak = amp / (2f * Mathf.PI * sigmaPx * sigmaPx);
            if (peak < 0.002f)
            {
                return;
            }
            Emit(at, 0f, sigma * 4f, WithIntensity(c, peak), GroupFlashes);
        }

        private static Color Saturate(Color c, float k)
        {
            float g = (c.r + c.g + c.b) / 3f;
            return new Color(
                Mathf.Clamp(g + (c.r - g) * k, 0f, 1.5f),
                Mathf.Clamp(g + (c.g - g) * k, 0f, 1.5f),
                Mathf.Clamp(g + (c.b - g) * k, 0f, 1.5f),
                1f);
        }

        private static Color Mix(Color a, Color b, float t) =>
            new(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, 1f);

        private static Color WithIntensity(Color c, float intensity) =>
            new(c.r, c.g, c.b, Mathf.Clamp01(intensity / AlphaScale));
    }
}
