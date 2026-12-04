using System.Runtime.CompilerServices;
using MiliraXian.Characters.Common;
using MiliraXian.Characters.Common.Combat;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;
using MiliraXian.Characters.QingHe.Defs;
using MiliraXian.Characters.QingHe.Hediffs;
using MiliraXian.Characters.QingHe.Vfx;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things.Weapons
{
    /// <summary>
    /// Ranged evade of the Florescence stance: a projectile hitting the bell's wielder is dodged with
    /// the stance's chance and destroyed cleanly upon dispersion.
    /// A successful evade shows "闪", flashes the body snapshot (<see cref="FlowerBellEvadeEmitter"/>),
    /// grants brief posture/execution immunity, and speeds up the flower decree recovery for a second.
    /// </summary>
    [StaticConstructorOnStartup]
    internal sealed class FlowerBellRangedEvadeBlocker : CombatBlocker
    {
        /// <summary>Matches the 0.72 s liquid dispersion visual: untouchable while dispersed as water.</summary>
        internal const int InvulnerableTicks = 43;
        private const float ShieldFadeOutSeconds = 0.06f;
        private const float ShieldFadeInStartSeconds = 0.56f;
        private const float ShieldTotalSeconds = InvulnerableTicks / 60f;

        private sealed class EvadeSlot
        {
            public Map map;
            public VfxEmitterHandle handle;
            public int startTick = int.MinValue;
            public int invulnerableUntilTick = int.MinValue;
        }

        private static readonly ConditionalWeakTable<Pawn, EvadeSlot> ActiveSlots = new();

        public override int Priority => 5;

        static FlowerBellRangedEvadeBlocker()
        {
            CombatBlockers.Register(new FlowerBellRangedEvadeBlocker());
            CombatPosture.RegisterImmunity(IsInvulnerable);
            ExecutionGuard.Register((victim, _) => IsInvulnerable(victim));
        }

        /// <summary>True during the 0.72 s liquid-evade invulnerability window.</summary>
        public static bool IsInvulnerable(Pawn pawn)
        {
            if (pawn == null || Find.TickManager == null)
            {
                return false;
            }
            return ActiveSlots.TryGetValue(pawn, out EvadeSlot slot)
                && Find.TickManager.TicksGame < slot.invulnerableUntilTick;
        }

        /// <summary>
        /// Opacity multiplier for <see cref="AuraShieldRenderer"/> so the petal shield fades cleanly
        /// out of the way while the liquid-evade visual is playing and fades back as she reforms.
        /// </summary>
        public static float ShieldOpacity(Pawn pawn)
        {
            if (pawn == null || !ActiveSlots.TryGetValue(pawn, out EvadeSlot slot) || slot.startTick <= int.MinValue)
            {
                return 1f;
            }
            float elapsed = Mathf.Max(0f, VisualClock.TicksSince(slot.startTick)) / 60f;
            if (elapsed >= ShieldTotalSeconds)
            {
                return 1f;
            }
            if (elapsed < ShieldFadeOutSeconds)
            {
                return 1f - Mathf.Clamp01(elapsed / ShieldFadeOutSeconds);
            }
            if (elapsed < ShieldFadeInStartSeconds)
            {
                return 0f;
            }
            return Mathf.Clamp01((elapsed - ShieldFadeInStartSeconds) / (ShieldTotalSeconds - ShieldFadeInStartSeconds));
        }

        // Qinghe in the Florescence stance, whatever ranged weapon she holds (the stance's weaponClass
        // already limits it to ranged ones). Decorative mode seals the stances.
        public override bool Covers(Pawn pawn) =>
            !QinghePowerBalance.Sealed && MX_QHCharacterUtility.IsQinghe(pawn)
            && MX_QH_HediffUtility.GetCombatStance(pawn)?.CurrentStance == MX_QHDefOf.MX_QH_Stance_Bell;

        public override bool TryBlockProjectile(Projectile projectile, Pawn defender)
        {
            if (projectile is not { Spawned: true, Destroyed: false } || defender?.Map == null || projectile.Map != defender.Map)
            {
                return false;
            }
            if (IsInvulnerable(defender))
            {
                // Already dispersed as water: consume follow-up projectiles cleanly so they never stall at destination.
                projectile.Destroy();
                return true;
            }

            // Helpless: downed, stunned, or out of her mind.
            if (defender.Downed || defender.Dead || defender.InMentalState
                || defender.stances?.stunner?.Stunned == true)
            {
                return false;
            }

            float chance = defender.GetStatValue(MX_QHDefOf.MX_QH_RangedEvadeChance);
            if (!Rand.Chance(chance))
            {
                return false;
            }

            Vector2 travelDir = ResolveTravelDirection(projectile, defender);
            projectile.Destroy();

            MoteMaker.ThrowText(defender.DrawPos + new Vector3(0f, 0f, 1.5f), defender.Map, "MX_QH_EvadeMote".Translate(), Color.white, 1.5f);

            BoostDecreeRecovery(defender);

            BeginEvadeWindow(defender, travelDir);

            return true;
        }

        private static Vector2 ResolveTravelDirection(Projectile projectile, Pawn defender)
        {
            Vector3 forward = projectile.ExactRotation * Vector3.forward;
            Vector2 dir = new(forward.x, forward.z);
            if (dir.sqrMagnitude > 1e-4f)
            {
                return dir.normalized;
            }
            Vector3 delta = defender.DrawPos - projectile.DrawPos;
            dir = new Vector2(delta.x, delta.z);
            return dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.right;
        }

        private static void BeginEvadeWindow(Pawn defender, Vector2 travelDir)
        {
            int now = Find.TickManager.TicksGame;
            EvadeSlot slot = ActiveSlots.GetOrCreateValue(defender);
            slot.startTick = now;
            slot.invulnerableUntilTick = now + InvulnerableTicks;

            if (!slot.handle.IsNone)
            {
                slot.map?.GetComponent<MapComponent_VfxEmitterHost>()?.Destroy(slot.handle);
                slot.handle = default;
                slot.map = null;
            }

            Map map = defender.Map;
            MapComponent_VfxEmitterHost host = map?.GetComponent<MapComponent_VfxEmitterHost>();
            if (host == null || VfxDefOf.MX_Vfx_FlowerBellEvade == null)
            {
                return;
            }

            // Defer snapshot baking to FlowerBellEvadeEmitter.Advance (inside MapComponentUpdate)
            // so capture happens on the render-update thread and frame 0 renders at animTime = 0.
            VfxEmitterHandle handle = host.Spawn(VfxDefOf.MX_Vfx_FlowerBellEvade, VfxAnchor.Follow(defender));
            if (host.TryGetEmitter(handle, out FlowerBellEvadeEmitter emitter) && emitter.Setup(defender, travelDir))
            {
                slot.map = map;
                slot.handle = handle;
            }
            else
            {
                host.Destroy(handle);
            }
        }

        /// <summary>One second of faster flower decree recovery, refreshed rather than stacked.</summary>
        private static void BoostDecreeRecovery(Pawn pawn)
        {
            HediffDef def = MX_QHDefOf.MX_QH_FlowerDecreeEvasionBoost;
            Hediff existing = pawn.health?.hediffSet?.GetFirstHediffOfDef(def);
            if (existing != null)
            {
                existing.TryGetComp<HediffComp_Disappears>()?.ResetElapsedTicks();
                return;
            }
            Hediff hediff = HediffMaker.MakeHediff(def, pawn);
            pawn.health?.AddHediff(hediff);
        }
    }
}
