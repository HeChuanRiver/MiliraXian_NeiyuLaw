using System.Collections.Generic;
using MiliraXian.Characters.Common.Vfx.Emitter;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things
{
    /// <summary>
    /// 霜月镜主视觉发射器：
    /// - 地面接触圆白霜与底脚六角雪花装饰（MX_QH_LunarMirrorGround，模式 0，抓屏前）；
    /// - 3D 微雾面冰穹顶折射、大块切面、残血内折裂纹与局部 3D 受击蛛网裂（MX_QH_LunarMirrorDome）；
    /// - 穹顶内部持续慢速飘雪（38 枚，下落速度 0.18–0.34 格/秒，柔和摆动，不发光）；
    /// - 受击时从 3D 撞击点局部崩落的折射碎冰屑（不画跨球光波）。
    /// </summary>
    internal sealed class LunarMirrorEmitter : VfxEmitter
    {
        private const int SnowCount = 38;
        private const int MaxImpactSlots = 3;
        private const int MaxImpactShards = 36;
        private const float ImpactCrackDuration = 0.44f;

        private const int GroupSnow = 0;
        private const int GroupImpactShards = 1;

        private struct SnowSeed
        {
            public float angle0;
            public float radFrac;
            public float heightPhase;
            public float fallSpeed;
            public float swirlSpeed;
            public float swayAmp;
            public float swayFreq;
            public float size;
            public float rot0;
            public float spin;
            public float alpha;
            public bool isHex;
        }

        private struct ImpactRecord
        {
            public Vector3 local3D; // (ix, iz, ih)
            public float spawnAge;
            public bool active;
        }

        private struct ChipShard
        {
            public float spawnAge;
            public float life;
            public Vector3 start3D; // (ix, iz, ih)
            public Vector3 vel3D;   // (vx, vz, vh)
            public float rot0;
            public float spin;
            public float size;
            public float glintPhase;
        }

        private CompLunarMirrorShield shield;
        private float mirrorSeed;
        private uint rngState;

        private int groundQuadSlot;
        private int groundMetaSlot;
        private int groundFrostParamsSlot;
        private int domeQuadSlot;
        private int domeMetaSlot;
        private int domeStateSlot;
        private int domeCamSlot;
        private int domeLightSlot;
        private int domeSkySlot;
        private int impact0Slot;
        private int impact1Slot;
        private int impact2Slot;

        private readonly SnowSeed[] snowSeeds = new SnowSeed[SnowCount];
        private readonly ImpactRecord[] impacts = new ImpactRecord[MaxImpactSlots];
        private readonly List<ChipShard> impactShards = new(MaxImpactShards);
        private int nextImpactSlot;

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);

            groundQuadSlot = effect.RequireVectorSlot("groundQuad");
            groundMetaSlot = effect.RequireVectorSlot("groundMeta");
            groundFrostParamsSlot = effect.RequireVectorSlot("groundFrostParams");
            domeQuadSlot = effect.RequireVectorSlot("domeQuad");
            domeMetaSlot = effect.RequireVectorSlot("domeMeta");
            domeStateSlot = effect.RequireVectorSlot("domeState");
            domeCamSlot = effect.RequireVectorSlot("domeCam");
            domeLightSlot = effect.RequireVectorSlot("domeLight");
            domeSkySlot = effect.RequireVectorSlot("domeSky");
            impact0Slot = effect.RequireVectorSlot("impact0");
            impact1Slot = effect.RequireVectorSlot("impact1");
            impact2Slot = effect.RequireVectorSlot("impact2");

            shield = anchor.Kind == VfxAnchorKind.ThingComp ? anchor.Comp as CompLunarMirrorShield : null;

            uint seed = shield?.parent != null
                ? (uint)(shield.parent.thingIDNumber * 2654435761u + 919u)
                : 731921u;
            rngState = seed ^ 0x51a7b3u;
            mirrorSeed = (seed % 997u) * 0.173f;

            for (int i = 0; i < MaxImpactSlots; i++)
            {
                impacts[i] = default;
            }
            nextImpactSlot = 0;
            impactShards.Clear();

            BuildSnowSeeds(seed);
        }

        internal void NotifyImpact(Vector3 local3D, Vector2 outwardDir)
        {
            float nowAge = shield != null ? shield.AgeSeconds : AgeSeconds;
            impacts[nextImpactSlot] = new ImpactRecord
            {
                local3D = local3D,
                spawnAge = nowAge,
                active = true,
            };
            nextImpactSlot = (nextImpactSlot + 1) % MaxImpactSlots;

            Vector2 out2 = outwardDir.sqrMagnitude > 1e-4f ? outwardDir.normalized : Vector2.right;
            Vector2 tangent = new(-out2.y, out2.x);

            const int burst = 10;
            for (int i = 0; i < burst; i++)
            {
                if (impactShards.Count >= MaxImpactShards)
                {
                    impactShards.RemoveAt(0);
                }

                float spread = (NextRand(ref rngState) - 0.5f) * 2.1f;
                float outSpd = Mathf.Lerp(1.6f, 3.8f, NextRand(ref rngState));
                float tanSpd = spread * Mathf.Lerp(0.8f, 2.0f, NextRand(ref rngState));
                Vector2 vHoriz = out2 * outSpd + tangent * tanSpd;
                float vh = Mathf.Lerp(0.4f, 2.0f, NextRand(ref rngState));

                impactShards.Add(new ChipShard
                {
                    spawnAge = nowAge,
                    life = Mathf.Lerp(0.32f, 0.54f, NextRand(ref rngState)),
                    start3D = local3D,
                    vel3D = new Vector3(vHoriz.x, vHoriz.y, vh),
                    rot0 = NextRand(ref rngState) * 360f,
                    spin = Mathf.Lerp(-420f, 420f, NextRand(ref rngState)),
                    size = Mathf.Lerp(0.11f, 0.24f, NextRand(ref rngState)),
                    glintPhase = NextRand(ref rngState) * Mathf.PI * 2f,
                });
            }
        }

        private void BuildSnowSeeds(uint state)
        {
            for (int i = 0; i < SnowCount; i++)
            {
                float rRand = NextRand(ref state);
                snowSeeds[i] = new SnowSeed
                {
                    angle0 = (i / (float)SnowCount) * Mathf.PI * 2f + (NextRand(ref state) - 0.5f) * 0.45f,
                    radFrac = Mathf.Lerp(0.10f, 0.91f, Mathf.Sqrt(rRand)),
                    heightPhase = NextRand(ref state),
                    fallSpeed = Mathf.Lerp(0.18f, 0.34f, NextRand(ref state)),
                    swirlSpeed = Mathf.Lerp(-0.08f, 0.08f, NextRand(ref state)),
                    swayAmp = Mathf.Lerp(0.08f, 0.20f, NextRand(ref state)),
                    swayFreq = Mathf.Lerp(0.65f, 1.25f, NextRand(ref state)),
                    size = Mathf.Lerp(0.09f, 0.21f, NextRand(ref state)),
                    rot0 = NextRand(ref state) * 360f,
                    spin = Mathf.Lerp(-16f, 16f, NextRand(ref state)),
                    alpha = Mathf.Lerp(0.46f, 0.78f, NextRand(ref state)),
                    isHex = (i % 3) == 0,
                };
            }
        }

        internal override bool Advance(float deltaSeconds, int nowTick, Map map)
        {
            if (!base.Advance(deltaSeconds, nowTick, map))
            {
                return false;
            }

            CompLunarMirrorShield owner = shield;
            if (owner == null || owner.parent == null || owner.parent.Destroyed || owner.parent.Map != map)
            {
                return false;
            }

            float radius = Mathf.Max(0.5f, owner.CurrentRadius);
            float k = owner.DomeHeightRatio;
            float t = owner.AgeSeconds;
            float remaining = owner.RemainingSeconds;
            bool shattering = owner.IsShattering;

            float fadeOut = shattering ? 1f : Smooth01(remaining / 0.75f);
            float groundEnv = Smooth01(t / 0.45f) * fadeOut;
            float domeEnv = Smooth01((t - 0.05f) / 0.42f) * fadeOut;
            float snowEnv = Smooth01((t - 0.18f) / 0.50f) * fadeOut;

            // 1) 地面白霜底脚（mode 0：内侧收回到 0.90 格、外侧保持 0.28 格轻溢霜）
            float groundHalf = radius + 1.4f;
            SetVectorChannel(groundQuadSlot, new Vector4(groundHalf, groundHalf, 0f, 0f));
            SetVectorChannel(groundMetaSlot, new Vector4(radius, groundEnv, t, mirrorSeed));
            SetVectorChannel(groundFrostParamsSlot, new Vector4(0f, 0.56f, 0.90f, 0.28f));

            // 2) 3D 完整冰穹顶 + 实时相机视差、游戏时间天体光源与天色（驱动 SSR 与随镜头滑动的高光虹彩）
            Vector3 origin = new(owner.parent.Position.x + 0.5f, 0f, owner.parent.Position.z + 0.5f);
            float extraTop = radius * (Mathf.Sqrt(1f + k * k) - 1f) + 0.45f;
            SetVectorChannel(domeQuadSlot, new Vector4(radius + 1.95f, radius + 1.95f, extraTop, 0f));
            SetVectorChannel(domeMetaSlot, new Vector4(radius, k, domeEnv, mirrorSeed));
            SetVectorChannel(domeStateSlot, new Vector4(owner.DamageFraction, owner.ShatterWindupFraction, 1.0f, 0f));

            UpdateCameraAndSkyChannels(map, origin);

            // 3) 局部 3D 受击点（最多 3 处）
            SetVectorChannel(impact0Slot, PackImpact(0, t));
            SetVectorChannel(impact1Slot, PackImpact(1, t));
            SetVectorChannel(impact2Slot, PackImpact(2, t));

            // 4) 重建粒子：穹顶内慢速飘雪 + 受击局部碎冰屑
            Count = 0;
            BuildSnowParticles(origin, radius, k, t, snowEnv);
            BuildImpactShardParticles(origin, t);

            return true;
        }

        private void UpdateCameraAndSkyChannels(Map map, Vector3 origin)
        {
            // 相机相对冰穹中心的远距正交偏移（轻微带动天光弧与 SSR 倒影移动，不会像贴脸点光源一样大幅甩动）
            Vector4 camVec = new(0f, 0f, 48f, 16f);
            Camera cam = Find.Camera;
            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                float ortho = Mathf.Max(4f, cam.orthographicSize);
                float eyeHeight = Mathf.Clamp(ortho * 2.6f, 36f, 92f);
                camVec = new Vector4(camPos.x - origin.x, camPos.z - origin.z, eyeHeight, ortho);
            }
            SetVectorChannel(domeCamSlot, camVec);

            // 按游戏内实时时间解算太阳/月亮光照方向与当前天色
            Vector3 lightDir = new Vector3(-0.56f, 0.42f, 0.71f).normalized;
            float lightStrength = 0.85f;
            Color skyCol = new(0.84f, 0.92f, 1.00f, 1f);
            float skyGlow = 1f;

            if (map != null)
            {
                GenCelestial.LightInfo info = GenCelestial.GetLightSourceInfo(map, GenCelestial.LightType.Shadow);
                float horizLen = info.vector.magnitude;
                float elevZ = Mathf.Lerp(13.5f, 4.6f, Mathf.Clamp01(horizLen / 16f));
                Vector3 rawDir = new(-info.vector.x, -info.vector.y, elevZ);
                if (rawDir.sqrMagnitude > 1e-4f)
                {
                    lightDir = rawDir.normalized;
                }
                lightStrength = Mathf.Clamp(Mathf.Max(0.45f, info.intensity), 0.45f, 1.15f);

                if (map.skyManager != null)
                {
                    SkyTarget curSky = map.skyManager.CurSky;
                    skyCol = curSky.colors.sky;
                    skyGlow = Mathf.Clamp01(curSky.glow);
                }
            }

            SetVectorChannel(domeLightSlot, new Vector4(lightDir.x, lightDir.y, lightDir.z, lightStrength));
            SetVectorChannel(domeSkySlot, new Vector4(skyCol.r, skyCol.g, skyCol.b, skyGlow));
        }

        private Vector4 PackImpact(int index, float nowAge)
        {
            ImpactRecord rec = impacts[index];
            if (!rec.active)
            {
                return new Vector4(0f, 0f, 0f, -1f);
            }
            float age = nowAge - rec.spawnAge;
            if (age < 0f || age > ImpactCrackDuration)
            {
                impacts[index].active = false;
                return new Vector4(0f, 0f, 0f, -1f);
            }
            return new Vector4(rec.local3D.x, rec.local3D.y, rec.local3D.z, age);
        }

        private void BuildSnowParticles(Vector3 origin, float radius, float k, float t, float snowEnv)
        {
            if (snowEnv <= 0.005f)
            {
                return;
            }

            float maxRad = Mathf.Max(0.4f, radius - 0.32f);
            for (int i = 0; i < SnowCount; i++)
            {
                SnowSeed s = snowSeeds[i];
                float rBase = s.radFrac * maxRad;
                float maxH = k * Mathf.Sqrt(Mathf.Max(0.08f, radius * radius - rBase * rBase));
                float cycleH = Mathf.Max(0.75f, maxH);

                float uH = Mathf.Repeat(s.heightPhase + (t * s.fallSpeed) / cycleH, 1f);
                float h = maxH * (1f - uH);

                float ang = s.angle0 + t * s.swirlSpeed;
                float swayPhase = t * s.swayFreq + s.heightPhase * Mathf.PI * 2f;
                float ox = Mathf.Cos(ang) * rBase + s.swayAmp * Mathf.Sin(swayPhase);
                float oz = Mathf.Sin(ang) * rBase + s.swayAmp * 0.55f * Mathf.Cos(swayPhase * 0.82f + s.angle0);

                // 确保柔和摆动后的雪花不越出冰穹水平圆外
                float dist2 = ox * ox + oz * oz;
                if (dist2 > maxRad * maxRad)
                {
                    float scale = maxRad / Mathf.Sqrt(dist2);
                    ox *= scale;
                    oz *= scale;
                }

                float fadeTop = Smooth01(uH / 0.14f);
                float fadeBot = Smooth01((1f - uH) / 0.18f);
                float alpha = s.alpha * fadeTop * fadeBot * snowEnv;
                if (alpha <= 0.008f)
                {
                    continue;
                }

                // r < 0.96 触发六角小雪片，>= 0.96 为柔白雪絮
                Color col = s.isHex
                    ? new Color(0.92f, 0.98f, 1.00f, alpha)
                    : new Color(0.99f, 0.99f, 1.00f, alpha);

                Vector3 pos = new(origin.x + ox, 0f, origin.z + oz + h);
                int idx = Emit(pos, 0f, s.size, col, GroupSnow);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = s.rot0 + t * s.spin;
                }
            }
        }

        private void BuildImpactShardParticles(Vector3 origin, float t)
        {
            const float dragRate = 2.6f;
            const float gravity = 5.4f;

            for (int i = impactShards.Count - 1; i >= 0; i--)
            {
                ChipShard sh = impactShards[i];
                float age = t - sh.spawnAge;
                if (age < 0f || age >= sh.life)
                {
                    impactShards.RemoveAt(i);
                    continue;
                }

                float drag = (1f - Mathf.Exp(-dragRate * age)) / dragRate;
                float x = sh.start3D.x + sh.vel3D.x * drag;
                float z = sh.start3D.y + sh.vel3D.y * drag;
                float h = Mathf.Max(0f, sh.start3D.z + sh.vel3D.z * age - 0.5f * gravity * age * age);

                float u = age / sh.life;
                float alpha = Smooth01((1f - u) / 0.35f) * 0.92f;
                float rot = sh.rot0 + sh.spin * age;
                float glint = 0.48f + 0.52f * Mathf.Abs(Mathf.Sin(age * 16f + sh.glintPhase));

                Vector3 pos = new(origin.x + x, 0f, origin.z + z + h);
                int idx = Emit(pos, 0f, sh.size, new Color(glint, 0.95f, 1.00f, alpha), GroupImpactShards);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = rot;
                }
            }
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
