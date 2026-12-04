using System.Collections.Generic;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things.Projectiles
{
    /// <summary>
    /// 霜月镜反击折射半光束发射器：
    /// - 沿飞行方向拉伸旋转的凸镜折射半光束（MX_QH_FrostSemiBeam，主折射 + 克制 bloomOnly 两笔共享组 0）；
    /// - 沿途散落 4–6 枚细小折射冰屑（MX_QH_IceShard，组 1）；
    /// - 命中后平滑收尾，等待尾端与冰屑自然消散后回收。
    /// </summary>
    internal sealed class LunarMirrorBoltEmitter : VfxEmitter
    {
        private const int GroupBeam = 0;
        private const int GroupTrailShards = 1;

        private const float FullBeamLength = 3.4f;
        private const float ImpactFadeSeconds = 0.08f;
        private const float ShardIntervalSeconds = 0.032f;
        private const int MaxTrailShards = 8;

        private struct TrailShard
        {
            public float spawnAge;
            public float life;
            public Vector3 pos;
            public Vector3 vel;
            public float size;
            public float rot0;
            public float spin;
            public float glintPhase;
        }

        private readonly List<TrailShard> trailShards = new(MaxTrailShards);

        private Vector3 startPos;
        private Vector3 prevPos;
        private Vector3 currPos;
        private int prevTick;
        private int currTick;
        private Vector3 heading;
        private int startTick;
        private int impactTick;
        private bool ended;
        private bool configured;
        private uint rngState;
        private int nextShardSlot;

        private bool Flying => impactTick < 0 && !ended;

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);

            trailShards.Clear();
            startPos = position.Yto0();
            prevPos = startPos;
            currPos = startPos;
            prevTick = nowTick;
            currTick = nowTick;
            heading = Vector3.forward;
            startTick = nowTick;
            impactTick = -1;
            ended = false;
            configured = false;
            rngState = 197431u;
            nextShardSlot = 0;
        }

        internal void Configure(Vector3 initialPos, Vector3 initialDir, int seed, int nowTick)
        {
            Vector3 p = initialPos.Yto0();
            startPos = p;
            prevPos = p;
            currPos = p;
            prevTick = nowTick;
            currTick = nowTick;
            startTick = nowTick;
            heading = initialDir.sqrMagnitude > 1e-6f ? initialDir.Yto0().normalized : Vector3.forward;
            rngState = (uint)(seed * 1664525 + 1013904223) ^ 0x2f91c3u;
            nextShardSlot = 0;
            configured = true;

            Rebuild(VisualClock.Ticks);
        }

        internal void UpdateHead(Vector3 pos, int tick)
        {
            Vector3 p = pos.Yto0();
            if (tick > currTick)
            {
                Vector3 delta = p - currPos;
                if (delta.sqrMagnitude > 1e-6f)
                {
                    heading = delta.normalized;
                }
                prevPos = currPos;
                prevTick = currTick;
                currPos = p;
                currTick = tick;
                SpawnTrailShards(p, tick);
            }
            else
            {
                currPos = p;
            }
        }

        internal void OnImpact(Vector3 at, int tick)
        {
            if (impactTick >= 0)
            {
                return;
            }
            UpdateHead(at, tick);
            impactTick = tick;
        }

        internal void EndFlight()
        {
            if (impactTick < 0)
            {
                ended = true;
            }
        }

        private void SpawnTrailShards(Vector3 headPos, int tick)
        {
            float elapsed = (tick - startTick) / 60f;
            Vector3 side = new(-heading.z, 0f, heading.x);

            while (nextShardSlot * ShardIntervalSeconds <= elapsed && trailShards.Count < MaxTrailShards)
            {
                nextShardSlot++;
                if (NextRand(ref rngState) > 0.62f)
                {
                    continue;
                }

                float sideOff = (NextRand(ref rngState) - 0.5f) * 0.22f;
                float backOff = Mathf.Lerp(0.25f, 1.15f, NextRand(ref rngState));
                Vector3 spawnAt = headPos - heading * backOff + side * sideOff;
                Vector3 vel = -heading * Mathf.Lerp(0.4f, 1.1f, NextRand(ref rngState))
                    + side * ((NextRand(ref rngState) - 0.5f) * 1.4f);

                trailShards.Add(new TrailShard
                {
                    spawnAge = elapsed,
                    life = Mathf.Lerp(0.22f, 0.34f, NextRand(ref rngState)),
                    pos = spawnAt,
                    vel = vel,
                    size = Mathf.Lerp(0.09f, 0.16f, NextRand(ref rngState)),
                    rot0 = NextRand(ref rngState) * 360f,
                    spin = Mathf.Lerp(-360f, 360f, NextRand(ref rngState)),
                    glintPhase = NextRand(ref rngState) * Mathf.PI * 2f,
                });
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

            Rebuild(vt);
            return true;
        }

        private float EndSeconds()
        {
            float end = impactTick >= 0
                ? (impactTick - startTick) / 60f + ImpactFadeSeconds
                : (currTick - startTick) / 60f + ImpactFadeSeconds;

            for (int i = 0; i < trailShards.Count; i++)
            {
                end = Mathf.Max(end, trailShards[i].spawnAge + trailShards[i].life);
            }
            return end;
        }

        private Vector3 InterpolatedHead(float vt)
        {
            if (currTick > prevTick && vt < currTick)
            {
                float f = Mathf.Clamp01((vt - prevTick) / (currTick - prevTick));
                return Vector3.Lerp(prevPos, currPos, f);
            }
            return currPos;
        }

        private void Rebuild(float vt)
        {
            Count = 0;
            float t = (vt - startTick) / 60f;

            // 1) 主折射半光束（组 0：主折射与克制 bloomOnly 两笔共享）
            float beamAlpha = 1f;
            if (impactTick >= 0)
            {
                float post = (vt - impactTick) / 60f;
                beamAlpha = Mathf.Clamp01(1f - post / ImpactFadeSeconds);
            }
            else if (ended)
            {
                beamAlpha = 0f;
            }

            if (beamAlpha > 0.01f)
            {
                Vector3 head = InterpolatedHead(vt);
                float traveled = (head - startPos).magnitude;
                float scale = Mathf.Clamp((traveled + 0.55f) / FullBeamLength, 0.36f, 1.0f);
                if (impactTick >= 0)
                {
                    // 命中瞬间尾端向前收拢，观感像光束没入目标
                    scale *= 0.45f + 0.55f * beamAlpha;
                }

                float length = FullBeamLength * scale;
                Vector3 quadCenter = head - heading * (length * 0.5f);
                float angleDeg = Mathf.Atan2(-heading.x, heading.z) * Mathf.Rad2Deg;

                int idx = Emit(quadCenter, 0f, scale, new Color(1f, 1f, 1f, beamAlpha), GroupBeam);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = angleDeg;
                }
            }

            // 2) 沿途微冰屑（组 1）
            const float dragRate = 3.2f;
            for (int i = 0; i < trailShards.Count; i++)
            {
                TrailShard sh = trailShards[i];
                float age = t - sh.spawnAge;
                if (age < 0f || age >= sh.life)
                {
                    continue;
                }

                float drag = (1f - Mathf.Exp(-dragRate * age)) / dragRate;
                Vector3 p = sh.pos + sh.vel * drag;
                p.z -= 0.32f * age;
                float u = age / sh.life;
                float alpha = Mathf.Clamp01(1f - u) * 0.85f;
                float glint = 0.50f + 0.50f * Mathf.Abs(Mathf.Sin(age * 18f + sh.glintPhase));

                int idx = Emit(p, 0f, sh.size, new Color(glint, 0.96f, 1.00f, alpha), GroupTrailShards);
                if (idx >= 0)
                {
                    Particles[idx].RotationDegrees = sh.rot0 + sh.spin * age;
                }
            }
        }

        private static float NextRand(ref uint state)
        {
            state = state * 1664525u + 1013904223u;
            return (state >> 8) / 16777216f;
        }
    }
}
