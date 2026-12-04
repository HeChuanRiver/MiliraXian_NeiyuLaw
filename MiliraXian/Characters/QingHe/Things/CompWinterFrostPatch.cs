using System.Collections.Generic;
using MiliraXian.Characters.Common.AbnormalSystem;
using MiliraXian.Characters.Common.AbnormalSystem.Effects;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using MiliraXian.Characters.QingHe.Defs;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things
{
    public class CompProperties_WinterFrostPatch : CompProperties
    {
        public float defaultRadius = 1.6f;
        public int defaultDurationTicks = 240;
        public int pulseIntervalTicks = 10;
        public float coldAccumulationPerSecond = 6f;
        public float mergeRadiusFactor = 0.65f;

        public CompProperties_WinterFrostPatch()
        {
            compClass = typeof(CompWinterFrostPatch);
        }
    }

    /// <summary>
    /// 冬季共鸣花信风铃爆炸后留下的短时结霜地面：持续 4 秒，对经过的敌方单位持续施加寒冷积累。
    /// 同一施法者在相近落点连续命中时会刷新既有霜地的剩余时间并取较大半径，避免多枚音符齐射叠出过厚白霜。
    /// </summary>
    public class CompWinterFrostPatch : ThingComp
    {
        private static readonly List<Pawn> TmpPawns = new();

        private Pawn caster;
        private Faction casterFaction;
        private float radius;
        private int lifetimeTicks;
        private int ageTicks;
        private int ticksToNextPulse;
        private VfxEmitterHandle visual;

        public CompProperties_WinterFrostPatch Props => (CompProperties_WinterFrostPatch)props;

        public float CurrentRadius => radius > 0.1f ? radius : Props.defaultRadius;

        public float AgeSeconds
        {
            get
            {
                TickManager tm = Find.TickManager;
                float sub = tm != null ? VisualClock.TicksSince(tm.TicksGame) : 0f;
                return Mathf.Max(0f, (ageTicks + sub) / 60f);
            }
        }

        public float RemainingSeconds
        {
            get
            {
                TickManager tm = Find.TickManager;
                float sub = tm != null ? VisualClock.TicksSince(tm.TicksGame) : 0f;
                return Mathf.Max(0f, (lifetimeTicks - sub) / 60f);
            }
        }

        public override bool DontDrawParent() => true;

        public static void SpawnOrRefresh(Map map, Pawn caster, Vector3 center, float radius, int durationTicks = 240)
        {
            if (map == null || MX_QHDefOf.MX_QH_WinterFrostPatch == null)
            {
                return;
            }

            float clampedRadius = Mathf.Max(0.6f, radius);
            int clampedDuration = Mathf.Max(30, durationTicks);

            List<Thing> existingList = map.listerThings.ThingsOfDef(MX_QHDefOf.MX_QH_WinterFrostPatch);
            if (existingList != null)
            {
                for (int i = 0; i < existingList.Count; i++)
                {
                    Thing existing = existingList[i];
                    if (existing == null || existing.Destroyed || !existing.Spawned)
                    {
                        continue;
                    }

                    CompWinterFrostPatch comp = existing.TryGetComp<CompWinterFrostPatch>();
                    if (comp == null || !comp.MatchesCaster(caster))
                    {
                        continue;
                    }

                    float mergeDist = Mathf.Max(comp.CurrentRadius, clampedRadius) * Mathf.Clamp(comp.Props.mergeRadiusFactor, 0.2f, 1.0f);
                    Vector3 existingPos = existing.Position.ToVector3Shifted();
                    float dx = existingPos.x - center.x;
                    float dz = existingPos.z - center.z;
                    if (dx * dx + dz * dz <= mergeDist * mergeDist)
                    {
                        comp.Refresh(clampedRadius, clampedDuration);
                        return;
                    }
                }
            }

            IntVec3 cell = center.ToIntVec3();
            if (!cell.InBounds(map))
            {
                cell = cell.ClampInsideMap(map);
            }

            Thing spawned = GenSpawn.Spawn(MX_QHDefOf.MX_QH_WinterFrostPatch, cell, map, WipeMode.Vanish);
            spawned?.TryGetComp<CompWinterFrostPatch>()?.Init(caster, clampedRadius, clampedDuration);
        }

        public void Init(Pawn newCaster, float newRadius, int durationTicks)
        {
            caster = newCaster;
            casterFaction = newCaster?.Faction;
            radius = Mathf.Max(0.6f, newRadius);
            lifetimeTicks = durationTicks > 0 ? durationTicks : Props.defaultDurationTicks;
            ageTicks = 0;
            ticksToNextPulse = 1;
        }

        public void Refresh(float newRadius, int newDurationTicks)
        {
            radius = Mathf.Max(CurrentRadius, newRadius);
            lifetimeTicks = Mathf.Max(lifetimeTicks, newDurationTicks > 0 ? newDurationTicks : Props.defaultDurationTicks);
        }

        private bool MatchesCaster(Pawn otherCaster)
        {
            if (caster != null && otherCaster != null)
            {
                return caster == otherCaster;
            }
            Faction myFaction = casterFaction ?? caster?.Faction;
            return myFaction != null && myFaction == otherCaster?.Faction;
        }

        public override void CompTick()
        {
            base.CompTick();
            if (parent == null || parent.Destroyed || parent.Map == null)
            {
                return;
            }

            ageTicks++;
            MaintainVisual();
            lifetimeTicks--;
            if (lifetimeTicks <= 0)
            {
                parent.Destroy(DestroyMode.Vanish);
                return;
            }

            if (ticksToNextPulse <= 0)
            {
                ticksToNextPulse = Mathf.Max(1, Props.pulseIntervalTicks);
                ApplyColdPulse();
            }
            ticksToNextPulse--;
        }

        private void MaintainVisual()
        {
            Map map = parent?.Map;
            MapComponent_VfxEmitterHost host = map?.GetComponent<MapComponent_VfxEmitterHost>();
            if (host == null || VfxDefOf.MX_Vfx_WinterFrostPatch == null)
            {
                return;
            }

            if (visual.IsNone)
            {
                visual = host.Spawn(VfxDefOf.MX_Vfx_WinterFrostPatch, VfxAnchor.Attached(this));
            }
            if (!visual.IsNone)
            {
                host.Maintain(visual);
            }
        }

        private void ApplyColdPulse()
        {
            Map map = parent?.Map;
            if (map == null || Props.coldAccumulationPerSecond <= 0f)
            {
                return;
            }

            float r = CurrentRadius;
            float r2 = r * r;
            Vector3 center = parent.Position.ToVector3Shifted();
            float effectFactor = MX_QH_PerkUtility.GetSpellEffectFactor(caster);
            float perPulse = Props.coldAccumulationPerSecond * (Mathf.Max(1, Props.pulseIntervalTicks) / 60f) * effectFactor;

            TmpPawns.Clear();
            IReadOnlyList<Pawn> allPawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn pawn = allPawns[i];
                if (pawn == null || pawn.Dead || !IsHostilePawn(pawn))
                {
                    continue;
                }

                Vector3 pos = pawn.DrawPos;
                float dx = pos.x - center.x;
                float dz = pos.z - center.z;
                if (dx * dx + dz * dz <= r2)
                {
                    TmpPawns.Add(pawn);
                }
            }

            for (int i = 0; i < TmpPawns.Count; i++)
            {
                Pawn pawn = TmpPawns[i];
                if (pawn != null && !pawn.Dead && pawn.Spawned)
                {
                    AbnormalSystem.ApplyAccumulation(caster, pawn, MX_AbnormalDefOf.MX_AbnormalCold, perPulse);
                }
            }
            TmpPawns.Clear();
        }

        private bool IsHostilePawn(Pawn pawn)
        {
            if (caster != null)
            {
                return GenHostility.HostileTo(caster, pawn);
            }
            return casterFaction != null && pawn.HostileTo(casterFaction);
        }

        public override void PostDeSpawn(Map map, DestroyMode mode)
        {
            base.PostDeSpawn(map, mode);
            if (!visual.IsNone)
            {
                visual.Host.Destroy(visual);
                visual = default;
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref caster, "caster", false);
            Scribe_References.Look(ref casterFaction, "casterFaction", false);
            Scribe_Values.Look(ref radius, "radius", Props.defaultRadius);
            Scribe_Values.Look(ref lifetimeTicks, "lifetimeTicks", Props.defaultDurationTicks);
            Scribe_Values.Look(ref ageTicks, "ageTicks", 0);
            Scribe_Values.Look(ref ticksToNextPulse, "ticksToNextPulse", 0);
        }
    }
}
