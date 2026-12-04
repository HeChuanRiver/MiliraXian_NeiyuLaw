using System.Collections.Generic;
using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things
{
    /// <summary>
    /// Drives the full spring-sanctuary visual of <see cref="CompSpringFlowField"/>:
    /// wet spring-jade ground + soft blush lace arcs, submerged hand-drawn 5-petal blossom and
    /// sunken petals (drawn pre-grab so the water refracts them), painterly 5-petal-wave water
    /// refraction + post-refraction bloom, dynamic perimeter-wave stepped silk curtain, drifting
    /// clustered sakura petals, and luminous corner pearl glints / rising fireflies.
    /// </summary>
    internal sealed class SpringFlowEmitter : VfxEmitter
    {
        private const int SubmergedPetalCount = 18;
        private const int LaceDotCount = 5;
        private const int FloatingPetalCount = 34;
        private const int PoolMoteCount = 24;
        private const int RimWispCount = 18;
        private const int MaxCorners = 48;

        private const int GroupSubmergedPetals = 0;
        private const int GroupFlowerCenter = 1;
        private const int GroupPetalBase = 2; // 2..6 -> 花瓣a..e
        private const int GroupFlowerOutline = 7;
        private const int GroupLaceDots = 8;
        private const int GroupFloatingShadows = 9;
        private const int GroupFloatingPetals = 10;
        private const int GroupGlows = 11;

        private const float FlowerDiamCells = 3.6f;
        private const float CurtainBaseHeight = 0.48f;
        private const float QuadPadding = 3.0f;

        private static readonly Color Pink = new(1.00f, 0.62f, 0.80f, 1f);
        private static readonly Color PalePink = new(1.00f, 0.82f, 0.90f, 1f);
        private static readonly Color Cream = new(1.00f, 0.96f, 0.98f, 1f);
        private static readonly Color Aqua = new(0.66f, 0.92f, 0.88f, 1f);
        private static readonly Color PetalShadow = new(0.08f, 0.12f, 0.10f, 1f);

        private struct SubmergedPetalSeed
        {
            public float angle;
            public float radiusFrac;
            public float size;
            public float rotDeg;
            public int frame;
            public float alpha;
        }

        private struct FloatingPetalSeed
        {
            public float angle;
            public float phase;
            public float speed;
            public float swayAmp;
            public float swayFreq;
            public float size;
            public float spin;
            public int frame0;
            public float tintU;
        }

        private struct PoolMoteSeed
        {
            public float angle;
            public float phase;
            public float radiusFrac;
            public float speed;
            public float size;
            public bool isAqua;
        }

        private struct RimWispSeed
        {
            public int cornerIndex;
            public float phase;
            public float speed;
            public float size;
            public float driftX;
        }

        private struct ConvexCorner
        {
            public float x;
            public float z;
            public float weight;
        }

        private CompSpringFlowField field;
        private float cachedRadius = -1f;
        private float fieldSeed;

        private int quadSlot;
        private int metaSlot;
        private int timingSlot;
        private int waveSlot;
        private int frameSlot;

        private int idxSubmergedPetals;
        private int idxFlowerCenter;
        private int idxFlowerPetals;
        private int idxFlowerOutline;
        private int idxLaceDots;
        private int idxFloatingShadows;
        private int idxFloatingPetals;
        private int idxCornerGlows;
        private int idxRimWisps;
        private int idxPoolMotes;

        private readonly SubmergedPetalSeed[] submergedSeeds = new SubmergedPetalSeed[SubmergedPetalCount];
        private readonly FloatingPetalSeed[] floatingSeeds = new FloatingPetalSeed[FloatingPetalCount];
        private readonly PoolMoteSeed[] moteSeeds = new PoolMoteSeed[PoolMoteCount];
        private readonly RimWispSeed[] wispSeeds = new RimWispSeed[RimWispCount];
        private readonly List<ConvexCorner> corners = new(32);

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);

            quadSlot = effect.RequireVectorSlot("springQuad");
            metaSlot = effect.RequireVectorSlot("springMeta");
            timingSlot = effect.RequireVectorSlot("springTiming");
            waveSlot = effect.RequireVectorSlot("springWave");
            frameSlot = effect.RequireParticleFloatSlot("frame");

            field = anchor.Kind == VfxAnchorKind.ThingComp ? anchor.Comp as CompSpringFlowField : null;
            cachedRadius = -1f;

            uint seed = field?.parent != null
                ? (uint)(field.parent.thingIDNumber * 2654435761u + 317u)
                : 884317u;
            fieldSeed = (seed % 997u) * 0.137f;

            BuildSeeds(seed);
            AllocateParticles(position);
        }

        private void AllocateParticles(Vector3 pos)
        {
            idxSubmergedPetals = Count;
            for (int i = 0; i < SubmergedPetalCount; i++)
            {
                EmitHidden(pos, GroupSubmergedPetals);
            }

            idxFlowerCenter = Count;
            EmitHidden(pos, GroupFlowerCenter);

            idxFlowerPetals = Count;
            for (int i = 0; i < 5; i++)
            {
                EmitHidden(pos, GroupPetalBase + i);
            }

            idxFlowerOutline = Count;
            EmitHidden(pos, GroupFlowerOutline);

            idxLaceDots = Count;
            for (int i = 0; i < LaceDotCount * 2; i++)
            {
                EmitHidden(pos, GroupLaceDots);
            }

            idxFloatingShadows = Count;
            for (int i = 0; i < FloatingPetalCount; i++)
            {
                EmitHidden(pos, GroupFloatingShadows);
            }

            idxFloatingPetals = Count;
            for (int i = 0; i < FloatingPetalCount; i++)
            {
                EmitHidden(pos, GroupFloatingPetals);
            }

            idxCornerGlows = Count;
            for (int i = 0; i < MaxCorners * 2; i++)
            {
                EmitHidden(pos, GroupGlows);
            }

            idxRimWisps = Count;
            for (int i = 0; i < RimWispCount; i++)
            {
                EmitHidden(pos, GroupGlows);
            }

            idxPoolMotes = Count;
            for (int i = 0; i < PoolMoteCount; i++)
            {
                EmitHidden(pos, GroupGlows);
            }
        }

        private void EmitHidden(Vector3 pos, int group)
        {
            int idx = Emit(pos, 0f, 0f, Color.clear, group);
            if (idx >= 0)
            {
                Particles[idx].Alive = false;
            }
        }

        private void BuildSeeds(uint state)
        {
            for (int i = 0; i < SubmergedPetalCount; i++)
            {
                submergedSeeds[i] = new SubmergedPetalSeed
                {
                    angle = (i / (float)SubmergedPetalCount) * Mathf.PI * 2f + (NextRand(ref state) - 0.5f) * 0.56f,
                    radiusFrac = Mathf.Lerp(0.34f, 0.83f, NextRand(ref state)),
                    size = Mathf.Lerp(0.34f, 0.54f, NextRand(ref state)),
                    rotDeg = NextRand(ref state) * 360f,
                    frame = (int)(NextRand(ref state) * 64f) % 64,
                    alpha = Mathf.Lerp(0.18f, 0.30f, NextRand(ref state)),
                };
            }

            const int clusterCount = 9;
            float[] clusterAng = new float[clusterCount];
            float[] clusterPh = new float[clusterCount];
            for (int c = 0; c < clusterCount; c++)
            {
                clusterAng[c] = (c / (float)clusterCount) * Mathf.PI * 2f + (NextRand(ref state) - 0.5f) * 0.44f;
                clusterPh[c] = Mathf.Lerp(0.12f, 0.88f, NextRand(ref state));
            }

            for (int i = 0; i < FloatingPetalCount; i++)
            {
                float ang;
                float ph;
                if (i < 24)
                {
                    int c = i % clusterCount;
                    ang = clusterAng[c] + (NextRand(ref state) - 0.5f) * 0.44f;
                    ph = Mathf.Repeat(clusterPh[c] + (NextRand(ref state) - 0.5f) * 0.16f, 1f);
                }
                else
                {
                    ang = NextRand(ref state) * Mathf.PI * 2f;
                    ph = NextRand(ref state);
                }

                floatingSeeds[i] = new FloatingPetalSeed
                {
                    angle = ang,
                    phase = ph,
                    speed = Mathf.Lerp(0.085f, 0.135f, NextRand(ref state)),
                    swayAmp = Mathf.Lerp(0.04f, 0.10f, NextRand(ref state)),
                    swayFreq = Mathf.Lerp(0.9f, 1.5f, NextRand(ref state)),
                    size = Mathf.Lerp(0.24f, 0.40f, NextRand(ref state)),
                    spin = Mathf.Lerp(-0.65f, 0.65f, NextRand(ref state)),
                    frame0 = (int)(NextRand(ref state) * 64f) % 64,
                    tintU = NextRand(ref state),
                };
            }

            for (int i = 0; i < PoolMoteCount; i++)
            {
                moteSeeds[i] = new PoolMoteSeed
                {
                    angle = (i / (float)PoolMoteCount) * Mathf.PI * 2f + (NextRand(ref state) - 0.5f) * 0.24f,
                    phase = NextRand(ref state),
                    radiusFrac = Mathf.Lerp(0.18f, 0.96f, NextRand(ref state)),
                    speed = Mathf.Lerp(0.22f, 0.42f, NextRand(ref state)),
                    size = Mathf.Lerp(0.12f, 0.24f, NextRand(ref state)),
                    isAqua = (i % 3 == 0),
                };
            }

            for (int i = 0; i < RimWispCount; i++)
            {
                wispSeeds[i] = new RimWispSeed
                {
                    cornerIndex = i,
                    phase = NextRand(ref state),
                    speed = Mathf.Lerp(0.32f, 0.52f, NextRand(ref state)),
                    size = Mathf.Lerp(0.16f, 0.28f, NextRand(ref state)),
                    driftX = Mathf.Lerp(-0.18f, 0.18f, NextRand(ref state)),
                };
            }
        }

        private void EnsureCornersForRadius(float radius)
        {
            if (Mathf.Abs(radius - cachedRadius) < 0.01f)
            {
                return;
            }
            cachedRadius = radius;
            corners.Clear();

            int rInt = Mathf.CeilToInt(radius);
            float r2 = radius * radius + 1e-4f;
            int minV = -rInt - 1;
            int maxV = rInt + 1;

            // Grid vertex (vx + 0.5, vz + 0.5) is an outer convex 90-degree corner iff exactly 1 of its 4
            // adjacent cells (cx, cz) satisfies cx^2 + cz^2 <= R^2.
            for (int vz = minV; vz <= maxV; vz++)
            {
                for (int vx = minV; vx <= maxV; vx++)
                {
                    int insideCount = 0;
                    for (int dz = 0; dz <= 1; dz++)
                    {
                        for (int dx = 0; dx <= 1; dx++)
                        {
                            int cx = vx + dx;
                            int cz = vz + dz;
                            if (cx * cx + cz * cz <= r2)
                            {
                                insideCount++;
                            }
                        }
                    }

                    if (insideCount != 1)
                    {
                        continue;
                    }

                    float wx = vx + 0.5f;
                    float wz = vz + 0.5f;
                    float ax = Mathf.Abs(wx);
                    float az = Mathf.Abs(wz);
                    float weight;
                    if (Mathf.Abs(ax - az) < 0.25f)
                    {
                        weight = 1.0f;
                    }
                    else if (ax < 0.75f || az < 0.75f)
                    {
                        weight = 0.70f;
                    }
                    else
                    {
                        weight = 0.78f;
                    }

                    corners.Add(new ConvexCorner { x = wx, z = wz, weight = weight });
                    if (corners.Count >= MaxCorners)
                    {
                        return;
                    }
                }
            }
        }

        internal override bool Advance(float deltaSeconds, int nowTick, Map map)
        {
            if (!base.Advance(deltaSeconds, nowTick, map))
            {
                return false;
            }

            CompSpringFlowField owner = field;
            if (owner == null || owner.parent == null || owner.parent.Destroyed || owner.parent.Map != map)
            {
                return false;
            }

            float radius = Mathf.Max(0.5f, owner.CurrentRadius);
            float t = owner.AgeSeconds;
            float remaining = owner.RemainingSeconds;
            EnsureCornersForRadius(radius);

            // Quad half-extent matches SpringFlowField's cell coverage: side = ceil(R) * 2 + 3.
            float halfSide = Mathf.Ceil(radius) + QuadPadding * 0.5f;
            SetVectorChannel(quadSlot, new Vector4(halfSide, halfSide, 0f, 0f));

            // Synchronized 3-stage lifecycle: opening spread -> living flow -> curtain drop & water recede.
            float openU = Smooth01(t / 0.55f);
            float spreadR = openU * (radius + 1.6f);

            float curtainUp = Smooth01((t - 0.30f) / 0.38f);
            float curtainUpBounce = Mathf.Min(1.06f, curtainUp + 0.06f * Mathf.Sin(curtainUp * Mathf.PI));
            float ornamentUp = Smooth01((t - 0.38f) / 0.35f);
            float flowerOpen = Smooth01((t - 0.04f) / 0.58f);

            float curtainDown = Smooth01((remaining - 0.65f) / 0.45f);
            float ornamentDown = Smooth01((remaining - 0.72f) / 0.38f);
            float recedeU = Smooth01((remaining - 0.08f) / 0.72f);
            float recedeR = recedeU * (radius + 1.6f);
            float flowerClose = Smooth01((remaining - 0.12f) / 0.55f);

            float evap = 0f;
            if (remaining < 1.05f)
            {
                float eu = Mathf.Clamp01((1.05f - remaining) / 1.05f);
                evap = Mathf.Sin(eu * Mathf.PI);
            }

            // Exact rhythm lock with MX_QH_SpringFlowWater's 5-petal wave launch:
            // waves launch at t = 0.30s + n * 2.15s; flower flash peaks right as each wave surges out.
            const float waveStart = 0.30f;
            const float waveInterval = 2.15f;
            float pulse = 0f;
            if (t >= waveStart)
            {
                float pulsePhase = Mathf.Repeat(t - waveStart, waveInterval) / waveInterval;
                pulse = Mathf.Exp(-Mathf.Pow((pulsePhase - 0.06f) / 0.11f, 2f)) * curtainDown;
            }

            float curtainH = Mathf.Min(curtainUpBounce, curtainDown);
            float ornamentK = Mathf.Min(ornamentUp, ornamentDown);
            float frontFade = 1f - Smooth01((t - 0.55f) / 0.25f);

            float rotDeg = t * 5.5f;
            float rotRad = rotDeg * Mathf.Deg2Rad;
            float flowerVis = flowerOpen * flowerClose;
            float laceVis = Smooth01((t - 0.18f) / 0.52f) * flowerClose;
            float splashVis = Smooth01((t - 0.25f) / 0.35f) * Smooth01((remaining - 0.35f) / 0.45f);

            SetVectorChannel(metaSlot, new Vector4(radius, t, pulse, fieldSeed));
            SetVectorChannel(timingSlot, new Vector4(spreadR, recedeR, curtainH, frontFade));
            SetVectorChannel(waveSlot, new Vector4(rotRad, flowerVis, laceVis, splashVis));

            Vector3 origin = new(owner.parent.Position.x + 0.5f, 0f, owner.parent.Position.z + 0.5f);
            float maxWaterR = Mathf.Min(spreadR, recedeR);

            UpdateSubmergedPetals(origin, radius, t, maxWaterR, flowerClose);
            UpdateCenterFlower(origin, radius, t, rotDeg, flowerOpen, flowerClose, pulse);
            UpdateLaceDots(origin, radius, t, rotRad, maxWaterR, laceVis);
            UpdateFloatingPetals(origin, radius, t, remaining, maxWaterR);
            UpdateCornerGlowsAndWisps(origin, t, curtainH, ornamentK);
            UpdatePoolMotes(origin, radius, t, remaining, maxWaterR, evap);

            return true;
        }

        private void UpdateSubmergedPetals(Vector3 origin, float radius, float t, float maxWaterR, float flowerClose)
        {
            float bedVis = Smooth01((t - 0.14f) / 0.48f) * flowerClose;
            Color tint = Color.Lerp(Pink, Cream, 0.45f);

            for (int i = 0; i < SubmergedPetalCount; i++)
            {
                int idx = idxSubmergedPetals + i;
                if (idx >= Count)
                {
                    break;
                }

                SubmergedPetalSeed s = submergedSeeds[i];
                float rad = s.radiusFrac * radius;
                if (bedVis <= 0.005f || rad > maxWaterR + 0.10f)
                {
                    HideParticle(idx);
                    continue;
                }

                float locU = Smooth01((maxWaterR - (rad - 0.45f)) / 0.85f) * bedVis;
                if (locU <= 0.005f)
                {
                    HideParticle(idx);
                    continue;
                }

                float ang = s.angle + t * 0.025f;
                VfxParticle p = Particles[idx];
                p.Position = new Vector3(origin.x + Mathf.Cos(ang) * rad, 0f, origin.z + Mathf.Sin(ang) * rad);
                p.Size = s.size;
                p.RotationDegrees = s.rotDeg + t * 3.5f;
                p.Color = new Color(tint.r, tint.g, tint.b, s.alpha * locU);
                p.Alive = true;
                Particles[idx] = p;
                SetChannel(idx, frameSlot, s.frame);
            }
        }

        private void UpdateCenterFlower(Vector3 origin, float radius, float t, float rotDeg,
            float flowerOpen, float flowerClose, float pulse)
        {
            float vis = flowerOpen * flowerClose;
            if (vis <= 0.005f)
            {
                HideParticle(idxFlowerCenter);
                for (int i = 0; i < 5; i++)
                {
                    HideParticle(idxFlowerPetals + i);
                }
                HideParticle(idxFlowerOutline);
                return;
            }

            float scaleRatio = Mathf.Clamp(radius / 6f, 0.55f, 1.35f);
            float breath = 1f + 0.035f * pulse + 0.015f * Mathf.Sin(t * 2f);
            float baseSize = FlowerDiamCells * scaleRatio * breath;

            // Center stamens
            float cOpen = Smooth01(flowerOpen / 0.45f) * flowerClose;
            SetSimpleSprite(idxFlowerCenter, origin, baseSize * (0.65f + 0.35f * cOpen), rotDeg,
                new Color(1.00f, 0.86f, 0.92f, 0.28f * cOpen * (1f + 0.24f * pulse)));

            // All 5 hand-drawn petals bloom simultaneously with unified sakura-cream color.
            float pOpen = Smooth01((flowerOpen - 0.08f) / 0.44f) * flowerClose;
            Color petalCol = Color.Lerp(Pink, Cream, 0.26f + 0.16f * pulse);
            petalCol.a = 0.31f * pOpen * (1f + 0.34f * pulse);
            float petalSize = baseSize * (0.58f + 0.42f * pOpen);
            float petalRot = rotDeg + (1f - pOpen) * 12f;
            for (int i = 0; i < 5; i++)
            {
                SetSimpleSprite(idxFlowerPetals + i, origin, petalSize, petalRot, petalCol);
            }

            // Outline
            float oOpen = Smooth01((flowerOpen - 0.22f) / 0.55f) * flowerClose;
            SetSimpleSprite(idxFlowerOutline, origin, baseSize * (0.72f + 0.28f * oOpen), rotDeg,
                new Color(1.00f, 0.82f, 0.91f, 0.36f * oOpen * (1f + 0.34f * pulse)));
        }

        private void UpdateLaceDots(Vector3 origin, float radius, float t, float rotRad, float maxWaterR, float laceVis)
        {
            float dotR = 4.35f * (radius / 6f);
            bool visible = laceVis > 0.005f && dotR <= maxWaterR;

            for (int k = 0; k < LaceDotCount; k++)
            {
                int iHalo = idxLaceDots + k * 2;
                int iCore = iHalo + 1;
                if (!visible)
                {
                    HideParticle(iHalo);
                    HideParticle(iCore);
                    continue;
                }

                float ang = rotRad * 0.45f - Mathf.PI * 0.7f + k * (Mathf.PI * 2f / 5f) + Mathf.PI / 5f;
                Vector3 pos = new(origin.x + Mathf.Cos(ang) * dotR, 0f, origin.z + Mathf.Sin(ang) * dotR);
                float tw = 0.70f + 0.30f * Mathf.Sin(t * 1.9f + k * 1.25f);

                SetSimpleSprite(iHalo, pos, 0.34f * laceVis, 0f,
                    new Color(Pink.r, Pink.g, Pink.b, 0.22f * tw * laceVis));
                SetSimpleSprite(iCore, pos, 0.13f * laceVis, 0f,
                    new Color(Cream.r, Cream.g, Cream.b, 0.38f * tw * laceVis));
            }
        }

        private void UpdateFloatingPetals(Vector3 origin, float radius, float t, float remaining, float maxWaterR)
        {
            float driftVis = Smooth01((t - 0.18f) / 0.35f) * Smooth01((remaining - 0.25f) / 0.45f);
            float r2 = radius * radius + 1e-4f;

            for (int i = 0; i < FloatingPetalCount; i++)
            {
                int idxS = idxFloatingShadows + i;
                int idxP = idxFloatingPetals + i;
                if (driftVis <= 0.005f)
                {
                    HideParticle(idxS);
                    HideParticle(idxP);
                    continue;
                }

                FloatingPetalSeed s = floatingSeeds[i];
                float u = Mathf.Repeat(t * s.speed + s.phase, 1f);
                float rad = 0.65f + u * Mathf.Max(radius - 0.55f, 0.5f);
                if (rad > maxWaterR - 0.20f)
                {
                    HideParticle(idxS);
                    HideParticle(idxP);
                    continue;
                }

                float ang = s.angle + s.swayAmp * Mathf.Sin(t * s.swayFreq + s.phase * Mathf.PI * 2f);
                float ox = Mathf.Cos(ang) * rad;
                float oz = Mathf.Sin(ang) * rad;

                int cx = Mathf.FloorToInt(ox + 0.5f);
                int cz = Mathf.FloorToInt(oz + 0.5f);
                if (cx * cx + cz * cz > r2)
                {
                    HideParticle(idxS);
                    HideParticle(idxP);
                    continue;
                }

                float fade = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 0.65f) * driftVis;
                int frame = (s.frame0 + (int)(t * 9f)) % 64;
                float pSize = s.size * 1.45f * (0.85f + 0.25f * Mathf.Sin(u * Mathf.PI));
                float pRot = ang * Mathf.Rad2Deg + t * s.spin * 38f;
                Vector3 pos = new(origin.x + ox, 0f, origin.z + oz);

                // Subtle dark offset reflection underneath each floating petal.
                SetAtlasSprite(idxS, new Vector3(pos.x + 0.025f, 0f, pos.z - 0.042f), pSize * 0.96f, pRot,
                    new Color(PetalShadow.r, PetalShadow.g, PetalShadow.b, 0.28f * fade), frame);

                Color tint = Color.Lerp(PalePink, Cream, 0.32f * s.tintU);
                tint.a = 0.92f * fade;
                SetAtlasSprite(idxP, pos, pSize, pRot, tint, frame);
            }
        }

        private void UpdateCornerGlowsAndWisps(Vector3 origin, float t, float curtainH, float ornamentK)
        {
            int cornerCount = corners.Count;
            for (int i = 0; i < MaxCorners; i++)
            {
                int iHalo = idxCornerGlows + i * 2;
                int iCore = iHalo + 1;
                if (ornamentK <= 0.005f || i >= cornerCount)
                {
                    HideParticle(iHalo);
                    HideParticle(iCore);
                    continue;
                }

                ConvexCorner c = corners[i];
                float ang = Mathf.Atan2(c.z, c.x);
                float w1 = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(2f * ang - t * 2.15f), 2.8f);
                float w2 = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(3f * ang + t * 1.35f), 3.6f);
                float spark = (0.55f + 0.85f * w1 + 0.30f * w2) * c.weight;

                Vector3 pos = new(origin.x + c.x, 0f, origin.z + c.z + (0.03f + 0.07f * w1) * curtainH);
                SetSimpleSprite(iHalo, pos, (0.34f + 0.28f * w1) * c.weight * ornamentK, 0f,
                    new Color(Pink.r, Pink.g, Pink.b, Mathf.Clamp01(0.34f * spark * ornamentK)));
                SetSimpleSprite(iCore, pos, (0.14f + 0.12f * w1) * c.weight * ornamentK, 0f,
                    new Color(Cream.r, Cream.g, Cream.b, Mathf.Clamp01(0.58f * spark * ornamentK)));
            }

            Color wispTint = Color.Lerp(Cream, Pink, 0.5f);
            for (int i = 0; i < RimWispCount; i++)
            {
                int idx = idxRimWisps + i;
                if (ornamentK <= 0.005f || cornerCount == 0)
                {
                    HideParticle(idx);
                    continue;
                }

                RimWispSeed s = wispSeeds[i];
                ConvexCorner anchor = corners[s.cornerIndex % cornerCount];
                float u = Mathf.Repeat(t * s.speed + s.phase, 1f);
                float ang = Mathf.Atan2(anchor.z, anchor.x);
                float w1 = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(2f * ang - t * 2.15f), 2.8f);

                float wx = origin.x + anchor.x + s.driftX * u + 0.06f * Mathf.Sin(t * 2f + s.phase * Mathf.PI * 2f);
                float wz = origin.z + anchor.z + u * (0.58f + 0.25f * w1) * curtainH;
                float alpha = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 1.1f) * (0.42f + 0.45f * w1) * ornamentK;
                float size = s.size * (0.75f + 0.45f * Mathf.Sin(u * Mathf.PI));

                SetSimpleSprite(idx, new Vector3(wx, 0f, wz), size, 0f,
                    new Color(wispTint.r, wispTint.g, wispTint.b, Mathf.Clamp01(alpha)));
            }
        }

        private void UpdatePoolMotes(Vector3 origin, float radius, float t, float remaining, float maxWaterR, float evap)
        {
            float driftVis = Smooth01((t - 0.18f) / 0.35f) * Smooth01((remaining - 0.25f) / 0.45f);
            float moteVis = Mathf.Max(driftVis, evap);

            for (int i = 0; i < PoolMoteCount; i++)
            {
                int idx = idxPoolMotes + i;
                if (moteVis <= 0.005f)
                {
                    HideParticle(idx);
                    continue;
                }

                PoolMoteSeed s = moteSeeds[i];
                float u = Mathf.Repeat(t * s.speed + s.phase, 1f);
                float rad = (0.3f + s.radiusFrac * Mathf.Max(radius - 0.3f, 0.5f)) * (1f - 0.55f * evap);
                if (rad > maxWaterR + 0.10f && evap < 0.05f)
                {
                    HideParticle(idx);
                    continue;
                }

                float ang = s.angle + u * 0.22f;
                float wx = origin.x + Mathf.Cos(ang) * rad;
                float wz = origin.z + Mathf.Sin(ang) * rad + u * (0.42f + 0.45f * evap);
                float alpha = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 1.1f) * (0.55f * driftVis + 0.65f * evap);
                Color col = s.isAqua ? Aqua : Color.Lerp(Cream, Pink, 0.45f);
                float size = s.size * (0.70f + 0.50f * Mathf.Sin(u * Mathf.PI));

                SetSimpleSprite(idx, new Vector3(wx, 0f, wz), size, 0f,
                    new Color(col.r, col.g, col.b, Mathf.Clamp01(alpha)));
            }
        }

        private void SetSimpleSprite(int idx, Vector3 pos, float size, float rotDeg, Color color)
        {
            if (idx < 0 || idx >= Count)
            {
                return;
            }
            if (size <= 0.001f || color.a <= 0.001f)
            {
                HideParticle(idx);
                return;
            }
            VfxParticle p = Particles[idx];
            p.Position = pos;
            p.Size = size;
            p.RotationDegrees = rotDeg;
            p.Color = color;
            p.Alive = true;
            Particles[idx] = p;
        }

        private void SetAtlasSprite(int idx, Vector3 pos, float size, float rotDeg, Color color, int frame)
        {
            if (idx < 0 || idx >= Count)
            {
                return;
            }
            if (size <= 0.001f || color.a <= 0.001f)
            {
                HideParticle(idx);
                return;
            }
            SetSimpleSprite(idx, pos, size, rotDeg, color);
            SetChannel(idx, frameSlot, frame);
        }

        private void HideParticle(int idx)
        {
            if (idx < 0 || idx >= Count)
            {
                return;
            }
            VfxParticle p = Particles[idx];
            p.Alive = false;
            p.Color = Color.clear;
            Particles[idx] = p;
        }

        private static float Smooth01(float x)
        {
            float t = Mathf.Clamp01(x);
            return t * t * (3f - 2f * t);
        }

        private static float NextRand(ref uint state)
        {
            state = state * 1664525u + 1013904223u;
            return (state >> 8) / 16777216f;
        }
    }
}
