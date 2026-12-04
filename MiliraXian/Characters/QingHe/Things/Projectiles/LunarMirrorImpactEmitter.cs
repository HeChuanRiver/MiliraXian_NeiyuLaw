using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things.Projectiles
{
    /// <summary>
    /// 霜月镜反击命中一次性视觉发射器：
    /// 替换原先违和的音爆泡泡，改用局部干冷寒雾团（MX_QH_FrostMist，模式 0）
    /// 与 14 片折射冰晶碎片带重力弧线向外飞溅（MX_QH_IceShard）。
    /// </summary>
    internal sealed class LunarMirrorImpactEmitter : VfxEmitter
    {
        private const int ShardCount = 14;
        private const float MistDuration = 0.65f;
        private const float Gravity = 5.2f;
        private const float DragRate = 2.4f;

        private struct ImpactShard
        {
            public Vector2 dir;
            public float speed;
            public float vh;
            public float life;
            public float size;
            public float rot0;
            public float spin;
            public float glintPhase;
        }

        private int mistQuadSlot;
        private int mistMetaSlot;
        private int mistExtraSlot;

        private Vector3 hitGround;
        private float hitHeight = 0.35f;
        private float mistSeed;
        private readonly ImpactShard[] shards = new ImpactShard[ShardCount];

        internal static void Spawn(Map map, Vector3 groundCenter, float height, Vector3 travelDir)
        {
            MapComponent_VfxEmitterHost host = map?.GetComponent<MapComponent_VfxEmitterHost>();
            if (host == null || VfxDefOf.MX_Vfx_LunarMirrorImpact == null)
            {
                return;
            }

            Vector3 at = groundCenter.Yto0();
            VfxEmitterHandle handle = host.Spawn(VfxDefOf.MX_Vfx_LunarMirrorImpact, VfxAnchor.At(at));
            if (host.TryGetEmitter(handle, out LunarMirrorImpactEmitter emitter))
            {
                emitter.Configure(at, height, travelDir);
            }
        }

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);

            mistQuadSlot = effect.RequireVectorSlot("mistQuad");
            mistMetaSlot = effect.RequireVectorSlot("mistMeta");
            mistExtraSlot = effect.RequireVectorSlot("mistExtra");

            hitGround = position.Yto0();
            hitHeight = 0.35f;
            uint state = (uint)(nowTick * 2654435761u + version * 40503u + 131u);
            mistSeed = (state % 997u) * 0.191f;
            BuildShards(Vector3.forward, state);
        }

        private void Configure(Vector3 groundCenter, float height, Vector3 travelDir)
        {
            hitGround = groundCenter.Yto0();
            hitHeight = Mathf.Max(0.1f, height);
            uint state = (uint)(Mathf.RoundToInt(hitGround.x * 73f) ^ (Mathf.RoundToInt(hitGround.z * 137f) << 11) ^ (Find.TickManager?.TicksGame ?? 1));
            mistSeed = (state % 997u) * 0.191f;
            BuildShards(travelDir, state);
        }

        private void BuildShards(Vector3 travelDir, uint state)
        {
            Vector2 fwd = new(travelDir.x, travelDir.z);
            if (fwd.sqrMagnitude < 1e-5f)
            {
                fwd = Vector2.up;
            }
            else
            {
                fwd.Normalize();
            }

            for (int i = 0; i < ShardCount; i++)
            {
                float ang = (i / (float)ShardCount) * Mathf.PI * 2f + (NextRand(ref state) - 0.5f) * 0.42f;
                Vector2 radial = new(Mathf.Cos(ang), Mathf.Sin(ang));
                // 略微顺着命中方向前冲的碎冰分布
                Vector2 dir = (radial + fwd * 0.35f).normalized;

                shards[i] = new ImpactShard
                {
                    dir = dir,
                    speed = Mathf.Lerp(1.6f, 4.4f, NextRand(ref state)),
                    vh = Mathf.Lerp(0.6f, 2.3f, NextRand(ref state)),
                    life = Mathf.Lerp(0.36f, 0.64f, NextRand(ref state)),
                    size = Mathf.Lerp(0.13f, 0.27f, NextRand(ref state)),
                    rot0 = NextRand(ref state) * 360f,
                    spin = Mathf.Lerp(-480f, 480f, NextRand(ref state)),
                    glintPhase = NextRand(ref state) * Mathf.PI * 2f,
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

            // 1) 局部干冷寒雾团（mode 0）
            if (age <= MistDuration)
            {
                float u = Mathf.Clamp01(age / MistDuration);
                float ease = 1f - Mathf.Pow(1f - u, 2.6f);
                float rNow = Mathf.Lerp(0.32f, 1.32f, ease);
                float fade = Smooth01(age / 0.05f) * Mathf.Pow(1f - u, 1.35f);
                SetVectorChannel(mistQuadSlot, new Vector4(1.9f, 1.9f, 0f, 0f));
                SetVectorChannel(mistMetaSlot, new Vector4(rNow, age, fade, 0f));
                SetVectorChannel(mistExtraSlot, new Vector4(0.42f, mistSeed, 0f, 0f));
            }
            else
            {
                SetVectorChannel(mistQuadSlot, Vector4.zero);
            }

            // 2) 14 片折射碎冰带重力弧线飞溅
            Count = 0;
            float drag = (1f - Mathf.Exp(-DragRate * age)) / DragRate;
            for (int i = 0; i < ShardCount; i++)
            {
                ImpactShard sh = shards[i];
                if (age >= sh.life)
                {
                    continue;
                }

                float ox = sh.dir.x * sh.speed * drag;
                float oz = sh.dir.y * sh.speed * drag;
                float h = Mathf.Max(0f, hitHeight + sh.vh * age - 0.5f * Gravity * age * age);

                float u = age / sh.life;
                float alpha = Smooth01((1f - u) / 0.32f) * 0.94f;
                float glint = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(age * 16f + sh.glintPhase));

                Vector3 pos = new(hitGround.x + ox, 0f, hitGround.z + oz + h);
                int idx = Emit(pos, 0f, sh.size, new Color(glint, 0.95f, 1.00f, alpha), particleGroup: 0);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = sh.rot0 + sh.spin * age;
                }
            }

            return true;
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
