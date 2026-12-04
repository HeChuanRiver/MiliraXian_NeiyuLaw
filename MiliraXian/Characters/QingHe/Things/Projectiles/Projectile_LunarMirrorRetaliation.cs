using MiliraXian.Characters.Common.SweepDamage;
using MiliraXian.Characters.Common.Vfx.Emitter;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things.Projectiles
{
    /// <summary>
    /// 霜月镜反击冰霜半光束：高速直飞目标，由 <see cref="LunarMirrorBoltEmitter"/> 负责折射半光束与微冰屑尾迹。
    /// 命中时沿用原有 1 格冰霜扩张环结算伤害与寒冷积累，视觉替换为折射碎冰溅射与局部寒雾。
    /// </summary>
    public class Projectile_LunarMirrorRetaliation : Bullet
    {
        private const string SweepDefName = "MX_QH_FrostRetaliationWave";
        private const float PawnFootOffset = 0.3f;
        private const float TargetHitLift = 0.35f;

        private static SweepDamageDef sweepDef;

        /// <summary>反击命中扩张环半径（对应 MX_QH_FrostRetaliationWave）。</summary>
        public const float WaveRadius = FlowerBellWave.FrostRadius;

        private float launchLift = 0.65f;
        private int launchTick;
        private VfxEmitterHandle visual;
        private Map visualMap;
        private bool impactNotified;

        internal void SetLaunchLift(float lift)
        {
            launchLift = Mathf.Max(0f, lift);
        }

        private Vector3 TravelDirection
        {
            get
            {
                Vector3 d = (destination - origin).Yto0();
                return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
            }
        }

        private Vector3 VisualPosition
        {
            get
            {
                float u = Mathf.Clamp01(DistanceCoveredFractionArc);
                float lift = Mathf.Lerp(launchLift, TargetHitLift, u);
                return ExactPosition.Yto0() + Vector3.forward * lift;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref launchLift, "mx_mirrorLift", 0.65f);
            Scribe_Values.Look(ref launchTick, "mx_mirrorLaunchTick", 0);
        }

        private void SpawnVisual()
        {
            Map map = Map;
            MapComponent_VfxEmitterHost host = map?.GetComponent<MapComponent_VfxEmitterHost>();
            if (host == null || VfxDefOf.MX_Vfx_LunarMirrorBolt == null)
            {
                return;
            }

            if (!visual.IsNone)
            {
                visualMap?.GetComponent<MapComponent_VfxEmitterHost>()?.Destroy(visual);
                visual = default;
                visualMap = null;
            }

            int now = Find.TickManager.TicksGame;
            Vector3 initial = VisualPosition;
            VfxEmitterHandle handle = host.Spawn(VfxDefOf.MX_Vfx_LunarMirrorBolt, VfxAnchor.At(initial));
            if (host.TryGetEmitter(handle, out LunarMirrorBoltEmitter emitter))
            {
                emitter.Configure(initial, TravelDirection, Gen.HashCombineInt(thingIDNumber, now), now);
                visual = handle;
                visualMap = map;
            }
            else
            {
                host.Destroy(handle);
            }
        }

        private bool TryGetVisual(out LunarMirrorBoltEmitter emitter)
        {
            emitter = null;
            if (visual.IsNone || visualMap == null)
            {
                return false;
            }
            MapComponent_VfxEmitterHost host = visualMap.GetComponent<MapComponent_VfxEmitterHost>();
            return host != null && host.TryGetEmitter(visual, out emitter);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (respawningAfterLoad)
            {
                SpawnVisual();
            }
        }

        public override void Launch(
            Thing launcher,
            Vector3 origin,
            LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget,
            ProjectileHitFlags hitFlags,
            bool preventFriendlyFire = false,
            Thing equipment = null,
            ThingDef targetCoverDef = null)
        {
            launchTick = Find.TickManager.TicksGame;
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
            SpawnVisual();
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (!Destroyed && TryGetVisual(out LunarMirrorBoltEmitter emitter))
            {
                emitter.UpdateHead(VisualPosition, Find.TickManager.TicksGame);
            }
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (!impactNotified && TryGetVisual(out LunarMirrorBoltEmitter emitter))
            {
                emitter.EndFlight();
            }
            base.Destroy(mode);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            // Drawn by LunarMirrorBoltEmitter.
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map map = Map;
            Vector3 impactPos = ExactPosition;
            Vector3 seenAt = VisualPosition;
            Vector3 dir = TravelDirection;
            int now = Find.TickManager.TicksGame;

            impactNotified = true;
            if (TryGetVisual(out LunarMirrorBoltEmitter emitter))
            {
                emitter.OnImpact(seenAt, now);
            }

            if (map != null)
            {
                Vector3 waveCentre = impactPos.Yto0();
                if (!blockedByShield && hitThing is Pawn pawn && pawn.Spawned)
                {
                    waveCentre = pawn.DrawPos.Yto0() + Vector3.back * PawnFootOffset;
                }

                if (!blockedByShield)
                {
                    sweepDef ??= DefDatabase<SweepDamageDef>.GetNamedSilentFail(SweepDefName);
                    if (sweepDef != null)
                    {
                        MapComponent_SweepDamage.AddRing(map, new ExpandingRingDamage
                        {
                            def = sweepDef,
                            caster = launcher as Pawn,
                            weaponDef = equipmentDef,
                            damageDef = DamageDef,
                            projectileDef = def,
                            center = waveCentre,
                            damage = DamageAmount * MX_QH_PerkUtility.GetSpellEffectFactor(launcher as Pawn),
                            armorPenetration = ArmorPenetration,
                            startTick = now,
                            radii = FlowerBellWave.Radii(WaveRadius, FlowerBellWave.FrostRingSeconds),
                            guaranteedTarget = hitThing,
                            primaryTarget = intendedTarget.Thing,
                        });
                    }
                }

                LunarMirrorImpactEmitter.Spawn(map, waveCentre, TargetHitLift, dir);
            }

            base.Impact(null, blockedByShield);
        }
    }
}
