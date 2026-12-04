using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things
{
    /// <summary>
    /// 霜月镜耐久归零碎镜一次性视觉发射器：
    /// - 5.5 格贴地翻涌的干冷寒雾气浪（MX_QH_FrostMist，模式 1，绝不用音爆球）；
    /// - 56 片大小不一的折射冰镜碎片从真实 3D 穹顶球面位置沿法线崩飞并在重力下坠落地面；
    /// - 24 枚被寒气吹散的飘雪雪片向外散开消散。
    /// </summary>
    internal sealed class LunarMirrorShatterEmitter : VfxEmitter
    {
        private const int ShardCount = 56;
        private const int SnowScatterCount = 24;
        private const int GroupShards = 0;
        private const int GroupSnow = 1;

        private const float MistDuration = 1.25f;
        private const float Gravity = 6.2f;
        private const float ShardDrag = 1.75f;
        private const float SnowDrag = 2.4f;

        private struct DomeShard
        {
            public Vector3 start3D; // (x0, z0, h0)
            public Vector3 vel3D;   // (vx, vz, vh)
            public float life;
            public float size;
            public float rot0;
            public float spin;
            public float glintPhase;
        }

        private struct ScatteredSnow
        {
            public Vector3 start3D;
            public Vector2 vel2D;
            public float fallRate;
            public float life;
            public float size;
            public float rot0;
            public float spin;
            public float alpha;
            public bool isHex;
        }

        private int mistQuadSlot;
        private int mistMetaSlot;
        private int mistExtraSlot;

        private Vector3 centerPos;
        private float domeRadius = 4.0f;
        private float domeK = 0.58f;
        private float shatterRadius = 5.5f;
        private float mistSeed;

        private readonly DomeShard[] shards = new DomeShard[ShardCount];
        private readonly ScatteredSnow[] scatteredSnow = new ScatteredSnow[SnowScatterCount];

        internal static void Spawn(Map map, Vector3 center, float domeRadius, float domeK, float shatterRadius)
        {
            MapComponent_VfxEmitterHost host = map?.GetComponent<MapComponent_VfxEmitterHost>();
            if (host == null || VfxDefOf.MX_Vfx_LunarMirrorShatter == null)
            {
                return;
            }

            Vector3 at = center.Yto0();
            VfxEmitterHandle handle = host.Spawn(VfxDefOf.MX_Vfx_LunarMirrorShatter, VfxAnchor.At(at));
            if (host.TryGetEmitter(handle, out LunarMirrorShatterEmitter emitter))
            {
                emitter.Configure(at, domeRadius, domeK, shatterRadius);
            }
        }

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);

            mistQuadSlot = effect.RequireVectorSlot("mistQuad");
            mistMetaSlot = effect.RequireVectorSlot("mistMeta");
            mistExtraSlot = effect.RequireVectorSlot("mistExtra");

            centerPos = position.Yto0();
            domeRadius = 4.0f;
            domeK = 0.58f;
            shatterRadius = 5.5f;

            uint state = (uint)(nowTick * 2654435761u + version * 65537u + 421u);
            mistSeed = (state % 997u) * 0.163f;
            BuildGeometry(state);
        }

        private void Configure(Vector3 center, float radius, float k, float burstRadius)
        {
            centerPos = center.Yto0();
            domeRadius = Mathf.Max(0.5f, radius);
            domeK = Mathf.Max(0.15f, k);
            shatterRadius = Mathf.Max(domeRadius + 0.5f, burstRadius);

            uint state = (uint)(Mathf.RoundToInt(centerPos.x * 131f) ^ (Mathf.RoundToInt(centerPos.z * 257f) << 9) ^ (Find.TickManager?.TicksGame ?? 7));
            mistSeed = (state % 997u) * 0.163f;
            BuildGeometry(state);
        }

        private void BuildGeometry(uint state)
        {
            for (int i = 0; i < ShardCount; i++)
            {
                // 沿 3D 压扁半球壳表面均匀采样碎片起点，外缘稍密让碎壳轮廓一目了然
                float ang = (i / (float)ShardCount) * Mathf.PI * 2f + (NextRand(ref state) - 0.5f) * 0.35f;
                float rFrac = Mathf.Lerp(0.18f, 0.99f, Mathf.Pow(NextRand(ref state), 0.62f));
                float r2D = domeRadius * rFrac;
                float x0 = Mathf.Cos(ang) * r2D;
                float z0 = Mathf.Sin(ang) * r2D;
                float h0 = domeK * Mathf.Sqrt(Mathf.Max(0f, domeRadius * domeRadius - r2D * r2D));

                // 3D 椭球壳外法线
                Vector3 n3 = new Vector3(x0, z0, h0 / (domeK * domeK)).normalized;
                float spd = Mathf.Lerp(2.3f, 5.2f, NextRand(ref state));
                float jitterAng = (NextRand(ref state) - 0.5f) * 0.55f;
                float cj = Mathf.Cos(jitterAng);
                float sj = Mathf.Sin(jitterAng);
                float vx = (n3.x * cj - n3.y * sj) * spd;
                float vz = (n3.x * sj + n3.y * cj) * spd;
                float vh = n3.z * spd * 0.52f + Mathf.Lerp(0.3f, 1.4f, NextRand(ref state));

                // 大块镜片与细碎冰碴混排
                float sizePick = NextRand(ref state);
                float size = sizePick > 0.72f
                    ? Mathf.Lerp(0.32f, 0.48f, NextRand(ref state))
                    : Mathf.Lerp(0.16f, 0.31f, NextRand(ref state));

                shards[i] = new DomeShard
                {
                    start3D = new Vector3(x0, z0, h0),
                    vel3D = new Vector3(vx, vz, vh),
                    life = Mathf.Lerp(0.68f, 1.22f, NextRand(ref state)),
                    size = size,
                    rot0 = NextRand(ref state) * 360f,
                    spin = Mathf.Lerp(-440f, 440f, NextRand(ref state)),
                    glintPhase = NextRand(ref state) * Mathf.PI * 2f,
                };
            }

            for (int i = 0; i < SnowScatterCount; i++)
            {
                float ang = (i / (float)SnowScatterCount) * Mathf.PI * 2f + (NextRand(ref state) - 0.5f) * 0.4f;
                float r2D = domeRadius * Mathf.Lerp(0.12f, 0.88f, Mathf.Sqrt(NextRand(ref state)));
                float x0 = Mathf.Cos(ang) * r2D;
                float z0 = Mathf.Sin(ang) * r2D;
                float h0 = domeK * Mathf.Sqrt(Mathf.Max(0.05f, domeRadius * domeRadius - r2D * r2D)) * NextRand(ref state);
                float outSpd = Mathf.Lerp(1.6f, 3.8f, NextRand(ref state));

                scatteredSnow[i] = new ScatteredSnow
                {
                    start3D = new Vector3(x0, z0, h0),
                    vel2D = new Vector2(Mathf.Cos(ang) * outSpd, Mathf.Sin(ang) * outSpd),
                    fallRate = Mathf.Lerp(0.28f, 0.58f, NextRand(ref state)),
                    life = Mathf.Lerp(0.85f, 1.25f, NextRand(ref state)),
                    size = Mathf.Lerp(0.10f, 0.22f, NextRand(ref state)),
                    rot0 = NextRand(ref state) * 360f,
                    spin = Mathf.Lerp(-90f, 90f, NextRand(ref state)),
                    alpha = Mathf.Lerp(0.50f, 0.80f, NextRand(ref state)),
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

            float age = AgeSeconds;

            // 1) 5.5 格贴地翻涌干冷寒雾气浪（mode 1）
            if (age <= MistDuration)
            {
                float uExp = Mathf.Clamp01(age / 0.92f);
                float ease = 1f - Mathf.Pow(1f - uExp, 3.0f);
                float rNow = Mathf.Lerp(domeRadius * 0.82f, shatterRadius * 1.04f, ease);
                float uFade = Mathf.Clamp01(age / MistDuration);
                float fade = Smooth01(age / 0.08f) * Mathf.Pow(1f - uFade, 1.32f);

                float halfExtent = shatterRadius + 1.5f;
                SetVectorChannel(mistQuadSlot, new Vector4(halfExtent, halfExtent, 0f, 0f));
                SetVectorChannel(mistMetaSlot, new Vector4(rNow, age, fade, 1f));
                SetVectorChannel(mistExtraSlot, new Vector4(0.52f, mistSeed, 0f, 0f));
            }
            else
            {
                SetVectorChannel(mistQuadSlot, Vector4.zero);
            }

            // 2) 56 片 3D 冰镜碎片沿法线爆开并下坠落地
            Count = 0;
            float shardDrag = (1f - Mathf.Exp(-ShardDrag * age)) / ShardDrag;
            for (int i = 0; i < ShardCount; i++)
            {
                DomeShard sh = shards[i];
                if (age >= sh.life)
                {
                    continue;
                }

                float hRaw = sh.start3D.z + sh.vel3D.z * age - 0.5f * Gravity * age * age;
                bool grounded = hRaw <= 0f;
                float h = Mathf.Max(0f, hRaw);

                // 落地后水平滑行减速，模拟碎冰碴砸地停住再化掉的质感
                float effAge = grounded ? Mathf.Min(age, SolveGroundTime(sh.start3D.z, sh.vel3D.z)) : age;
                float horizDrag = grounded
                    ? ((1f - Mathf.Exp(-ShardDrag * effAge)) / ShardDrag) + (age - effAge) * 0.14f
                    : shardDrag;

                float x = sh.start3D.x + sh.vel3D.x * horizDrag;
                float z = sh.start3D.y + sh.vel3D.y * horizDrag;

                float u = age / sh.life;
                float alpha = Smooth01((1f - u) / 0.30f) * 0.95f;
                float rot = grounded ? sh.rot0 + sh.spin * effAge : sh.rot0 + sh.spin * age;
                float glint = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(effAge * 14f + sh.glintPhase));

                Vector3 pos = new(centerPos.x + x, 0f, centerPos.z + z + h);
                int idx = Emit(pos, 0f, sh.size, new Color(glint, 0.95f, 1.00f, alpha), GroupShards);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = rot;
                }
            }

            // 3) 被寒气吹散的飘雪雪片
            float snowDrag = (1f - Mathf.Exp(-SnowDrag * age)) / SnowDrag;
            for (int i = 0; i < SnowScatterCount; i++)
            {
                ScatteredSnow sn = scatteredSnow[i];
                if (age >= sn.life)
                {
                    continue;
                }

                float x = sn.start3D.x + sn.vel2D.x * snowDrag;
                float z = sn.start3D.y + sn.vel2D.y * snowDrag;
                float h = Mathf.Max(0f, sn.start3D.z - sn.fallRate * age);

                float u = age / sn.life;
                float alpha = sn.alpha * Smooth01((1f - u) / 0.45f);
                Color col = sn.isHex
                    ? new Color(0.92f, 0.98f, 1.00f, alpha)
                    : new Color(0.99f, 0.99f, 1.00f, alpha);

                Vector3 pos = new(centerPos.x + x, 0f, centerPos.z + z + h);
                int idx = Emit(pos, 0f, sn.size, col, GroupSnow);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = sn.rot0 + sn.spin * age;
                }
            }

            return true;
        }

        private static float SolveGroundTime(float h0, float vh)
        {
            float disc = vh * vh + 2f * Gravity * Mathf.Max(0f, h0);
            return (vh + Mathf.Sqrt(Mathf.Max(0f, disc))) / Gravity;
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
