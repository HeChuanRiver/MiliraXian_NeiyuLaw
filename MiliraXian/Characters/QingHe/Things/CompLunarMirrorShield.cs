using System.Collections.Generic;
using MiliraXian.Characters.Common.AbnormalSystem;
using MiliraXian.Characters.Common.AbnormalSystem.Effects;
using MiliraXian.Characters.Common.SweepDamage;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using MiliraXian.Characters.QingHe.Defs;
using MiliraXian.Characters.QingHe.Things.Projectiles;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace MiliraXian.Characters.QingHe.Things
{
    public class CompProperties_LunarMirrorShield : CompProperties
    {
        public float radius = 4f;
        public float domeHeightRatio = 0.52f;
        public float startingEnergy = 300f;
        public float energyLossPerDamage = 1f;
        public int durationTicks = 2700;
        public int fadeInTicks = 30;
        public int fadeOutTicks = 45;
        public bool breakOnEmp = false;
        public bool interceptGroundProjectiles = true;
        public bool interceptAirProjectiles = true;
        public bool interceptOutgoingProjectiles = false;
        public ThingDef enhancedRetaliationProjectileDef;
        public float coldAccumulationPerSecond = 10f;
        public int coldPulseIntervalTicks = 10;
        public float shatterRadius = 5.5f;
        public float shatterDamage = 28f;
        public float shatterArmorPenetration = 1.5f;
        public int shatterWindupTicks = 5;
        public SoundDef shatterSound;

        public CompProperties_LunarMirrorShield()
        {
            compClass = typeof(CompLunarMirrorShield);
        }
    }

    /// <summary>
    /// 霜月镜冰穹护盾组件：
    /// - 4 格真圆持续 45 秒，拦截穿过边界的敌方投射物并在 3D 受击位置以折射冰霜半光束反击攻击者；
    /// - 范围内敌方单位每 10 tick 持续承受寒冷积累（不再附带旧版混乱/过载）；
    /// - 护盾耐久归零时先闪裂 5 tick（约 0.085 秒），再以 5.5 格范围爆碎并施加伤害与大量寒冷积累；
    /// - 自然到期时安静消融，不触发碎镜爆发。
    /// 全部视觉交由 <see cref="LunarMirrorEmitter"/> 与 <see cref="LunarMirrorShatterEmitter"/> 负责。
    /// </summary>
    public class CompLunarMirrorShield : ThingComp
    {
        private static readonly List<Pawn> TmpPawns = new();

        private Pawn caster;
        private Faction casterFaction;
        private float energy;
        private float maxEnergy;
        private int ticksLeft;
        private int ageTicks;
        private int ticksToNextColdPulse;
        private bool shattering;
        private int shatterWindupTicksLeft;
        private VfxEmitterHandle visual;

        public CompProperties_LunarMirrorShield Props => (CompProperties_LunarMirrorShield)props;

        public bool Active => parent != null && parent.Spawned && !shattering && energy > 0f && ticksLeft > 0;

        public float CurrentRadius => Props.radius;

        public float DomeHeightRatio => Mathf.Max(0.15f, Props.domeHeightRatio);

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
                return Mathf.Max(0f, (ticksLeft - sub) / 60f);
            }
        }

        public float DamageFraction => maxEnergy > 0.01f ? Mathf.Clamp01(1f - energy / maxEnergy) : 1f;

        public bool IsShattering => shattering;

        public float ShatterWindupFraction
        {
            get
            {
                if (!shattering)
                {
                    return 0f;
                }
                int total = Mathf.Max(1, Props.shatterWindupTicks);
                TickManager tm = Find.TickManager;
                float sub = tm != null ? VisualClock.TicksSince(tm.TicksGame) : 0f;
                float elapsed = (total - shatterWindupTicksLeft) + sub;
                return Mathf.Clamp01(elapsed / total);
            }
        }

        public override bool DontDrawParent() => true;

        public override void PostPostMake()
        {
            base.PostPostMake();
            maxEnergy = Mathf.Max(1f, Props.startingEnergy);
            energy = maxEnergy;
            ticksLeft = Props.durationTicks;
            ticksToNextColdPulse = 1;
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

            if (shattering)
            {
                shatterWindupTicksLeft--;
                if (shatterWindupTicksLeft <= 0)
                {
                    ExecuteShatterAndDestroy();
                }
                return;
            }

            ticksLeft--;
            if (ticksLeft <= 0)
            {
                // 自然到期：安静消融，不触发碎镜爆发。
                parent.Destroy(DestroyMode.Vanish);
                return;
            }

            if (energy <= 0f)
            {
                BeginShatter();
                return;
            }

            if (ticksToNextColdPulse <= 0)
            {
                ticksToNextColdPulse = Mathf.Max(1, Props.coldPulseIntervalTicks);
                ApplyColdAura();
            }
            ticksToNextColdPulse--;
        }

        private void MaintainVisual()
        {
            Map map = parent?.Map;
            MapComponent_VfxEmitterHost host = map?.GetComponent<MapComponent_VfxEmitterHost>();
            if (host == null || VfxDefOf.MX_Vfx_LunarMirror == null)
            {
                return;
            }

            if (visual.IsNone)
            {
                visual = host.Spawn(VfxDefOf.MX_Vfx_LunarMirror, VfxAnchor.Attached(this));
            }
            if (!visual.IsNone)
            {
                host.Maintain(visual);
            }
        }

        private void ApplyColdAura()
        {
            Map map = parent?.Map;
            if (map == null || Props.coldAccumulationPerSecond <= 0f)
            {
                return;
            }

            float r = CurrentRadius;
            float r2 = r * r;
            float effectFactor = MX_QH_PerkUtility.GetSpellEffectFactor(caster);
            float perPulse = Props.coldAccumulationPerSecond * (Mathf.Max(1, Props.coldPulseIntervalTicks) / 60f) * effectFactor;

            TmpPawns.Clear();
            IReadOnlyList<Pawn> allPawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn pawn = allPawns[i];
                if (pawn == null || pawn.Dead || !IsHostilePawn(pawn))
                {
                    continue;
                }
                if (pawn.Position.DistanceToSquared(parent.Position) <= r2)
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
            Scribe_Values.Look(ref energy, "energy", Props.startingEnergy);
            Scribe_Values.Look(ref maxEnergy, "maxEnergy", Props.startingEnergy);
            Scribe_Values.Look(ref ticksLeft, "ticksLeft", Props.durationTicks);
            Scribe_Values.Look(ref ageTicks, "ageTicks", 0);
            Scribe_Values.Look(ref ticksToNextColdPulse, "ticksToNextColdPulse", 0);
            Scribe_Values.Look(ref shattering, "shattering", false);
            Scribe_Values.Look(ref shatterWindupTicksLeft, "shatterWindupTicksLeft", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && maxEnergy <= 0.01f)
            {
                maxEnergy = Mathf.Max(1f, Props.startingEnergy);
            }
        }

        public void Init(Pawn newCaster, int duration)
        {
            caster = newCaster;
            casterFaction = newCaster?.Faction;
            ticksLeft = duration > 0 ? duration : Props.durationTicks;
            maxEnergy = Mathf.Max(1f, Props.startingEnergy * MX_QH_PerkUtility.GetSpellEffectFactor(caster));
            energy = maxEnergy;
            ageTicks = 0;
            ticksToNextColdPulse = 1;
            shattering = false;
            shatterWindupTicksLeft = 0;
        }

        public bool TryInterceptProjectile(Projectile projectile, Vector3 lastExactPos, Vector3 newExactPos)
        {
            if (!Active || projectile == null || projectile.Destroyed || parent.Map == null)
            {
                return false;
            }

            if (!InterceptsProjectile(projectile))
            {
                return false;
            }

            if (!ProjectileIsHostile(projectile))
            {
                return false;
            }

            Vector3 center = parent.Position.ToVector3Shifted();
            float radiusWithSpeed = Props.radius + projectile.def.projectile.SpeedTilesPerTick + 0.1f;
            if ((newExactPos.x - center.x) * (newExactPos.x - center.x) + (newExactPos.z - center.z) * (newExactPos.z - center.z) > radiusWithSpeed * radiusWithSpeed)
            {
                return false;
            }

            if (!Props.interceptOutgoingProjectiles
                && ProjectileStartedInside(lastExactPos, center)
                && !ProjectileIsHostile(projectile))
            {
                return false;
            }

            if (!GenGeo.IntersectLineCircleOutline(
                    new Vector2(center.x, center.z),
                    Props.radius,
                    new Vector2(lastExactPos.x, lastExactPos.z),
                    new Vector2(newExactPos.x, newExactPos.z)))
            {
                return false;
            }

            Absorb(projectile, lastExactPos, newExactPos);
            return true;
        }

        private bool InterceptsProjectile(Projectile projectile)
        {
            if (Props.interceptGroundProjectiles && Props.interceptAirProjectiles)
            {
                return true;
            }
            if (Props.interceptGroundProjectiles)
            {
                return !projectile.def.projectile.flyOverhead;
            }
            return Props.interceptAirProjectiles && projectile.def.projectile.flyOverhead;
        }

        private bool ProjectileStartedInside(Vector3 lastExactPos, Vector3 center)
        {
            return (new Vector2(center.x, center.z) - new Vector2(lastExactPos.x, lastExactPos.z)).sqrMagnitude <= Props.radius * Props.radius;
        }

        private bool ProjectileIsHostile(Projectile projectile)
        {
            Thing launcher = projectile.Launcher;
            if (launcher == null)
            {
                return false;
            }

            Faction shieldFaction = casterFaction ?? caster?.Faction;
            if (shieldFaction == null)
            {
                return true;
            }

            if (launcher.Spawned)
            {
                return launcher.HostileTo(shieldFaction);
            }

            return launcher.Faction != null && launcher.Faction.HostileTo(shieldFaction);
        }

        private void Absorb(Projectile projectile, Vector3 lastExactPos, Vector3 newExactPos)
        {
            Map map = parent.Map;
            Vector3 center = parent.Position.ToVector3Shifted();

            // 算出边界交点，并稍微向穹顶中下腰位贴合，让 3D 受击裂纹与折射反击光束从穹壁正中发出。
            Vector3 rimHit = GetImpactPointOnShield(lastExactPos, newExactPos, center);
            Vector2 rel2 = new(rimHit.x - center.x, rimHit.z - center.z);
            float r = Mathf.Max(0.1f, CurrentRadius);
            Vector2 outward2 = rel2.sqrMagnitude > 1e-4f ? rel2.normalized : Vector2.right;
            Vector2 domeRel2 = outward2 * (r * 0.86f);
            float hFrac = Mathf.Sqrt(Mathf.Clamp01(1f - 0.86f * 0.86f));
            float hitHeight = r * DomeHeightRatio * hFrac;

            if (map != null)
            {
                SoundDefOf.EnergyShield_AbsorbDamage.PlayOneShot(new TargetInfo(parent.Position, map));

                MapComponent_VfxEmitterHost host = map.GetComponent<MapComponent_VfxEmitterHost>();
                if (host != null && !visual.IsNone && host.TryGetEmitter(visual, out LunarMirrorEmitter emitter))
                {
                    emitter.NotifyImpact(new Vector3(domeRel2.x, domeRel2.y, hitHeight), outward2);
                }

                Vector3 launchPos = new(center.x + domeRel2.x, AltitudeLayer.MoteOverhead.AltitudeFor(), center.z + domeRel2.y);
                TryFireEnhancedRetaliation(projectile, launchPos, hitHeight);
            }

            if (projectile.DamageDef == DamageDefOf.EMP && Props.breakOnEmp)
            {
                BeginShatter();
            }
            else
            {
                energy -= Mathf.Max(0f, projectile.DamageAmount) * Mathf.Max(0f, Props.energyLossPerDamage);
                if (energy <= 0f)
                {
                    BeginShatter();
                }
            }
        }

        private void TryFireEnhancedRetaliation(Projectile absorbedProjectile, Vector3 launchPos, float launchLift)
        {
            if (Props.enhancedRetaliationProjectileDef == null || parent?.Spawned != true || parent.Map == null)
            {
                return;
            }

            Thing target = absorbedProjectile?.Launcher;
            if (target == null || target.Destroyed || target.MapHeld != parent.Map)
            {
                return;
            }

            IntVec3 launchCell = launchPos.ToIntVec3();
            if (!launchCell.InBounds(parent.Map))
            {
                launchCell = parent.Position;
            }

            Projectile retaliation = GenSpawn.Spawn(Props.enhancedRetaliationProjectileDef, launchCell, parent.Map) as Projectile;
            if (retaliation == null)
            {
                return;
            }

            if (retaliation is Projectile_LunarMirrorRetaliation mirrorBolt)
            {
                mirrorBolt.SetLaunchLift(launchLift);
            }

            Thing launcher = caster ?? parent;
            retaliation.Launch(
                launcher,
                launchPos,
                target,
                target,
                ProjectileHitFlags.IntendedTarget,
                preventFriendlyFire: false,
                equipment: null);
        }

        private Vector3 GetImpactPointOnShield(Vector3 lastExactPos, Vector3 newExactPos, Vector3 center)
        {
            Vector2 circleCenter = new(center.x, center.z);
            Vector2 start = new(lastExactPos.x, lastExactPos.z);
            Vector2 end = new(newExactPos.x, newExactPos.z);
            Vector2 movement = end - start;
            float movementSqr = movement.sqrMagnitude;
            if (movementSqr <= 0.0001f)
            {
                return center;
            }

            Vector2 fromCenter = start - circleCenter;
            float a = movementSqr;
            float b = 2f * Vector2.Dot(fromCenter, movement);
            float c = fromCenter.sqrMagnitude - Props.radius * Props.radius;
            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f)
            {
                return newExactPos;
            }

            float sqrt = Mathf.Sqrt(discriminant);
            float t1 = (-b - sqrt) / (2f * a);
            float t2 = (-b + sqrt) / (2f * a);
            float t = t1 >= 0f && t1 <= 1f ? t1 : t2;
            t = Mathf.Clamp01(t);
            Vector2 hit = start + movement * t;
            return new Vector3(hit.x, AltitudeLayer.MoteOverhead.AltitudeFor(), hit.y);
        }

        private void BeginShatter()
        {
            if (shattering)
            {
                return;
            }
            energy = 0f;
            shattering = true;
            shatterWindupTicksLeft = Mathf.Max(1, Props.shatterWindupTicks);
        }

        private void ExecuteShatterAndDestroy()
        {
            Map map = parent?.Map;
            Vector3 center = parent != null
                ? new Vector3(parent.Position.x + 0.5f, 0f, parent.Position.z + 0.5f)
                : Vector3.zero;

            if (map != null)
            {
                SoundDef sound = Props.shatterSound
                    ?? DefDatabase<SoundDef>.GetNamedSilentFail("MX_QH_Kyouka_Suigetsu_Shatter")
                    ?? DefDatabase<SoundDef>.GetNamedSilentFail("EnergyShield_Broken");
                sound?.PlayOneShot(new TargetInfo(parent.Position, map));

                SweepDamageDef shatterDef = MX_QHDefOf.MX_QH_LunarMirrorShatterWave;
                if (shatterDef != null)
                {
                    float effectFactor = MX_QH_PerkUtility.GetSpellEffectFactor(caster);
                    new AreaDamageBurst
                    {
                        def = shatterDef,
                        caster = caster,
                        damageDef = MX_QHDefOf.MX_QH_NoteImpact,
                        center = center,
                        radius = Props.shatterRadius,
                        damage = Props.shatterDamage * effectFactor,
                        armorPenetration = Props.shatterArmorPenetration,
                    }.Fire(map);
                }

                LunarMirrorShatterEmitter.Spawn(map, center, CurrentRadius, DomeHeightRatio, Props.shatterRadius);

                if (map == Find.CurrentMap)
                {
                    Find.CameraDriver.shaker.DoShake(0.08f);
                }
            }

            if (!visual.IsNone)
            {
                visual.Host.Destroy(visual);
                visual = default;
            }

            if (parent != null && !parent.Destroyed)
            {
                parent.Destroy(DestroyMode.Vanish);
            }
        }
    }
}
