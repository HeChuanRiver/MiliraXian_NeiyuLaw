using System.Collections.Generic;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using MiliraXian.Characters.QingHe.Verbs;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things.Weapons
{
    /// <summary>
    /// Visual emitter for the Flower Bell's five-tier charge:
    /// a static five-petal peach blossom of light on the ground under Qinghe, hovering notes over
    /// the tips of lit petals, a small flash and three sound-print arcs at the bell on each tier up,
    /// and petals falling off when a petal goes out or a tier chimes.
    ///
    /// Gameplay state is pushed from <see cref="CompFlowerBellCharge"/>; this emitter holds no
    /// reference to the comp and reads only the anchored pawn's draw position and facing.
    /// </summary>
    internal sealed class FlowerBellChargeEmitter : VfxEmitter
    {
        private const int GroupOutline = 0;
        private const int GroupPetalBase = 1; // 1..5 for the five petals
        private const int GroupCenter = 6;
        private const int GroupNotes = 7;
        private const int GroupNotesBloom = 8;
        private const int GroupRingFlashes = 9;
        private const int GroupRingArcs = 10;
        private const int GroupFallingPetals = 11;

        private const int Tiers = 5;
        private const float FlowerR = 1.2f;
        private const float HoverRadius = 0.8f;
        private const float FootDrop = 0.3f;
        private const float FlowerDrop = 0.5f;
        private const float Depth = 0.55f;
        private const float FirstPetal = 180f;
        private const float PetalDim = 0.14f;
        private const float PetalCharging = 0.55f;
        private const float LitFlash = 0.8f;
        private const float LitFlashDecay = 0.25f;
        private const float BloomFlash = 0.9f;
        private const float BloomFlashDecay = 0.4f;
        private const float FlowerIn = 0.2f;
        private const float FlowerOut = 0.35f;
        private const float DecayDim = 0.6f;
        private const float DecayGrey = 0.6f;
        private const float GroundGain = 0.75f;
        private const float HoverAt = 1f;
        private const float HoverLift = 0.45f;
        private const float HoverBobAmp = 0.04f;
        private const float HoverBobHz = 0.8f;
        private const float HoverIn = 0.2f;
        private const float HoverOut = 0.25f;
        private const float HoverBloom = 0.45f;
        private const float HoverBloomBehind = 0.15f;
        private const float RingLife = 0.3f;
        private const float RingSpan = 60f;
        private const float RingR0 = 0.08f;
        private const float RingR1 = 0.38f;
        private const float RingWidth = 0.05f;
        private const float AlphaScale = 4f;
        private const float PreviewPixelsPerCell = 60f;
        private const float OutlineBright = 0.9f;
        private const int AtlasFrames = 64;

        private static readonly Color White = new(1f, 0.95f, 0.98f, 1f);
        /// <summary>The stamens: 55 % white, 45 % warm gold.</summary>
        private static readonly Color Warm = new(1f, 0.905f, 0.741f, 1f);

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
            public float drag;
            public float fall;
        }

        private readonly int[] onTick = new int[Tiers];
        private readonly int[] offTick = new int[Tiers];
        private readonly List<(int tick, int seed)> rings = new();
        private readonly List<Petal> petals = new();

        private int uSlot = -1;
        private int ribbonIdSlot = -1;
        private int frameSlot = -1;

        private Color color;
        private int startTick;
        private int tier;
        private float tierProgress;
        private bool decaying;
        private bool charging;
        private int releaseTick;
        private int released;
        private int emptyTick;
        private bool initialized;

        private int LitCount => releaseTick >= 0 ? released : tier;

        /// <summary>The ground under hovering note <paramref name="index"/>, and its height above it.</summary>
        internal static Vector3 HoverGround(Pawn pawn, int index, out float lift, float seconds)
        {
            Vector3 c = Centre(pawn.DrawPos, FootDrop);
            Vector2 tip = PetalTip(index, HoverRadius * HoverAt);
            lift = HoverLift + HoverBobAmp * Mathf.Sin(2f * Mathf.PI * HoverBobHz * seconds + 1.7f * index);
            return new Vector3(c.x + tip.x, 0f, c.z + tip.y * Depth);
        }

        private static Vector3 HoverPoint(Vector3 drawPos, int index, float seconds)
        {
            Vector3 c = Centre(drawPos, FootDrop);
            Vector2 tip = PetalTip(index, HoverRadius * HoverAt);
            float lift = HoverLift + HoverBobAmp * Mathf.Sin(2f * Mathf.PI * HoverBobHz * seconds + 1.7f * index);
            return new Vector3(c.x + tip.x, 0f, c.z + tip.y * Depth + lift);
        }

        private static Vector3 Centre(Vector3 drawPos, float drop) => new(drawPos.x, 0f, drawPos.z - drop);

        /// <summary>Clockwise from north by FirstPetal + 72 i; the tip at 0.8 r.</summary>
        private static Vector2 PetalTip(int i, float r)
        {
            float a = (FirstPetal + 72f * i) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (r * 0.8f);
        }

        private static bool Behind(int i) => PetalTip(i, 1f).y > 0.3f;

        private static Vector3 Muzzle(Vector3 drawPos, Rot4 r)
        {
            float x = r == Rot4.East ? 0.35f : r == Rot4.West ? -0.35f : r == Rot4.South ? 0.2f : -0.2f;
            float z = r == Rot4.North ? 0.05f : r == Rot4.South ? -0.15f : -0.05f;
            return new Vector3(drawPos.x + x, 0f, drawPos.z + z);
        }

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);
            uSlot = effect.RequireParticleFloatSlot("u");
            ribbonIdSlot = effect.RequireParticleFloatSlot("ribbonId");
            frameSlot = effect.RequireParticleFloatSlot("frame");

            for (int i = 0; i < Tiers; i++)
            {
                onTick[i] = int.MinValue;
                offTick[i] = -1;
            }
            rings.Clear();
            petals.Clear();
            color = new Color(0.95f, 0.92f, 0.95f, 1f);
            startTick = nowTick;
            tier = 0;
            tierProgress = 0f;
            decaying = false;
            charging = false;
            releaseTick = -1;
            released = 0;
            emptyTick = -1;
            initialized = false;
        }

        internal bool ShouldRestartForNewRun(int nowTick, bool isCharging)
        {
            return releaseTick >= 0 && nowTick > releaseTick + Verb_ShootFlowerBell.ThrowTicks && isCharging;
        }

        internal void SyncState(Color seasonColor, int currentTier, float currentTierProgress, bool isDecaying,
            bool isCharging, bool hasCharge, int nowTick)
        {
            if (!initialized)
            {
                // Decaying when first seen (e.g. loaded save): skip fade-in.
                startTick = hasCharge && !isCharging ? nowTick - 60 : nowTick;
                initialized = true;
            }
            seasonColor.a = 1f;
            color = seasonColor;
            tier = currentTier;
            tierProgress = currentTierProgress;
            decaying = isDecaying;
            charging = isCharging;
            if (emptyTick >= 0 && hasCharge)
            {
                emptyTick = -1;
            }
        }

        internal void OnTierUp(int index, int nowTick, int pawnId, Vector3 drawPos, Rot4 facing)
        {
            if (index < 0 || index >= Tiers)
            {
                return;
            }
            onTick[index] = nowTick;
            offTick[index] = -1;
            rings.Add((nowTick, index + 1));

            Vector3 m = Muzzle(drawPos, facing);
            int seed = index + 1;
            Rand.PushState(Gen.HashCombineInt(pawnId, nowTick * 7 + seed));
            int n = 2 + seed % 2;
            for (int k = 0; k < n; k++)
            {
                float a = Rand.Range(0f, Mathf.PI * 2f);
                float v = Rand.Range(0.9f, 1.4f);
                petals.Add(new Petal
                {
                    t0 = nowTick / 60f,
                    pos = m,
                    vel = new Vector3(Mathf.Cos(a) * v, 0f, Mathf.Sin(a) * v),
                    life = Rand.Range(0.45f, 0.6f),
                    size = Rand.Range(0.12f, 0.16f),
                    angle = Rand.Range(0f, 360f),
                    spin = 300f,
                    frame0 = Rand.Range(0f, AtlasFrames),
                    drag = 5f,
                    fall = 0.25f,
                });
            }
            Rand.PopState();
        }

        internal void OnTierDown(int index, int nowTick, int pawnId, Vector3 drawPos)
        {
            if (index < 0 || index >= Tiers)
            {
                return;
            }
            offTick[index] = nowTick;
            Vector3 c = Centre(drawPos, FlowerDrop);
            Vector2 tip = PetalTip(index, FlowerR);
            Rand.PushState(Gen.HashCombineInt(pawnId, nowTick + index * 31));
            for (int k = 0; k < 3; k++)
            {
                petals.Add(new Petal
                {
                    t0 = nowTick / 60f,
                    pos = new Vector3(c.x + tip.x + Rand.Range(-0.15f, 0.15f), 0f, c.z + tip.y * Depth + Rand.Range(-0.15f, 0.15f)),
                    vel = new Vector3(Rand.Range(-0.3f, 0.3f), 0f, 0f),
                    life = Rand.Range(0.8f, 1.1f),
                    size = Rand.Range(0.16f, 0.22f),
                    angle = Rand.Range(0f, 360f),
                    spin = 150f,
                    frame0 = Rand.Range(0f, AtlasFrames),
                    drag = 0f,
                    fall = 0.45f,
                });
            }
            Rand.PopState();
        }

        internal void OnReleased(int count, int nowTick)
        {
            releaseTick = nowTick;
            released = Mathf.Clamp(count, 0, Tiers);
            charging = false;
            decaying = false;
        }

        internal void OnEmpty(int nowTick)
        {
            if (releaseTick < 0 && emptyTick < 0)
            {
                emptyTick = nowTick;
            }
            charging = false;
            decaying = false;
            tier = 0;
            tierProgress = 0f;
        }

        internal override bool Advance(float deltaSeconds, int nowTick, Map map)
        {
            bool inTailOut = releaseTick >= 0 || emptyTick >= 0;
            if (inTailOut)
            {
                // Keep alive through the post-release / post-empty fade, hovering throw, rings and falling petals.
                LastMaintainTick = nowTick;
            }

            if (!base.Advance(deltaSeconds, nowTick, map))
            {
                return false;
            }

            float vt = VisualClock.Ticks;
            float nowSec = vt / 60f;
            for (int i = petals.Count - 1; i >= 0; i--)
            {
                if (nowSec - petals[i].t0 > petals[i].life)
                {
                    petals.RemoveAt(i);
                }
            }
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                if ((vt - rings[i].tick) / 60f > RingLife)
                {
                    rings.RemoveAt(i);
                }
            }

            if (inTailOut)
            {
                int end = releaseTick >= 0 ? releaseTick : emptyTick;
                if ((vt - end) / 60f > FlowerOut + 0.1f && petals.Count == 0 && rings.Count == 0
                    && (releaseTick < 0 || vt > releaseTick + Verb_ShootFlowerBell.ThrowTicks + 1))
                {
                    return false;
                }
            }

            Count = 0;
            if (Anchor.Pawn != null && Anchor.Pawn.IsHiddenFromPlayer())
            {
                return true;
            }

            Vector3 drawPos = Position;
            Rot4 facing = Anchor.Pawn != null ? Anchor.Pawn.Rotation : Rot4.South;
            BuildGround(drawPos, vt);
            BuildNotes(drawPos, vt);
            BuildRingGlow(drawPos, facing, vt);
            BuildFallingPetals(vt);
            return true;
        }

        private float FlowerFade(float vt)
        {
            float fade = Mathf.Clamp01((vt - startTick) / 60f / FlowerIn);
            int end = releaseTick >= 0 ? releaseTick : emptyTick;
            if (end >= 0)
            {
                fade *= Mathf.Max(0f, 1f - (vt - end) / 60f / FlowerOut);
            }
            return fade;
        }

        private Color DecayingColor()
        {
            bool isDecaying = releaseTick < 0 && decaying;
            return isDecaying ? Grey(color, DecayGrey) : color;
        }

        private float BloomSpike(int lit, float vt)
        {
            if (lit < Tiers || onTick[Tiers - 1] <= int.MinValue)
            {
                return 0f;
            }
            return BloomFlash * Mathf.Exp(-Mathf.Max(0f, vt - onTick[Tiers - 1]) / 60f / BloomFlashDecay);
        }

        private bool PetalGain(int i, float vt, out float gain)
        {
            gain = 0f;
            float fade = FlowerFade(vt);
            if (fade <= 0f)
            {
                return false;
            }
            bool isDecaying = releaseTick < 0 && decaying;
            int lit = LitCount;
            float progress = releaseTick >= 0 ? 0f : tierProgress;
            float bloom = BloomSpike(lit, vt);
            float g;
            if (i < lit)
            {
                g = 1f;
                if (onTick[i] > int.MinValue && vt >= onTick[i])
                {
                    g += LitFlash * Mathf.Exp(-(vt - onTick[i]) / 60f / LitFlashDecay);
                }
            }
            else if (i == lit && !isDecaying && releaseTick < 0)
            {
                g = PetalDim + (PetalCharging - PetalDim) * progress;
            }
            else
            {
                g = PetalDim;
                float off = offTick[i] >= 0 ? (vt - offTick[i]) / 60f : -1f;
                if (off >= 0f && off < 0.15f)
                {
                    g = 1f + 0.6f * (1f - off / 0.15f);
                }
            }
            if (isDecaying)
            {
                g *= DecayDim;
            }
            gain = (g + bloom) * fade * GroundGain;
            return true;
        }

        private void BuildGround(Vector3 drawPos, float vt)
        {
            float fade = FlowerFade(vt);
            if (fade <= 0f)
            {
                return;
            }
            Vector3 c = Centre(drawPos, FlowerDrop);
            Color flowerCol = DecayingColor();
            bool isDecaying = releaseTick < 0 && decaying;
            float spike = BloomSpike(LitCount, vt);

            Emit(c, 0f, 1f, Light(flowerCol, (OutlineBright + spike) * fade * (isDecaying ? DecayDim : 1f)), GroupOutline);

            for (int i = 0; i < Tiers; i++)
            {
                if (PetalGain(i, vt, out float g))
                {
                    Emit(c, 0f, 1f, Light(flowerCol, g), GroupPetalBase + i);
                }
            }

            Emit(c, 0f, 1f, Light(Warm, (1f + spike) * fade * (isDecaying ? DecayDim : 1f) * GroundGain), GroupCenter);
        }

        private void BuildNotes(Vector3 drawPos, float vt)
        {
            float front = AltitudeLayer.MoteOverhead.AltitudeFor() + 0.02f;
            float behind = drawPos.y - 0.05f;
            float seconds = vt / 60f;
            int lit = LitCount;
            Color mainTint = Mix(White, color, 0.18f);
            Color bloomTint = Mix(White, Saturate(color, 1.8f), 0.7f);

            for (int i = 0; i < Tiers; i++)
            {
                if (!HoverState(i, lit, vt, out float alpha, out float scale))
                {
                    continue;
                }
                Vector3 p = HoverPoint(drawPos, i, seconds);
                bool isBehind = Behind(i);
                p.y = isBehind ? behind : front;

                Emit(p, 0f, scale, new Color(mainTint.r, mainTint.g, mainTint.b, alpha), GroupNotes);

                float gain = (isBehind ? HoverBloomBehind : HoverBloom) * alpha;
                Emit(p, 0f, scale, new Color(bloomTint.r * gain, bloomTint.g * gain, bloomTint.b * gain, alpha), GroupNotesBloom);
            }
        }

        private bool HoverState(int i, int lit, float vt, out float alpha, out float scale)
        {
            alpha = 0f;
            scale = 1f;
            bool on = i < lit;
            float off = offTick[i] >= 0 && !on ? (vt - offTick[i]) / 60f : -1f;
            if (!on && (off < 0f || off >= HoverOut))
            {
                return false;
            }
            if (releaseTick >= 0 && vt >= releaseTick + Verb_ShootFlowerBell.ThrowTicks)
            {
                return false;
            }
            float age = onTick[i] > int.MinValue ? (vt - onTick[i]) / 60f : HoverIn;
            float a = Mathf.Clamp01(age / HoverIn);
            alpha = a;
            float e = 1f - (1f - a) * (1f - a);
            scale = 0.5f + 0.5f * e;
            if (off >= 0f)
            {
                float u = off / HoverOut;
                alpha *= 1f - u;
                scale *= 1f + 0.2f * u;
            }
            return alpha > 0.001f;
        }

        private void BuildRingGlow(Vector3 drawPos, Rot4 facing, float vt)
        {
            if (rings.Count == 0)
            {
                return;
            }
            Vector3 m = Muzzle(drawPos, facing);
            Color arcCol = Mix(White, color, 0.6f);
            int ribbonId = 0;

            for (int r = 0; r < rings.Count; r++)
            {
                (int tick, int seed) = rings[r];
                float a = (vt - tick) / 60f;
                if (a < 0f || a >= RingLife)
                {
                    continue;
                }
                float u = a / RingLife;
                float fl = Mathf.Exp(-a / 0.05f);
                EmitRingFlash(m, 0.07f, 30f * fl, White);
                EmitRingFlash(m, 0.16f, 45f * fl, color);

                float e = 1f - (1f - u) * (1f - u);
                float rad = RingR0 + (RingR1 - RingR0) * e;
                float amp = Mathf.Pow(1f - u, 1.5f);
                float baseDeg = 90f + 37f * seed;
                for (int j = 0; j < 3; j++)
                {
                    float centre = (baseDeg + 120f * j) * Mathf.Deg2Rad;
                    const int segments = 10;
                    int arcId = ribbonId++;
                    for (int k = 0; k <= segments; k++)
                    {
                        float f = k / (float)segments - 0.5f;
                        float th = centre + f * RingSpan * Mathf.Deg2Rad;
                        float w = Mathf.Pow(Mathf.Cos(f * Mathf.PI), 2f);
                        Vector3 dir = new(Mathf.Cos(th), 0f, Mathf.Sin(th));
                        Vector3 p = m + dir * rad;
                        int idx = Emit(p, 0f, 1f, Light(arcCol, 1.6f * w * amp), GroupRingArcs);
                        if (idx >= 0)
                        {
                            Particles[idx].Side = dir * (RingWidth * 0.5f);
                            SetChannel(idx, uSlot, 0.5f);
                            SetChannel(idx, ribbonIdSlot, arcId);
                        }
                    }
                }
            }
        }

        private void EmitRingFlash(Vector3 at, float sigma, float amp, Color c)
        {
            float sigmaPx = sigma * PreviewPixelsPerCell;
            float peak = amp / (2f * Mathf.PI * sigmaPx * sigmaPx);
            if (peak < 0.002f)
            {
                return;
            }
            Emit(at, 0f, sigma * 4f, Light(c, peak), GroupRingFlashes);
        }

        private void BuildFallingPetals(float vt)
        {
            if (petals.Count == 0)
            {
                return;
            }
            float t = vt / 60f;
            Color tint = Mix(Color.white, color, 0.3f);
            for (int i = 0; i < petals.Count; i++)
            {
                Petal p = petals[i];
                float a = t - p.t0;
                if (a < 0f || a > p.life)
                {
                    continue;
                }
                float d = p.drag > 0f ? (1f - Mathf.Exp(-p.drag * a)) / p.drag : a;
                Vector3 pos = p.pos + p.vel * d;
                pos.z -= p.fall * a;
                float x = a / p.life;
                float alpha = Mathf.Min(1f, a / 0.05f) * Mathf.Pow(1f - x, 1.2f);
                int frame = Mathf.FloorToInt(p.frame0 + (AtlasFrames - 1) * x);
                frame = ((frame % AtlasFrames) + AtlasFrames) % AtlasFrames;

                int idx = Emit(pos, 0f, p.size, new Color(tint.r, tint.g, tint.b, alpha), GroupFallingPetals);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = p.angle + p.spin * a;
                    SetChannel(idx, frameSlot, frame);
                }
            }
        }

        private static Color Grey(Color c, float k)
        {
            float g = (c.r + c.g + c.b) / 3f;
            return new Color(Mathf.Lerp(c.r, g, k), Mathf.Lerp(c.g, g, k), Mathf.Lerp(c.b, g, k), 1f);
        }

        private static Color Mix(Color a, Color b, float t) =>
            new(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, 1f);

        private static Color Saturate(Color c, float k)
        {
            float g = (c.r + c.g + c.b) / 3f;
            return new Color(
                Mathf.Clamp(g + (c.r - g) * k, 0f, 1.5f),
                Mathf.Clamp(g + (c.g - g) * k, 0f, 1.5f),
                Mathf.Clamp(g + (c.b - g) * k, 0f, 1.5f),
                1f);
        }

        private static Color Light(Color c, float intensity) =>
            new(c.r, c.g, c.b, Mathf.Clamp01(intensity / AlphaScale));
    }
}
