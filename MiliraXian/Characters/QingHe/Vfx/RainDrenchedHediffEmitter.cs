using MiliraXian.Characters.Common.Vfx.Emitter;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Vfx
{
    /// <summary>
    /// On-pawn drenched visual for <c>MX_QH_RainDrenched</c>:
    /// toxic-emerald fluorescent droplets dripping down the pawn under gravity, crisp landing
    /// foot splashes and expanding emerald puddle ripples, all thinning smoothly over the 6-second
    /// drying window so remaining slow duration is readable directly on the battlefield.
    /// </summary>
    internal sealed class RainDrenchedHediffEmitter : VfxEmitter, IHediffVfxEmitter
    {
        private const int DropletCount = 7;
        private const int MistCount = 4;

        private const int GroupDroplets = 0;
        private const int GroupGlows = 1;

        private static readonly Color DropTintA = new(0.54f, 1.00f, 0.58f, 1f);
        private static readonly Color DropTintB = new(0.32f, 0.96f, 0.68f, 1f);
        private static readonly Color SplashGlow = new(0.56f, 1.00f, 0.52f, 1f);
        private static readonly Color ToxicMist = new(0.36f, 0.98f, 0.48f, 1f);

        private struct DropSeed
        {
            public float xBase;
            public float zStart;
            public float zFoot;
            public float phase;
            public float speed;
            public float size;
            public float driftX;
            public float tintU;
            public float threshold; // droplet stays active while wetness >= threshold
        }

        private struct MistSeed
        {
            public float xBase;
            public float phase;
            public float speed;
            public float size;
            public float swayAmp;
        }

        private readonly DropSeed[] dropSeeds = new DropSeed[DropletCount];
        private readonly MistSeed[] mistSeeds = new MistSeed[MistCount];

        private int stateSlot = -1;
        private float seedPhase;
        private float wetness = 1f;

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);

            stateSlot = effect.RequireVectorSlot("hediffState");
            wetness = 1f;

            uint state = anchor.Pawn != null
                ? (uint)(anchor.Pawn.thingIDNumber * 2654435761u + 2027u)
                : 731941u;
            seedPhase = (state % 997u) * 0.01f;
            BuildSeeds(state);
            WriteVisuals(0f, anchor.Pawn != null && anchor.Pawn.IsHiddenFromPlayer());
        }

        public void UpdateHediffState(Hediff hediff, float remainingFraction)
        {
            wetness = Mathf.Clamp01(remainingFraction);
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
            for (int i = 0; i < DropletCount; i++)
            {
                // Distribute x positions via coprime stride so surviving droplets stay balanced left/center/right.
                int xSlot = (i * 3 + 1) % DropletCount;
                float threshold = i < 2 ? 0f : ((i - 1) / (float)(DropletCount - 1)) * 0.82f;
                dropSeeds[i] = new DropSeed
                {
                    xBase = Mathf.Lerp(-0.38f, 0.38f, (xSlot + 0.5f) / DropletCount) + (NextRand(ref state) - 0.5f) * 0.06f,
                    zStart = Mathf.Lerp(0.24f, 0.50f, NextRand(ref state)),
                    zFoot = Mathf.Lerp(-0.54f, -0.40f, NextRand(ref state)),
                    phase = NextRand(ref state),
                    speed = Mathf.Lerp(0.48f, 0.72f, NextRand(ref state)),
                    size = Mathf.Lerp(0.076f, 0.114f, NextRand(ref state)),
                    driftX = Mathf.Lerp(-0.03f, 0.03f, NextRand(ref state)),
                    tintU = NextRand(ref state),
                    threshold = threshold,
                };
            }

            for (int i = 0; i < MistCount; i++)
            {
                mistSeeds[i] = new MistSeed
                {
                    xBase = Mathf.Lerp(-0.28f, 0.28f, (i + 0.5f) / MistCount),
                    phase = NextRand(ref state),
                    speed = Mathf.Lerp(0.20f, 0.34f, NextRand(ref state)),
                    size = Mathf.Lerp(0.14f, 0.22f, NextRand(ref state)),
                    swayAmp = Mathf.Lerp(0.025f, 0.055f, NextRand(ref state)),
                };
            }
        }

        private void WriteVisuals(float t, bool hidden)
        {
            float fadeIn = Mathf.Clamp01(t / 0.18f);
            float wetCurve = Mathf.Pow(Mathf.Clamp01(wetness), 0.70f);
            float vis = hidden ? 0f : fadeIn * wetCurve * Alpha;

            SetVectorChannel(stateSlot, new Vector4(t, vis, seedPhase, 1f));

            Count = 0;
            if (vis <= 0.005f)
            {
                return;
            }

            // 1. Subtle clinging toxic-emerald shimmer drifting down slowly.
            for (int i = 0; i < MistCount; i++)
            {
                MistSeed m = mistSeeds[i];
                float u = Mathf.Repeat(m.phase + t * m.speed, 1f);
                float env = Mathf.Sin(u * Mathf.PI);
                float alpha = env * 0.28f * vis;
                if (alpha <= 0.02f)
                {
                    continue;
                }

                float ox = m.xBase + Mathf.Sin(t * 1.2f + m.phase * 6.28f) * m.swayAmp;
                float oz = 0.40f - u * 0.68f;
                Vector3 pos = new(Position.x + ox, Position.y, Position.z + oz);
                Color col = new(ToxicMist.r, ToxicMist.g, ToxicMist.b, alpha);
                Emit(pos, lifetimeSeconds: 0f, size: m.size * (0.82f + 0.24f * env), col, GroupGlows);
            }

            // 2. Fine gravity-accelerated toxic-emerald droplets dripping calmly to foot level.
            const float FallShare = 0.80f;
            for (int i = 0; i < DropletCount; i++)
            {
                DropSeed d = dropSeeds[i];
                float dropPresence = Mathf.Clamp01((wetness - d.threshold) / 0.20f);
                if (dropPresence <= 0.02f)
                {
                    continue;
                }

                float cycle = Mathf.Repeat(d.phase + t * d.speed, 1f);
                if (cycle < FallShare)
                {
                    float u = cycle / FallShare;
                    float grav = u * u;
                    float ox = d.xBase + d.driftX * u;
                    float oz = Mathf.Lerp(d.zStart, d.zFoot, grav);

                    float fadeTop = Mathf.Clamp01(u / 0.16f);
                    float fadeBot = 1f - Mathf.Clamp01((u - 0.90f) / 0.10f);
                    float alpha = fadeTop * fadeBot * 0.88f * dropPresence * fadeIn * Alpha;
                    if (alpha <= 0.02f)
                    {
                        continue;
                    }

                    float vx = d.driftX;
                    float vz = -2f * Mathf.Max(0.15f, u) * (d.zStart - d.zFoot);

                    Color baseCol = Color.Lerp(DropTintA, DropTintB, d.tintU);
                    Color col = new(baseCol.r, baseCol.g, baseCol.b, alpha);
                    Vector3 pos = new(Position.x + ox, Position.y, Position.z + oz);

                    int idx = Emit(pos, lifetimeSeconds: 0f, size: d.size * Mathf.Lerp(0.78f, 1.04f, u), col, GroupDroplets);
                    if (idx >= 0)
                    {
                        Particles[idx].RotationDegrees = Mathf.Atan2(-vx, vz) * Mathf.Rad2Deg;
                    }
                }
                else
                {
                    float su = (cycle - FallShare) / (1f - FallShare);
                    float pop = (1f - su) * (1f - su);
                    float alpha = pop * 0.58f * dropPresence * vis;
                    if (alpha <= 0.02f)
                    {
                        continue;
                    }

                    float ox = d.xBase + d.driftX;
                    Vector3 pos = new(Position.x + ox, Position.y, Position.z + d.zFoot);
                    Color col = new(SplashGlow.r, SplashGlow.g, SplashGlow.b, alpha);
                    Emit(pos, lifetimeSeconds: 0f, size: d.size * Mathf.Lerp(0.85f, 1.55f, su), col, GroupGlows);
                }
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
