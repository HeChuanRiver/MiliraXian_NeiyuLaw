using MiliraXian.Characters.Common.Vfx.Emitter;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Vfx
{
    /// <summary>
    /// On-pawn blessing visual for <c>MX_QH_SpringFlowHealing</c>:
    /// a breathing 5-petal spring-water halo at the pawn's feet, clearly visible spiraling sakura
    /// petals, rising luminous spring dew beads, and a bright uplifting blessing glow.
    /// </summary>
    internal sealed class SpringFlowHediffEmitter : VfxEmitter
    {
        private const int PetalCount = 6;
        private const int DropletCount = 5;
        private const int SparkleCount = 6;

        private const int GroupPetals = 0;
        private const int GroupDroplets = 1;
        private const int GroupGlows = 2;

        private static readonly Color PetalPink = new(1.00f, 0.68f, 0.86f, 1f);
        private static readonly Color PetalCream = new(1.00f, 0.96f, 0.98f, 1f);
        private static readonly Color DewAqua = new(0.66f, 0.98f, 0.94f, 1f);
        private static readonly Color DewBlush = new(1.00f, 0.84f, 0.93f, 1f);
        private static readonly Color AuraGlow = new(1.00f, 0.68f, 0.84f, 1f);
        private static readonly Color SparklePink = new(1.00f, 0.78f, 0.92f, 1f);
        private static readonly Color SparkleAqua = new(0.62f, 1.00f, 0.90f, 1f);

        private struct PetalSeed
        {
            public float angle0;
            public float orbitRate;
            public float radius;
            public float phase;
            public float speed;
            public float size;
            public float spin;
            public int frame0;
            public float tintU;
        }

        private struct DropletSeed
        {
            public float xBase;
            public float phase;
            public float speed;
            public float swayAmp;
            public float swayFreq;
            public float size;
            public float tintU;
        }

        private struct SparkleSeed
        {
            public float angle0;
            public float radius;
            public float phase;
            public float speed;
            public float size;
            public bool isPink;
        }

        private readonly PetalSeed[] petalSeeds = new PetalSeed[PetalCount];
        private readonly DropletSeed[] dropletSeeds = new DropletSeed[DropletCount];
        private readonly SparkleSeed[] sparkleSeeds = new SparkleSeed[SparkleCount];

        private int stateSlot = -1;
        private int frameSlot = -1;
        private float seedPhase;

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);

            stateSlot = effect.RequireVectorSlot("hediffState");
            frameSlot = effect.RequireParticleFloatSlot("frame");

            uint state = anchor.Pawn != null
                ? (uint)(anchor.Pawn.thingIDNumber * 2654435761u + 911u)
                : 419283u;
            seedPhase = (state % 997u) * 0.01f;
            BuildSeeds(state);
            WriteVisuals(0f, anchor.Pawn != null && anchor.Pawn.IsHiddenFromPlayer());
        }

        internal override bool Advance(float deltaSeconds, int nowTick, Map map)
        {
            if (!base.Advance(deltaSeconds, nowTick, map))
            {
                return false;
            }
            bool hidden = Anchor.Pawn != null && Anchor.Pawn.IsHiddenFromPlayer();
            WriteVisuals(AgeSeconds, hidden);
            return true;
        }

        private void BuildSeeds(uint state)
        {
            for (int i = 0; i < PetalCount; i++)
            {
                petalSeeds[i] = new PetalSeed
                {
                    angle0 = (i / (float)PetalCount) * Mathf.PI * 2f + NextRand(ref state) * 0.45f,
                    orbitRate = Mathf.Lerp(0.32f, 0.55f, NextRand(ref state)) * (i % 2 == 0 ? 1f : -1f),
                    radius = Mathf.Lerp(0.36f, 0.56f, NextRand(ref state)),
                    phase = NextRand(ref state),
                    speed = Mathf.Lerp(0.17f, 0.27f, NextRand(ref state)),
                    size = Mathf.Lerp(0.15f, 0.23f, NextRand(ref state)),
                    spin = Mathf.Lerp(-48f, 48f, NextRand(ref state)),
                    frame0 = (int)(NextRand(ref state) * 64f) % 64,
                    tintU = NextRand(ref state),
                };
            }

            for (int i = 0; i < DropletCount; i++)
            {
                float side = (i % 2 == 0 ? 1f : -1f);
                dropletSeeds[i] = new DropletSeed
                {
                    xBase = side * Mathf.Lerp(0.24f, 0.50f, NextRand(ref state)),
                    phase = (i / (float)DropletCount) + NextRand(ref state) * 0.14f,
                    speed = Mathf.Lerp(0.22f, 0.34f, NextRand(ref state)),
                    swayAmp = Mathf.Lerp(0.025f, 0.055f, NextRand(ref state)),
                    swayFreq = Mathf.Lerp(1.1f, 1.8f, NextRand(ref state)),
                    size = Mathf.Lerp(0.072f, 0.108f, NextRand(ref state)),
                    tintU = NextRand(ref state),
                };
            }

            for (int i = 0; i < SparkleCount; i++)
            {
                sparkleSeeds[i] = new SparkleSeed
                {
                    angle0 = (i / (float)SparkleCount) * Mathf.PI * 2f + NextRand(ref state) * 0.4f,
                    radius = Mathf.Lerp(0.32f, 0.56f, NextRand(ref state)),
                    phase = NextRand(ref state),
                    speed = Mathf.Lerp(0.20f, 0.34f, NextRand(ref state)),
                    size = Mathf.Lerp(0.11f, 0.19f, NextRand(ref state)),
                    isPink = (i % 2 == 0),
                };
            }
        }

        private void WriteVisuals(float t, bool hidden)
        {
            float fadeIn = Mathf.Clamp01(t / 0.30f);
            float vis = hidden ? 0f : fadeIn * Alpha;

            SetVectorChannel(stateSlot, new Vector4(t, vis, seedPhase, 0f));

            Count = 0;
            if (vis <= 0.005f)
            {
                return;
            }

            // 1. Subtle breathing blessing aura kept low and soft so the pawn remains crisp.
            float pulse = 0.86f + 0.14f * Mathf.Sin(t * 1.4f + seedPhase * 6.28f);
            Vector3 auraPos = new(Position.x, Position.y, Position.z - 0.06f);
            Color auraCol = new(AuraGlow.r, AuraGlow.g, AuraGlow.b, 0.10f * pulse * vis);
            Emit(auraPos, lifetimeSeconds: 0f, size: 0.92f * (0.97f + 0.04f * pulse), auraCol, GroupGlows);

            // 2. Delicate rising sakura / spring petals drifting unhurriedly around the pawn.
            for (int i = 0; i < PetalCount; i++)
            {
                PetalSeed p = petalSeeds[i];
                float u = Mathf.Repeat(p.phase + t * p.speed, 1f);
                float env = Mathf.Sin(u * Mathf.PI);
                float alpha = Mathf.Pow(env, 0.70f) * 0.84f * vis;
                if (alpha <= 0.02f)
                {
                    continue;
                }

                float ang = p.angle0 + t * p.orbitRate;
                float r = p.radius * (0.88f + 0.22f * u);
                float ox = Mathf.Cos(ang) * r;
                float oz = -0.24f + u * 0.92f + Mathf.Sin(ang) * (r * 0.22f);

                Color baseCol = Color.Lerp(PetalPink, PetalCream, p.tintU);
                Color col = new(baseCol.r, baseCol.g, baseCol.b, alpha);
                Vector3 pos = new(Position.x + ox, Position.y, Position.z + oz);

                int idx = Emit(pos, lifetimeSeconds: 0f, size: p.size * (0.84f + 0.22f * env), col, GroupPetals);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = p.spin * t + p.angle0 * Mathf.Rad2Deg;
                    int frame = (p.frame0 + (int)(t * 6f)) & 63;
                    SetChannel(idx, frameSlot, frame);
                }
            }

            // 3. Delicate rising spring dew beads.
            for (int i = 0; i < DropletCount; i++)
            {
                DropletSeed d = dropletSeeds[i];
                float u = Mathf.Repeat(d.phase + t * d.speed, 1f);
                float env = Mathf.Sin(u * Mathf.PI);
                float alpha = Mathf.Pow(env, 0.60f) * 0.84f * vis;
                if (alpha <= 0.02f)
                {
                    continue;
                }

                float swayPhase = t * d.swayFreq + d.phase * 6.283f;
                float ox = d.xBase + Mathf.Sin(swayPhase) * d.swayAmp;
                float oz = -0.22f + u * 0.84f;
                float vx = Mathf.Cos(swayPhase) * d.swayAmp * d.swayFreq;
                float vz = d.speed * 0.84f;

                Color baseCol = Color.Lerp(DewAqua, DewBlush, d.tintU);
                Color col = new(baseCol.r, baseCol.g, baseCol.b, alpha);
                Vector3 pos = new(Position.x + ox, Position.y, Position.z + oz);

                int idx = Emit(pos, lifetimeSeconds: 0f, size: d.size * (0.82f + 0.24f * env), col, GroupDroplets);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = Mathf.Atan2(-vx, vz) * Mathf.Rad2Deg;
                }
            }

            // 4. Fine blessing sparkles rising gently around the pawn.
            for (int i = 0; i < SparkleCount; i++)
            {
                SparkleSeed s = sparkleSeeds[i];
                float u = Mathf.Repeat(s.phase + t * s.speed, 1f);
                float env = Mathf.Sin(u * Mathf.PI);
                float twinkle = 0.72f + 0.28f * Mathf.Sin(t * 3.2f + s.phase * 19f);
                float alpha = env * twinkle * 0.68f * vis;
                if (alpha <= 0.02f)
                {
                    continue;
                }

                float ang = s.angle0 + t * 0.25f;
                float ox = Mathf.Cos(ang) * s.radius;
                float oz = -0.20f + u * 0.88f + Mathf.Sin(ang) * 0.12f;

                Color baseCol = s.isPink ? SparklePink : SparkleAqua;
                Color col = new(baseCol.r, baseCol.g, baseCol.b, alpha);
                Vector3 pos = new(Position.x + ox, Position.y, Position.z + oz);
                Emit(pos, lifetimeSeconds: 0f, size: s.size * (0.72f + 0.36f * env), col, GroupGlows);
            }
        }

        private static float NextRand(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0x00FFFFFFu) / 16777216f;
        }
    }
}
