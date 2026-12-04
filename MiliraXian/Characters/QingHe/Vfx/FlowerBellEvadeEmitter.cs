using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Vfx
{
    /// <summary>
    /// Ranged-evade liquid dispersion: the pawn snapshot bursts into flowing water along the
    /// incoming projectile's travel direction while flinging out small droplets, drifts briefly,
    /// then pulls both the water silhouette and droplets smoothly back into her solid form.
    /// Releases its <see cref="GameComponent_MxVfxCaptures"/> handle and render-hide registration
    /// in <see cref="OnRelease"/>.
    /// </summary>
    internal sealed class FlowerBellEvadeEmitter : VfxEmitter
    {
        private const int GroupSnapshot = 0;
        private const int GroupDroplets = 1;

        private const float BurstDuration = 0.24f;
        private const float FloatDuration = 0.14f;
        private const float ReformDuration = 0.30f;
        private const float HoldSolidTail = 0.04f;
        private const float TotalDuration = BurstDuration + FloatDuration + ReformDuration + HoldSolidTail;
        private const float DropletPeakTime = 0.28f;
        private const int DropletCount = 11;

        private static readonly Color WaterTintA = new(0.92f, 0.98f, 1.00f, 1f);
        private static readonly Color WaterTintB = new(1.00f, 0.93f, 0.98f, 1f);

        private static readonly Dictionary<int, int> ActiveSnapshots = new();

        private struct Droplet
        {
            public Vector2 startOffset;
            public Vector2 splashOffset;
            public Vector2 curveOffset;
            public float size;
            public float peakDelay;
            public Color color;
        }

        private readonly Droplet[] droplets = new Droplet[DropletCount];

        private int snapshotSlot = -1;
        private int impactDirSlot = -1;
        private int waterParamsSlot = -1;

        private Pawn targetPawn;
        private int pawnId;
        private int captureId;
        private float seed;
        private Vector2 impactDir;
        private bool hiddenRegistered;
        private bool captureAttempted;
        private bool startedAnim;
        private float animTime;

        internal static bool IsBodyHidden(Pawn pawn)
        {
            return pawn != null
                && ActiveSnapshots.TryGetValue(pawn.thingIDNumber, out int count)
                && count > 0;
        }

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);
            snapshotSlot = effect.RequireTextureSlot("snapshot");
            impactDirSlot = effect.RequireVectorSlot("impactDir");
            waterParamsSlot = effect.RequireVectorSlot("waterParams");
            targetPawn = null;
            pawnId = 0;
            captureId = 0;
            seed = 0f;
            impactDir = Vector2.right;
            hiddenRegistered = false;
            captureAttempted = false;
            startedAnim = false;
            animTime = 0f;
        }

        /// <summary>
        /// Configures the liquid evade visual for <paramref name="defender"/>. Snapshot capture and
        /// body hiding happen lazily on the first <see cref="Advance"/> call inside MapComponentUpdate
        /// so the solid starting frame is never skipped by Tick-to-Update delta time.
        /// </summary>
        internal bool Setup(Pawn defender, Vector2 projectileTravelDir)
        {
            ReleaseExternalState();

            if (defender == null || defender.Destroyed || !defender.Spawned)
            {
                return false;
            }

            targetPawn = defender;
            pawnId = defender.thingIDNumber;
            int nowTick = Find.TickManager?.TicksGame ?? 0;
            int rngSeed = Gen.HashCombineInt(pawnId, nowTick * 31 + 17);
            seed = (Mathf.Abs(rngSeed) % 1000) * 0.37f;
            impactDir = projectileTravelDir.sqrMagnitude > 1e-4f ? projectileTravelDir.normalized : Vector2.right;
            BuildDroplets(rngSeed);

            SetVectorChannel(impactDirSlot, new Vector4(impactDir.x, impactDir.y, 0f, 0f));
            return true;
        }

        internal override bool Advance(float deltaSeconds, int nowTick, Map map)
        {
            if (!base.Advance(deltaSeconds, nowTick, map))
            {
                return false;
            }

            bool hidden = Anchor.Pawn != null && Anchor.Pawn.IsHiddenFromPlayer();
            if (!captureAttempted)
            {
                captureAttempted = true;
                if (targetPawn == null || targetPawn.Destroyed || !targetPawn.Spawned)
                {
                    return false;
                }
                captureId = GameComponent_MxVfxCaptures.Request(targetPawn, targetPawn.Rotation);
                if (captureId <= 0 || !GameComponent_MxVfxCaptures.TryGetTexture(captureId, out RenderTexture firstShot))
                {
                    return false;
                }

                // Only hide the real body once a valid snapshot texture is ready, and hold animTime = 0
                // for this first drawn frame so the transition starts smoothly from solid form.
                RegisterHidden();
                startedAnim = true;
                animTime = 0f;
                SetTextureChannel(snapshotSlot, firstShot);
                WriteVisuals(0f, hidden);
                return true;
            }

            if (!startedAnim)
            {
                return false;
            }

            animTime += deltaSeconds;
            if (animTime >= TotalDuration)
            {
                return false;
            }
            if (captureId <= 0 || !GameComponent_MxVfxCaptures.TryGetTexture(captureId, out RenderTexture shot))
            {
                return false;
            }

            SetTextureChannel(snapshotSlot, shot);
            WriteVisuals(animTime, hidden);
            return true;
        }

        protected override void OnRelease()
        {
            ReleaseExternalState();
        }

        private void BuildDroplets(int rngSeed)
        {
            Vector2 perp = new(-impactDir.y, impactDir.x);
            Rand.PushState(rngSeed);
            for (int i = 0; i < DropletCount; i++)
            {
                // Spread droplets in a lively fan along the projectile's splash direction, with two side wake drops.
                float spreadDeg = i < 2
                    ? (i == 0 ? 1f : -1f) * Rand.Range(65f, 95f)
                    : Rand.Range(-55f, 55f);
                float rad = spreadDeg * Mathf.Deg2Rad;
                float c = Mathf.Cos(rad);
                float s = Mathf.Sin(rad);
                Vector2 dir = impactDir * c + perp * s;

                float dist = i < 2 ? Rand.Range(0.42f, 0.68f) : Rand.Range(0.50f, 0.96f);
                float curve = Rand.Range(-0.16f, 0.16f);
                float tintMix = Rand.Value;

                droplets[i] = new Droplet
                {
                    startOffset = new Vector2(Rand.Range(-0.20f, 0.20f), Rand.Range(-0.22f, 0.22f)),
                    splashOffset = dir * dist,
                    curveOffset = new Vector2(-dir.y, dir.x) * curve,
                    size = Rand.Range(0.075f, 0.125f),
                    peakDelay = Rand.Range(-0.03f, 0.04f),
                    color = Color.Lerp(WaterTintA, WaterTintB, tintMix),
                };
            }
            Rand.PopState();
        }

        private void WriteVisuals(float t, bool hidden)
        {
            float disperse;
            float reformGlint = 0f;
            float floatEnd = BurstDuration + FloatDuration;
            float reformEnd = floatEnd + ReformDuration;
            if (t < BurstDuration)
            {
                float u = Mathf.Clamp01(t / BurstDuration);
                disperse = u * u * (3f - 2f * u);
            }
            else if (t < floatEnd)
            {
                float u = (t - BurstDuration) / FloatDuration;
                // Gentle weightless carry-through at the apex so the water never snaps backward abruptly.
                disperse = 1f + 0.04f * Mathf.Sin(u * Mathf.PI);
            }
            else if (t < reformEnd)
            {
                float u = Mathf.Clamp01((t - floatEnd) / ReformDuration);
                float smooth = u * u * (3f - 2f * u);
                disperse = 1f - smooth;
                // Gentle water-close sheen near the end of reform, fading cleanly to 0 before the solid tail.
                reformGlint = Mathf.Sin(Mathf.Clamp01((u - 0.55f) / 0.45f) * Mathf.PI) * 0.45f;
            }
            else
            {
                // Brief calm solid tail at k = 0 so handoff back to the live pawn renderer has zero pop.
                disperse = 0f;
            }

            SetVectorChannel(waterParamsSlot, new Vector4(disperse, t, seed, reformGlint));

            Count = 0;
            if (hidden)
            {
                return;
            }

            Emit(Position, lifetimeSeconds: 0f, size: 1f, Color.white, GroupSnapshot);

            // Water droplets burst outward along the impact path, curve gently, then turn and pull back into the pawn.
            for (int i = 0; i < DropletCount; i++)
            {
                Droplet d = droplets[i];
                float peak = Mathf.Clamp(DropletPeakTime + d.peakDelay, 0.20f, 0.36f);
                Vector2 offset = EvaluateDropletOffset(d, t, peak, out float alpha, out float scale);
                if (alpha <= 0.02f)
                {
                    continue;
                }

                // Sample velocity direction via tiny finite difference so the teardrop nose always leads its flight.
                float probeT = Mathf.Min(reformEnd - 0.01f, t + 0.015f);
                Vector2 nextOffset = EvaluateDropletOffset(d, probeT, peak, out _, out _);
                Vector2 vel = nextOffset - offset;
                if (vel.sqrMagnitude <= 1e-6f)
                {
                    vel = t < peak ? d.splashOffset : -d.splashOffset;
                }

                Vector3 pos = new(Position.x + offset.x, Position.y, Position.z + offset.y);
                Color col = new(d.color.r, d.color.g, d.color.b, alpha);
                int idx = Emit(pos, lifetimeSeconds: 0f, size: d.size * scale, col, GroupDroplets);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = Mathf.Atan2(-vel.x, vel.y) * Mathf.Rad2Deg;
                }
            }
        }

        private static Vector2 EvaluateDropletOffset(in Droplet d, float t, float peak, out float alpha, out float scale)
        {
            float returnEnd = BurstDuration + FloatDuration + ReformDuration;
            float outFrac;
            float curveWeight;
            if (t < peak)
            {
                float u = Mathf.Clamp01(t / peak);
                outFrac = u * u * (3f - 2f * u);
                curveWeight = Mathf.Sin(u * Mathf.PI * 0.5f);
                alpha = Mathf.Clamp01(t / 0.055f);
                scale = Mathf.Lerp(0.72f, 1.0f, outFrac);
            }
            else if (t < returnEnd)
            {
                float u = Mathf.Clamp01((t - peak) / Mathf.Max(0.05f, returnEnd - peak));
                float pull = u * u * (3f - 2f * u);
                outFrac = 1f - pull;
                curveWeight = Mathf.Sin((1f - u) * Mathf.PI * 0.5f) * (1f - u);
                alpha = 1f - Mathf.Clamp01((u - 0.72f) / 0.28f);
                scale = Mathf.Lerp(1.0f, 0.42f, pull);
            }
            else
            {
                outFrac = 0f;
                curveWeight = 0f;
                alpha = 0f;
                scale = 0.42f;
            }
            return d.startOffset * Mathf.Lerp(0.35f, 1f, outFrac)
                + d.splashOffset * outFrac
                + d.curveOffset * curveWeight;
        }

        private void RegisterHidden()
        {
            if (hiddenRegistered)
            {
                return;
            }
            ActiveSnapshots.TryGetValue(pawnId, out int count);
            ActiveSnapshots[pawnId] = count + 1;
            hiddenRegistered = true;
        }

        private void ReleaseExternalState()
        {
            if (hiddenRegistered)
            {
                if (ActiveSnapshots.TryGetValue(pawnId, out int count))
                {
                    if (count <= 1)
                    {
                        ActiveSnapshots.Remove(pawnId);
                    }
                    else
                    {
                        ActiveSnapshots[pawnId] = count - 1;
                    }
                }
                hiddenRegistered = false;
            }
            if (captureId > 0)
            {
                GameComponent_MxVfxCaptures.Release(captureId);
                captureId = 0;
            }
            targetPawn = null;
            pawnId = 0;
            captureAttempted = false;
            startedAnim = false;
            animTime = 0f;
        }
    }

    /// <summary>Hides the real pawn body while an evade snapshot emitter stands in for it.</summary>
    [HarmonyPatch(typeof(PawnRenderer), nameof(PawnRenderer.RenderPawnAt))]
    internal static class Patch_PawnRenderer_EvadeHide
    {
        private static readonly AccessTools.FieldRef<PawnRenderer, Pawn> PawnRef =
            AccessTools.FieldRefAccess<PawnRenderer, Pawn>("pawn");

        [HarmonyPriority(Priority.First - 1)] // just after the mirror hide patch
        private static bool Prefix(PawnRenderer __instance)
        {
            // Never hide the body while a snapshot is being baked: the render would come out empty.
            return GameComponent_MxVfxCaptures.IsCapturing
                || !FlowerBellEvadeEmitter.IsBodyHidden(PawnRef(__instance));
        }
    }
}
