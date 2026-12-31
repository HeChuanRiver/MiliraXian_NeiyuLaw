using MiliraXian.Characters.Neiyu.Cultivation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using MiliraXian.Characters.Common.Combat;
using MiliraXian.Characters.Common.Reactions;
using Verse.AI;
using Verse.Sound;
using MiliraXian.Characters.Common;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.Emitter;

namespace MiliraXian.Characters.Neiyu
{
    public delegate void NeiyuSwordVisualPhaseHandler(Pawn pawn, string phaseId, IntVec3 focusCell, float weaponScale, float angleDeg);

    public static class NeiyuWeaponVisualHooks
    {

        public static event NeiyuSwordVisualPhaseHandler OnSwordVisualPhase;

        public static void Notify(Pawn pawn, string phaseId, IntVec3 focusCell, float weaponScale, float angleDeg)
        {
            NeiyuSwordVisualPhaseHandler handler = OnSwordVisualPhase;
            if (handler != null)
            {
                handler(pawn, phaseId, focusCell, weaponScale, angleDeg);
            }
        }
    }

    internal static class NeiyuFlowerSwordSkillUtility
    {
        public static bool HasRequiredWeapon(Pawn pawn, ThingDef requiredWeapon)
        {
            if (pawn == null || pawn.equipment == null || pawn.equipment.Primary == null)
            {
                return false;
            }

            if (requiredWeapon == null)
            {
                return true;
            }

            return pawn.equipment.Primary.def == requiredWeapon;
        }

        public static HashSet<Pawn> CollectPawnsInRadius(Map map, IntVec3 center, float radius)
        {
            HashSet<Pawn> result = new();
            if (map == null || !center.IsValid)
            {
                return result;
            }

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radius, true))
            {
                if (!cell.InBounds(map))
                {
                    continue;
                }

                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    Pawn pawn = things[i] as Pawn;
                    if (pawn != null && !pawn.Destroyed && !pawn.Dead)
                    {
                        result.Add(pawn);
                    }
                }
            }

            return result;
        }

        public static void PlayEffecterAt(Map map, IntVec3 cell, string effecterDefName, float scale = 1f)
        {
            if (map == null || !cell.IsValid || !cell.InBounds(map) || effecterDefName.NullOrEmpty())
            {
                return;
            }

            EffecterDef effecterDef = DefDatabase<EffecterDef>.GetNamedSilentFail(effecterDefName);
            if (effecterDef == null)
            {
                return;
            }

            Effecter effecter = effecterDef.Spawn(cell, map, Mathf.Max(0.01f, scale));
            if (effecter != null)
            {
                effecter.Cleanup();
            }
        }

        public static void PlayFleckAt(Map map, IntVec3 cell, string fleckDefName, float scale = 1f)
        {
            if (map == null || !cell.IsValid || !cell.InBounds(map) || fleckDefName.NullOrEmpty())
            {
                return;
            }

            FleckDef fleckDef = DefDatabase<FleckDef>.GetNamedSilentFail(fleckDefName);
            if (fleckDef == null)
            {
                return;
            }

            FleckMaker.Static(cell, map, fleckDef, Mathf.Max(0.01f, scale));
        }

        public static void TrySetHediffDuration(Hediff hediff, int ticks)
        {
            if (hediff == null || ticks <= 0)
            {
                return;
            }

            HediffComp_Disappears disappears = hediff.TryGetComp<HediffComp_Disappears>();
            if (disappears != null)
            {
                disappears.SetDuration(ticks);
            }
        }

        public static float HealAllInjuries(Pawn pawn)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null)
            {
                return 0;
            }

            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            float healed = 0;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                Hediff_Injury injury = hediffs[i] as Hediff_Injury;
                if (injury != null && injury.Severity > 0f)
                {
                    float amount = injury.Severity;
                    injury.Heal(amount);
                    healed += amount;
                }
            }
            return healed;
        }

        public static void HealInjuries(Pawn pawn, float maxTotalHealing)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null || maxTotalHealing <= 0f)
            {
                return;
            }

            float remaining = maxTotalHealing;
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int index = hediffs.Count - 1; index >= 0 && remaining > 0.001f; index--)
            {
                Hediff_Injury injury = hediffs[index] as Hediff_Injury;
                if (injury == null || injury.Severity <= 0f)
                {
                    continue;
                }

                float amount = Mathf.Min(injury.Severity, remaining);
                injury.Heal(amount);
                remaining -= amount;
            }
        }

        public static bool IsHostile(Pawn caster, Pawn target)
        {
            if (caster == null || target == null)
            {
                return false;
            }

            return GenHostility.HostileTo(caster, target);
        }

        public static IntVec3 ClampToMap(IntVec3 cell, Map map)
        {
            if (map == null)
            {
                return cell;
            }

            int x = Mathf.Clamp(cell.x, 0, map.Size.x - 1);
            int z = Mathf.Clamp(cell.z, 0, map.Size.z - 1);
            return new IntVec3(x, 0, z);
        }

        public static IntVec3 StepDirectionAwayFrom(IntVec3 from, IntVec3 threat)
        {
            IntVec3 delta = from - threat;
            if (delta.x == 0 && delta.z == 0)
            {
                return new IntVec3(0, 0, -1);
            }

            if (Mathf.Abs(delta.x) >= Mathf.Abs(delta.z))
            {
                return new IntVec3(Math.Sign(delta.x), 0, 0);
            }

            return new IntVec3(0, 0, Math.Sign(delta.z));
        }

        public static void PlayFleckAt(Map map, Vector3 worldPos, string fleckDefName, float scale = 1f)
        {
            if (map == null || fleckDefName.NullOrEmpty())
            {
                return;
            }

            FleckDef fleckDef = DefDatabase<FleckDef>.GetNamedSilentFail(fleckDefName);
            if (fleckDef == null)
            {
                return;
            }

            FleckMaker.Static(worldPos, map, fleckDef, Mathf.Max(0.01f, scale));
        }
    }

    public class PawnFlyerWorker_NeiyuAscent : PawnFlyerWorker
    {
        public PawnFlyerWorker_NeiyuAscent(PawnFlyerProperties properties) : base(properties)
        {
        }

        public override float GetHeight(float t)
        {
            return Mathf.Clamp01(t);
        }
    }

    public class PawnFlyerWorker_NeiyuDescent : PawnFlyerWorker
    {
        public PawnFlyerWorker_NeiyuDescent(PawnFlyerProperties properties) : base(properties)
        {
        }

        public override float GetHeight(float t)
        {
            return Mathf.Clamp01(1f - t);
        }
    }

    internal enum NeiyuSkyfallVisualStage
    {
        None,
        Ascending,
        Warning,
        Descending
    }

    internal struct NeiyuSkyfallVisualState
    {
        public NeiyuSkyfallVisualStage stage;
        public int stageStartTick;
        public int stageEndTick;
        public float maxAltitudeLayers;
        public float maxForwardOffset;
    }

    internal static class NeiyuSkyfallVisualTracker
    {
        private static readonly Dictionary<int, NeiyuSkyfallVisualState> states = new();

        internal static void ClearRuntimeState()
        {
            states.Clear();
        }

        public static void BeginAscent(Pawn pawn, int startTick, int endTick)
        {
            SetState(pawn, NeiyuSkyfallVisualStage.Ascending, startTick, endTick, 74f, 30f);
        }

        public static void BeginWarning(Pawn pawn, int startTick, int endTick)
        {
            SetState(pawn, NeiyuSkyfallVisualStage.Warning, startTick, endTick, 74f, 30f);
        }

        public static void BeginDescending(Pawn pawn, int startTick, int endTick)
        {
            SetState(pawn, NeiyuSkyfallVisualStage.Descending, startTick, endTick, 74f, 30f);
        }

        public static void Clear(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            states.Remove(pawn.thingIDNumber);
        }

        public static bool TryGetOffset(Pawn pawn, out Vector3 offset)
        {
            offset = Vector3.zero;
            if (pawn == null)
            {
                return false;
            }

            if (!states.TryGetValue(pawn.thingIDNumber, out NeiyuSkyfallVisualState state))
            {
                return false;
            }

            int now = Find.TickManager != null ? Find.TickManager.TicksGame : state.stageEndTick;
            float t = 1f;
            if (state.stageEndTick > state.stageStartTick)
            {
                t = Mathf.Clamp01(VisualClock.TicksSince(state.stageStartTick) / (state.stageEndTick - state.stageStartTick));
            }

            var h = state.stage switch
            {
                NeiyuSkyfallVisualStage.Ascending => Mathf.Pow(t, 0.22f),
                NeiyuSkyfallVisualStage.Warning => 1f,
                NeiyuSkyfallVisualStage.Descending => 1f - Mathf.Pow(t, 1.2f),
                _ => 0f,
            };
            if (h <= 0.001f)
            {
                if (now > state.stageEndTick + 5)
                {
                    states.Remove(pawn.thingIDNumber);
                }
                return false;
            }

            offset = Altitudes.AltIncVect * (state.maxAltitudeLayers * h) + Vector3.forward * (state.maxForwardOffset * h);
            return true;
        }

        private static void SetState(Pawn pawn, NeiyuSkyfallVisualStage stage, int startTick, int endTick, float maxAltitudeLayers, float maxForwardOffset)
        {
            if (pawn == null)
            {
                return;
            }

            states[pawn.thingIDNumber] = new NeiyuSkyfallVisualState
            {
                stage = stage,
                stageStartTick = startTick,
                stageEndTick = Mathf.Max(startTick + 1, endTick),
                maxAltitudeLayers = Mathf.Max(0f, maxAltitudeLayers),
                maxForwardOffset = Mathf.Max(0f, maxForwardOffset)
            };
        }
    }

    public class CompProperties_AbilityNeiyuFlowerBless : CompProperties_AbilityEffect
    {
        public ThingDef requiredWeapon;
        public float radius = 6f;
        public HediffDef buffHediff;
        public ThoughtDef moodThought;
        public int buffDurationTicks = 18000;
        public bool includeCaster = true;

        public CompProperties_AbilityNeiyuFlowerBless()
        {
            compClass = typeof(CompAbilityEffect_NeiyuFlowerBless);
        }
    }

    public class CompAbilityEffect_NeiyuFlowerBless : CompAbilityEffect_NeiyuFlowerArray
    {
        private new CompProperties_AbilityNeiyuFlowerBless Props => (CompProperties_AbilityNeiyuFlowerBless)props;

        private protected override float BaseRadius => Props.radius;
        private protected override Color PreviewColor => new(0.58f, 0.88f, 1f);
        private protected override NeiyuFlowerArrayPhase WarmupPhase => NeiyuFlowerArrayPhase.PrayerWarmup;
        private int Duration => CultivationService.AbilityValues(parent.pawn, parent.def)?.durationTicks is >= 0 and var value ? value : Props.buffDurationTicks;

        public override bool ShouldHideGizmo
        {
            get
            {
                Pawn pawn = parent != null ? parent.pawn : null;
                return !NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(pawn, Props.requiredWeapon);
            }
        }

        public override bool GizmoDisabled(out string reason)
        {
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                reason = NeiyuPowerBalance.AbilitiesDisabledReason;
                return true;
            }

            Pawn caster = parent != null ? parent.pawn : null;
            if (!NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(caster, Props.requiredWeapon))
            {
                reason = "MX_NL_NeedFlowerForm".Translate().ToString();
                return true;
            }

            reason = null;
            return false;
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            int? warmupStart = WarmupStartTick;
            EndWarmupVisual();
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                return;
            }

            base.Apply(target, dest);

            Pawn caster = parent != null ? parent.pawn : null;
            Map map = caster != null ? caster.MapHeld : null;
            if (caster == null || map == null || !target.IsValid)
            {
                return;
            }

            IntVec3 center = target.Cell;
            float radius = Radius;
            int now = Find.TickManager.TicksGame;
            int seed = caster.thingIDNumber ^ (warmupStart ?? now);
            NeiyuFlowerArrayEmitter.Play(map, NeiyuVisualDefOf.MX_NY_PrayerBloom, VfxAnchor.At(center),
                NeiyuFlowerArrayPhase.PrayerBloom, radius, seed, now);
            int affected = 0;
            List<Pawn> patients = null;
            bool serious = false;
            HashSet<Pawn> pawns = NeiyuFlowerSwordSkillUtility.CollectPawnsInRadius(map, center, radius);
            foreach (Pawn pawn in pawns)
            {
                if (!Props.includeCaster && pawn == caster)
                {
                    continue;
                }

                if (pawn != caster && NeiyuFlowerSwordSkillUtility.IsHostile(caster, pawn))
                {
                    continue;
                }

                if (IsMechanoid(pawn))
                {
                    continue;
                }

                bool down = pawn != caster && pawn.Downed;
                bool injured = pawn != caster && !down && PawnReactions.Serious(pawn);
                float healed = ApplyBlessToPawn(caster, pawn, Duration);
                if (injured && healed > 0f) serious = true;
                if (down && healed > 0f) (patients ??= new()).Add(pawn);
                affected++;
            }

            CultivationService.State(caster)?.Reactions.Prayer(affected, patients, serious);
            if (affected <= 0)
            {
                Messages.Message("MX_NL_NoValidAllyInRange".Translate(), caster, MessageTypeDefOf.RejectInput);
            }
        }

        internal void BlessCaster() => ApplyBlessToPawn(parent.pawn, parent.pawn, Duration);

        private float ApplyBlessToPawn(Pawn caster, Pawn pawn, int durationTicks)
        {
            if (pawn?.health == null || IsMechanoid(pawn)) return 0f;

            if (Props.buffHediff != null)
            {
                Hediff buff = pawn.health.hediffSet.GetFirstHediffOfDef(Props.buffHediff);
                if (buff == null)
                {
                    buff = HediffMaker.MakeHediff(Props.buffHediff, pawn);
                    pawn.health.AddHediff(buff);
                }

                NeiyuFlowerSwordSkillUtility.TrySetHediffDuration(buff, durationTicks);
            }

            float healed = NeiyuPowerBalance.AbilitiesDisabled ? 0f : NeiyuFlowerSwordSkillUtility.HealAllInjuries(pawn);

            if (Props.moodThought != null && pawn.needs != null && pawn.needs.mood != null)
            {
                pawn.needs.mood.thoughts.memories.TryGainMemoryFast(Props.moodThought);
            }
            NeiyuFlowerArrayEmitter.PlayRecipient(pawn, NeiyuFlowerArrayPhase.Blessed,
                caster.thingIDNumber, Find.TickManager.TicksGame);
            return healed;
        }

        private static bool IsMechanoid(Pawn pawn)
        {
            return pawn?.RaceProps?.IsMechanoid == true;
        }
    }

    public class CompProperties_AbilityNeiyuFlowerToxinField : CompProperties_AbilityEffect
    {
        public ThingDef requiredWeapon;
        public float radius = 10f;
        public float severeFoodPoisoningSeverity = 0.25f;
        public float berserkChance = 0.10f;

        public CompProperties_AbilityNeiyuFlowerToxinField()
        {
            compClass = typeof(CompAbilityEffect_NeiyuFlowerToxinField);
        }
    }

    public class CompAbilityEffect_NeiyuFlowerToxinField : CompAbilityEffect_NeiyuFlowerArray
    {
        private new CompProperties_AbilityNeiyuFlowerToxinField Props => (CompProperties_AbilityNeiyuFlowerToxinField)props;

        private protected override float BaseRadius => Props.radius;
        private protected override Color PreviewColor => new(0.77f, 0.58f, 1f);
        private protected override NeiyuFlowerArrayPhase WarmupPhase => NeiyuFlowerArrayPhase.ToxinWarmup;

        public override bool ShouldHideGizmo
        {
            get
            {
                Pawn pawn = parent != null ? parent.pawn : null;
                return !NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(pawn, Props.requiredWeapon);
            }
        }

        public override bool GizmoDisabled(out string reason)
        {
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                reason = NeiyuPowerBalance.AbilitiesDisabledReason;
                return true;
            }

            Pawn caster = parent != null ? parent.pawn : null;
            if (!NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(caster, Props.requiredWeapon))
            {
                reason = "MX_NL_NeedFlowerForm".Translate().ToString();
                return true;
            }

            reason = null;
            return false;
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            int? warmupStart = WarmupStartTick;
            EndWarmupVisual();
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                return;
            }

            base.Apply(target, dest);

            Pawn caster = parent != null ? parent.pawn : null;
            Map map = caster != null ? caster.MapHeld : null;
            if (caster == null || map == null || !target.IsValid)
            {
                return;
            }

            IntVec3 center = target.Cell;
            float radius = Radius;
            int now = Find.TickManager.TicksGame;
            NeiyuFlowerArrayEmitter.Play(map, NeiyuVisualDefOf.MX_NY_ToxinBloom, VfxAnchor.At(center),
                NeiyuFlowerArrayPhase.ToxinBloom, radius, caster.thingIDNumber ^ (warmupStart ?? now), now);
            int affected = 0;
            bool frenzy = false;
            HashSet<Pawn> pawns = NeiyuFlowerSwordSkillUtility.CollectPawnsInRadius(map, center, radius);
            foreach (Pawn pawn in pawns)
            {
                if (!NeiyuFlowerSwordSkillUtility.IsHostile(caster, pawn))
                {
                    continue;
                }

                bool berserk = ApplyToxin(pawn, Props.severeFoodPoisoningSeverity, Props.berserkChance);
                frenzy |= berserk;
                NeiyuFlowerArrayPhase phase = berserk ? NeiyuFlowerArrayPhase.Berserk : NeiyuFlowerArrayPhase.Poisoned;
                NeiyuFlowerArrayEmitter.PlayRecipient(pawn, phase, caster.thingIDNumber, now);

                affected++;
            }

            if (affected <= 0)
            {
                CultivationService.State(caster)?.Reactions.Offer(ReactionFace.StunnedSilent, use: PawnReactions.Scene.Battle, wait: 120);
                Messages.Message("MX_NL_NoHostileInRange".Translate(), caster, MessageTypeDefOf.RejectInput);
            }
            else if (frenzy) CultivationService.State(caster)?.Reactions.Offer(ReactionFace.Giggle,
                use: PawnReactions.Scene.Battle, wait: 180);
        }

        private static bool ApplyToxin(Pawn pawn, float targetSeverity, float berserkChance)
        {
            ApplyFoodPoisoningSevere(pawn, targetSeverity);
            return pawn.mindState?.mentalStateHandler is { } handler && Rand.Chance(berserkChance) &&
                handler.TryStartMentalState(MentalStateDefOf.Berserk,
                    "MX_NL_FlowerToxinMentalStateReason".Translate().ToString(), false, false, false, null, false, false, false);
        }

        private static void ApplyFoodPoisoningSevere(Pawn pawn, float targetSeverity)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null)
            {
                return;
            }

            Hediff foodPoisoning = pawn.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.FoodPoisoning);
            if (foodPoisoning == null)
            {
                foodPoisoning = HediffMaker.MakeHediff(HediffDefOf.FoodPoisoning, pawn);
                pawn.health.AddHediff(foodPoisoning);
            }

            if (foodPoisoning.Severity < targetSeverity)
            {
                foodPoisoning.Severity = targetSeverity;
            }
        }
    }

    public class CompProperties_AbilityNeiyuSwordSkyfall : CompProperties_AbilityEffect
    {
        public ThingDef requiredWeapon;
        public ThingDef ascendFlyerDef;
        public ThingDef descendFlyerDef;
        public DamageDef impactDamageDef;
        public float impactRadius = 3f;
        public int impactDamage = 180;
        public float impactArmorPen = 999f;
        public HediffDef vulnerabilityHediff;
        public int vulnerabilityDurationTicks = 9000;
        public int warningDelayTicks = 36;
        public int ascendVisualTicks = 8;
        public int descendVisualTicks = 16;
        public int ascentPulseIntervalTicks = 2;
        public int descendPulseIntervalTicks = 2;
        public bool lockCasterDuringSkyfall = true;
        public float launchWeaponScale = 2f;
        public float landWeaponScale = 2.6f;
        public float launchWeaponAngle = 90f;
        public float landWeaponAngle = -90f;
        public string impactSoundDefName = "Thunder_OnMap";
        public float landingScreenShake = 0.16f;
        public int landingScreenShakeTicks = 20;
        public int landingDustBurstCount = 16;
        public float landingDustRadius = 2.8f;
        public float landingDustScale = 2.2f;

        public CompProperties_AbilityNeiyuSwordSkyfall()
        {
            compClass = typeof(CompAbilityEffect_NeiyuSwordSkyfall);
        }
    }

    public class CompAbilityEffect_NeiyuSwordSkyfall : CompAbilityEffect
    {
        public override bool CanCast => !NeiyuPowerBalance.AbilitiesDisabled && !ShouldHideGizmo;

        private enum SkyfallStage
        {
            None,
            Ascending,
            Warning,
            Descending
        }

        private new CompProperties_AbilityNeiyuSwordSkyfall Props => (CompProperties_AbilityNeiyuSwordSkyfall)props;

        private float snapshotRadius = -1f;
        private int snapshotDamage = -1, snapshotDuration = -1;
        private CultivationAbilityValues Values => CultivationService.AbilityValues(parent.pawn, parent.def);
        private float CurrentRadius => Values?.radius is >= 0f and var value ? value : Props.impactRadius;
        private int CurrentDamage => Values?.damage is >= 0 and var value ? value : Props.impactDamage;
        private int CurrentDuration => Values?.durationTicks is >= 0 and var value ? value : Props.vulnerabilityDurationTicks;
        private float ImpactRadius => stage != SkyfallStage.None && snapshotRadius >= 0f ? snapshotRadius : CurrentRadius;
        private int ImpactDamage => snapshotDamage >= 0 ? snapshotDamage : CurrentDamage;
        private int ImpactDuration => snapshotDuration >= 0 ? snapshotDuration : CurrentDuration;
        private SkyfallStage stage;
        private IntVec3 originCell;
        private IntVec3 targetCell;
        private IntVec3 landingCell;
        private int stageStartTick = -1;
        private int stageEndTick = -1;
        private int lastPulseTick = -99999;
        private Stance_Warmup visualStance;
        private Map visualMap;
        private VfxEmitterHandle groundVisual;
        private VfxEmitterHandle flightVisual;

        public override bool ShouldHideGizmo
        {
            get
            {
                Pawn pawn = parent != null ? parent.pawn : null;
                return !NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(pawn, Props.requiredWeapon);
            }
        }

        public override bool GizmoDisabled(out string reason)
        {
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                reason = NeiyuPowerBalance.AbilitiesDisabledReason;
                return true;
            }

            Pawn caster = parent != null ? parent.pawn : null;
            if (!NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(caster, Props.requiredWeapon))
            {
                reason = "MX_NL_NeedSwordForm".Translate().ToString();
                return true;
            }

            if (stage != SkyfallStage.None)
            {
                reason = "MX_NL_SkyfallInProgress".Translate().ToString();
                return true;
            }

            reason = null;
            return false;
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                if (throwMessages)
                {
                    Messages.Message(NeiyuPowerBalance.AbilitiesDisabledReason, MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }

            Pawn caster = parent != null ? parent.pawn : null;
            if (!NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(caster, Props.requiredWeapon))
            {
                if (throwMessages)
                {
                    Messages.Message("MX_NL_NeedSwordForm".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }

            if (stage != SkyfallStage.None)
            {
                if (throwMessages)
                {
                    Messages.Message("MX_NL_SkyfallInProgress".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }

            return base.Valid(target, throwMessages);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref snapshotRadius, "mx_cultivationSkyfallRadius", -1f);
            Scribe_Values.Look(ref snapshotDamage, "mx_cultivationSkyfallDamage", -1);
            Scribe_Values.Look(ref snapshotDuration, "mx_cultivationSkyfallDuration", -1);
            int stageInt = (int)stage;
            Scribe_Values.Look(ref stageInt, "mxnl_skyfall_stage", 0);
            Scribe_Values.Look(ref originCell, "mxnl_skyfall_originCell");
            Scribe_Values.Look(ref targetCell, "mxnl_skyfall_targetCell");
            Scribe_Values.Look(ref landingCell, "mxnl_skyfall_landingCell");
            Scribe_Values.Look(ref stageStartTick, "mxnl_skyfall_stageStartTick", -1);
            Scribe_Values.Look(ref stageEndTick, "mxnl_skyfall_stageEndTick", -1);
            Scribe_Values.Look(ref lastPulseTick, "mxnl_skyfall_lastPulseTick", -99999);
            stage = (SkyfallStage)stageInt;
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                LongEventHandler.ExecuteWhenFinished(RestoreVisuals);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                return;
            }

            base.Apply(target, dest);

            Pawn caster = parent != null ? parent.pawn : null;
            Map map = caster != null ? caster.MapHeld : null;
            if (caster == null || map == null || !target.IsValid)
            {
                return;
            }

            snapshotRadius = CurrentRadius;
            snapshotDamage = CurrentDamage;
            snapshotDuration = CurrentDuration;
            originCell = caster.Position;
            targetCell = target.Cell;
            if (!targetCell.InBounds(map))
            {
                targetCell = NeiyuFlowerSwordSkillUtility.ClampToMap(targetCell, map);
            }

            landingCell = FindLandingCell(map, targetCell, caster);
            BeginStage(SkyfallStage.Ascending, Props.ascendVisualTicks);
            ShowStageVisuals(caster, map);

            if (Props.lockCasterDuringSkyfall && caster.stances != null && caster.stances.stunner != null)
            {
                int lockTicks = Mathf.Max(1, Props.ascendVisualTicks + Props.warningDelayTicks + Props.descendVisualTicks + 30);
                caster.stances.stunner.StunFor(lockTicks, caster, addBattleLog: false, showMote: false);
            }

            NeiyuWeaponVisualHooks.Notify(caster, "SwordSkyfall_TakeoffTipUp", originCell, Props.launchWeaponScale, Props.launchWeaponAngle);
        }

        public override void CompTick()
        {
            base.CompTick();

            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                if (stage != SkyfallStage.None || visualStance != null)
                {
                    ClearStage();
                }
                return;
            }

            if (stage == SkyfallStage.None)
            {
                UpdateWarmupVisual();
                return;
            }

            Pawn caster = parent != null ? parent.pawn : null;
            Map map = caster != null ? caster.MapHeld : null;
            if (caster == null || map == null || !originCell.IsValid || !landingCell.IsValid)
            {
                ClearStage();
                return;
            }

            int now = Find.TickManager != null ? Find.TickManager.TicksGame : 0;
            if (caster.Spawned)
            {
                if (visualMap != map)
                    ShowStageVisuals(caster, map);
                groundVisual.Host?.Maintain(groundVisual);
                flightVisual.Host?.Maintain(flightVisual);
            }
            else if (visualMap != null)
            {
                ClearVisuals();
            }

            switch (stage)
            {
                case SkyfallStage.Ascending:
                    TickAscending(caster, map, now);
                    break;
                case SkyfallStage.Warning:
                    TickWarning(caster, map, now);
                    break;
                case SkyfallStage.Descending:
                    TickDescending(caster, map, now);
                    break;
            }
        }

        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            if (!target.IsValid)
            {
                return;
            }

            GenDraw.DrawRadiusRing(target.Cell, CurrentRadius, Color.red);
        }

        private void RestoreVisuals()
        {
            Pawn caster = parent.pawn;
            if (!caster.Spawned || NeiyuPowerBalance.AbilitiesDisabled)
                return;

            if (stage == SkyfallStage.None)
                UpdateWarmupVisual();
            else if (originCell.IsValid && landingCell.IsValid && Find.TickManager.TicksGame < stageEndTick)
                ShowStageVisuals(caster, caster.Map);
        }

        private void UpdateWarmupVisual()
        {
            Pawn caster = parent.pawn;
            if (!caster.Spawned || parent.verb.WarmupStance is not { } stance)
            {
                if (visualStance != null) ClearVisuals();
                return;
            }

            if (visualStance != stance || visualMap != caster.Map)
            {
                ClearVisuals();
                visualStance = stance;
                visualMap = caster.Map;
                groundVisual = NeiyuSkyfallEmitter.Play(visualMap, VfxAnchor.Follow(caster), NeiyuSkyfallEffect.Warmup, 1.25f,
                    caster.thingIDNumber ^ stance.startedTick, stance.startedTick, Find.TickManager.TicksGame + stance.ticksLeft + 1);
                if (caster.CurJob?.ability == parent)
                    caster.jobs.curDriver?.AddFinishAction(_ =>
                    {
                        if (visualStance == stance) ClearVisuals();
                    });
            }
            groundVisual.Host?.Maintain(groundVisual);
        }

        private void ShowStageVisuals(Pawn caster, Map map)
        {
            ClearVisuals();
            if (!caster.Spawned)
                return;

            visualMap = map;
            int seed = unchecked(caster.thingIDNumber * 397) ^ stageStartTick;
            if (stage == SkyfallStage.Ascending)
            {
                NeiyuSkyfallVisualTracker.BeginAscent(caster, stageStartTick, stageEndTick);
                groundVisual = NeiyuSkyfallEmitter.Play(map, VfxAnchor.At(originCell), NeiyuSkyfallEffect.Takeoff, 1.65f,
                    seed, stageStartTick, stageEndTick);
                flightVisual = NeiyuSkyfallEmitter.Play(map, VfxAnchor.Follow(caster), NeiyuSkyfallEffect.Ascent, 0f,
                    seed, stageStartTick, stageEndTick);
                return;
            }

            bool descending = stage == SkyfallStage.Descending;
            int warningStart = descending ? stageStartTick - Mathf.Max(1, Props.warningDelayTicks) : stageStartTick;
            int warningEnd = descending ? stageEndTick : stageEndTick + Mathf.Max(1, Props.descendVisualTicks);
            groundVisual = NeiyuSkyfallEmitter.Play(map, VfxAnchor.At(landingCell), NeiyuSkyfallEffect.Warning, ImpactRadius,
                unchecked(caster.thingIDNumber * 397) ^ warningStart, warningStart, warningEnd);
            if (descending)
            {
                NeiyuSkyfallVisualTracker.BeginDescending(caster, stageStartTick, stageEndTick);
                flightVisual = NeiyuSkyfallEmitter.Play(map, VfxAnchor.Follow(caster), NeiyuSkyfallEffect.Dive, 0f,
                    seed, stageStartTick, stageEndTick);
            }
            else
            {
                NeiyuSkyfallVisualTracker.BeginWarning(caster, stageStartTick, stageEndTick);
            }
        }

        private void ClearVisuals()
        {
            groundVisual.Host?.Destroy(groundVisual);
            flightVisual.Host?.Destroy(flightVisual);
            groundVisual = default;
            flightVisual = default;
            visualStance = null;
            visualMap = null;
        }

        private void TickAscending(Pawn caster, Map map, int now)
        {
            int interval = Mathf.Max(1, Props.ascentPulseIntervalTicks);
            if (now - lastPulseTick >= interval)
            {
                float progress = StageProgress(now);
                NeiyuWeaponVisualHooks.Notify(caster, "SwordSkyfall_AscentLoop", originCell, Mathf.Lerp(Props.launchWeaponScale, Props.launchWeaponScale + 0.45f, progress), Props.launchWeaponAngle);
                lastPulseTick = now;
            }

            if (now >= stageEndTick)
            {
                BeginStage(SkyfallStage.Warning, Props.warningDelayTicks);
                ShowStageVisuals(caster, map);
                NeiyuWeaponVisualHooks.Notify(caster, "SwordSkyfall_TargetWarning", landingCell, Props.landWeaponScale, Props.landWeaponAngle);
            }
        }

        private void TickWarning(Pawn caster, Map map, int now)
        {
            if (now >= stageEndTick)
            {
                BeginStage(SkyfallStage.Descending, Props.descendVisualTicks);
                IntVec3 dropCell = FindLandingCell(map, landingCell, caster);
                if (caster.Spawned && caster.MapHeld == map && dropCell.IsValid && dropCell.InBounds(map) && dropCell != caster.Position)
                {
                    caster.Position = dropCell;
                    caster.Notify_Teleported();
                }
                landingCell = dropCell;
                ShowStageVisuals(caster, map);
            }
        }

        private void TickDescending(Pawn caster, Map map, int now)
        {
            int interval = Mathf.Max(1, Props.descendPulseIntervalTicks);
            if (now - lastPulseTick >= interval)
            {
                float progress = StageProgress(now);
                NeiyuWeaponVisualHooks.Notify(caster, "SwordSkyfall_DescendLoop", landingCell, Mathf.Lerp(Props.landWeaponScale + 0.5f, Props.landWeaponScale, progress), Props.landWeaponAngle);
                lastPulseTick = now;
            }

            if (now >= stageEndTick)
            {
                IntVec3 impactCell = landingCell.IsValid ? landingCell : caster.Position;
                DoImpact(caster, map, impactCell);
                ClearStage();
            }
        }

        private float StageProgress(int now)
        {
            if (stageEndTick <= stageStartTick)
            {
                return 1f;
            }

            return Mathf.Clamp01((now - stageStartTick) / (float)(stageEndTick - stageStartTick));
        }

        private void BeginStage(SkyfallStage nextStage, int durationTicks)
        {
            int now = Find.TickManager != null ? Find.TickManager.TicksGame : 0;
            stage = nextStage;
            stageStartTick = now;
            stageEndTick = now + Mathf.Max(1, durationTicks);
            lastPulseTick = -99999;
        }

        private void ClearStage()
        {
            ClearVisuals();
            Pawn caster = parent != null ? parent.pawn : null;
            if (caster != null)
            {
                NeiyuSkyfallVisualTracker.Clear(caster);
            }

            stage = SkyfallStage.None;
            stageStartTick = -1;
            stageEndTick = -1;
            lastPulseTick = -99999;
        }

        private IntVec3 FindLandingCell(Map map, IntVec3 desired, Pawn caster)
        {
            if (map == null)
            {
                return desired;
            }

            IntVec3 cell = desired;
            if (!cell.IsValid || !cell.InBounds(map))
            {
                cell = NeiyuFlowerSwordSkillUtility.ClampToMap(cell, map);
            }

            if (JumpUtility.ValidJumpTarget(caster, map, cell))
            {
                return cell;
            }

            int count = GenRadial.NumCellsInRadius(3.9f);
            for (int i = 0; i < count; i++)
            {
                IntVec3 c = cell + GenRadial.RadialPattern[i];
                if (JumpUtility.ValidJumpTarget(caster, map, c))
                {
                    return c;
                }
            }

            return caster != null ? caster.Position : cell;
        }

        private void DoImpact(Pawn caster, Map map, IntVec3 center)
        {
            int now = Find.TickManager.TicksGame;
            NeiyuSkyfallEmitter.Play(map, VfxAnchor.At(center), NeiyuSkyfallEffect.Impact, ImpactRadius,
                unchecked(caster.thingIDNumber * 397) ^ now, now, now + 46);
            NeiyuWeaponVisualHooks.Notify(caster, "SwordSkyfall_LandTipDown", center, Props.landWeaponScale, Props.landWeaponAngle);

            if (!Props.impactSoundDefName.NullOrEmpty())
            {
                SoundDef impactSound = DefDatabase<SoundDef>.GetNamedSilentFail(Props.impactSoundDefName);
                impactSound?.PlayOneShot(new TargetInfo(center, map));
            }

            if (Find.CurrentMap == map && Props.landingScreenShake > 0f && Find.CameraDriver != null && Find.CameraDriver.shaker != null)
            {
                if (Props.landingScreenShakeTicks > 0)
                {
                    Find.CameraDriver.shaker.DoShake(Props.landingScreenShake, Props.landingScreenShakeTicks);
                }
                else
                {
                    Find.CameraDriver.shaker.DoShake(Props.landingScreenShake);
                }
            }

            int dustCount = Mathf.Max(0, Props.landingDustBurstCount);
            if (dustCount > 0)
            {
                Vector3 centerPos = center.ToVector3Shifted();
                for (int i = 0; i < dustCount; i++)
                {
                    float angleDeg = Rand.Range(0f, 360f);
                    float radius = Props.landingDustRadius * Mathf.Sqrt(Rand.Value);
                    float rad = angleDeg * 0.0174532924f;
                    Vector3 puffPos = centerPos + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
                    FleckMaker.ThrowDustPuff(puffPos, map, Props.landingDustScale * Rand.Range(0.8f, 1.25f));
                }
            }

            DamageDef damageDef = Props.impactDamageDef ?? DamageDefOf.Bomb;
            bool connected = false;
            HashSet<Pawn> pawns = NeiyuFlowerSwordSkillUtility.CollectPawnsInRadius(map, center, ImpactRadius);
            foreach (Pawn pawn in pawns)
            {
                if (!NeiyuFlowerSwordSkillUtility.IsHostile(caster, pawn))
                {
                    continue;
                }

                connected = true;
                DamageInfo dinfo = new(damageDef, ImpactDamage, Props.impactArmorPen, -1f, caster);
                if (!NeiyuPowerBalance.AbilitiesDisabled)
                {
                    dinfo.SetIgnoreArmor(true);
                }
                pawn.TakeDamage(dinfo);

                if (Props.vulnerabilityHediff != null)
                {
                    Hediff v = pawn.health.hediffSet.GetFirstHediffOfDef(Props.vulnerabilityHediff);
                    if (v == null)
                    {
                        v = HediffMaker.MakeHediff(Props.vulnerabilityHediff, pawn);
                        pawn.health.AddHediff(v);
                    }
                    NeiyuFlowerSwordSkillUtility.TrySetHediffDuration(v, ImpactDuration);
                }
            }
            if (!connected) CultivationService.State(caster)?.Reactions.Offer(ReactionFace.StunnedSilent,
                use: PawnReactions.Scene.Battle, wait: 180);
        }
    }
    public class CompProperties_AbilityNeiyuSwordExecution : CompProperties_AbilityEffect
    {
        public ThingDef requiredWeapon;
        public ThingDef flyerDef;
        public int backstepCells = 2;
        public int dashDamage = 320;
        public float backstepWeaponScale = 1.8f;
        public float backstepWeaponAngle = 180f;
        public float dashWeaponScale = 2.4f;
        public float dashWeaponAngle = 0f;
        public float uppercutWeaponScale = 2.6f;
        public float uppercutWeaponAngle = 25f;

        public CompProperties_AbilityNeiyuSwordExecution()
        {
            compClass = typeof(CompAbilityEffect_NeiyuSwordExecution);
        }
    }

    public class CompAbilityEffect_NeiyuSwordExecution : CompAbilityEffect
    {
        public override bool CanCast => !NeiyuPowerBalance.AbilitiesDisabled && !ShouldHideGizmo;

        private Stance_Warmup visualStance;
        private VfxEmitterHandle warmupVisual;
        private int warmupDurationTicks;

        private new CompProperties_AbilityNeiyuSwordExecution Props => (CompProperties_AbilityNeiyuSwordExecution)props;

        public override bool ShouldHideGizmo
        {
            get
            {
                Pawn pawn = parent != null ? parent.pawn : null;
                return !NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(pawn, Props.requiredWeapon);
            }
        }

        public override bool GizmoDisabled(out string reason)
        {
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                reason = NeiyuPowerBalance.AbilitiesDisabledReason;
                return true;
            }

            Pawn caster = parent != null ? parent.pawn : null;
            if (!NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(caster, Props.requiredWeapon))
            {
                reason = "MX_NL_NeedSwordForm".Translate().ToString();
                return true;
            }

            reason = null;
            return false;
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                if (throwMessages)
                {
                    Messages.Message(NeiyuPowerBalance.AbilitiesDisabledReason, MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }

            Pawn caster = parent != null ? parent.pawn : null;
            if (!NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(caster, Props.requiredWeapon))
            {
                if (throwMessages)
                {
                    Messages.Message("MX_NL_NeedSwordForm".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }

            Pawn targetPawn = target.Pawn;
            if (targetPawn == null)
            {
                if (throwMessages)
                {
                    Messages.Message("MX_NL_MustTargetPawn".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }

            if (!NeiyuFlowerSwordSkillUtility.IsHostile(caster, targetPawn))
            {
                if (throwMessages)
                {
                    Messages.Message("MX_NL_TargetMustBeHostile".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }

            return base.Valid(target, throwMessages);
        }

        public override void CompTick()
        {
            base.CompTick();
            UpdateWarmupVisual();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                LongEventHandler.ExecuteWhenFinished(UpdateWarmupVisual);
        }

        private void UpdateWarmupVisual()
        {
            Pawn caster = parent.pawn;
            if (parent.verb.WarmupStance is not { } stance
                || stance.focusTarg.Pawn is not { Spawned: true, Dead: false } victim
                || caster.Map != victim.Map || NeiyuPowerBalance.AbilitiesDisabled
                || !NeiyuFlowerSwordSkillUtility.HasRequiredWeapon(caster, Props.requiredWeapon))
            {
                if (visualStance != null)
                    EndWarmupVisual();
                return;
            }

            Map map = caster.Map;
            Vector3 direction = AimDirection(caster, victim.DrawPos);
            if (visualStance != stance || (warmupVisual.Host is { } host && host.Map != map))
            {
                EndWarmupVisual();
                visualStance = stance;
                // Stun stops ticksLeft. Read the same adjusted duration the verb used to create the stance.
                int nominalTicks = (parent.verb.WarmupTime * caster.GetStatValue(StatDefOf.AimingDelayFactor)).SecondsToTicks();
                warmupDurationTicks = Mathf.Max(1, Mathf.Max(nominalTicks, stance.ticksLeft));
                warmupVisual = NeiyuBeheadingEmitter.Play(map, NeiyuVisualDefOf.MX_NY_BeheadingWarmup,
                    VfxAnchor.Follow(caster), NeiyuBeheadingPhase.Warmup, direction, 1.65f, 1.05f,
                    stance.startedTick, caster.thingIDNumber ^ stance.startedTick);
                if (caster.CurJob?.ability == parent)
                    caster.jobs.curDriver?.AddFinishAction(_ =>
                    {
                        if (visualStance == stance)
                            EndWarmupVisual();
                    });
            }

            if (warmupVisual.Host is { } visualHost
                && visualHost.TryGetEmitter(warmupVisual, out NeiyuBeheadingEmitter visual))
            {
                visual.Direction = direction;
                visual.WarmupProgress = Mathf.Clamp01(1f - (float)stance.ticksLeft / warmupDurationTicks);
                visualHost.Maintain(warmupVisual);
            }
        }

        private void EndWarmupVisual()
        {
            warmupVisual.Host?.Destroy(warmupVisual);
            warmupVisual = default;
            visualStance = null;
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            EndWarmupVisual();
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                return;
            }

            base.Apply(target, dest);

            Pawn caster = parent != null ? parent.pawn : null;
            Pawn victim = target.Pawn;
            Map map = caster != null ? caster.MapHeld : null;
            if (caster == null || victim == null || map == null || !victim.Spawned || victim.MapHeld != map)
            {
                return;
            }

            IntVec3 step = NeiyuFlowerSwordSkillUtility.StepDirectionAwayFrom(caster.Position, victim.Position);
            IntVec3 backCell = caster.Position + step * Mathf.Max(1, Props.backstepCells);
            backCell = NeiyuFlowerSwordSkillUtility.ClampToMap(backCell, map);
            if (backCell != caster.Position && backCell.Standable(map))
            {
                caster.Position = backCell;
                caster.Notify_Teleported();
            }

            NeiyuWeaponVisualHooks.Notify(caster, "SwordExecute_BackstepTipAway", caster.Position, Props.backstepWeaponScale, Props.backstepWeaponAngle);

            ExecuteDash(caster, victim, map, target);
        }

        private void ExecuteDash(Pawn caster, Pawn victim, Map map, LocalTargetInfo target)
        {
            if (caster == null || victim == null || map == null || victim.Destroyed || victim.Dead || !victim.Spawned)
            {
                return;
            }

            IntVec3 landingCell = FindLandingCell(caster, victim, map);
            if (landingCell.IsValid && landingCell != caster.Position)
            {
                Vector3 start = caster.Position.ToVector3Shifted();
                Vector3 end = landingCell.ToVector3Shifted();
                Vector3 route = end - start;
                float distance = route.magnitude;
                int now = Find.TickManager.TicksGame;
                NeiyuBeheadingEmitter.Play(map, NeiyuVisualDefOf.MX_NY_BeheadingDash, VfxAnchor.At((start + end) * 0.5f),
                    NeiyuBeheadingPhase.Dash, route / distance, distance * 0.5f + 0.38f, 0.94f,
                    now, caster.thingIDNumber ^ now);

                caster.Position = landingCell;
                caster.Notify_Teleported();
            }

            OnJumpCompleted(landingCell.IsValid ? landingCell : caster.Position, target);
        }

        public void OnJumpCompleted(IntVec3 origin, LocalTargetInfo target)
        {
            Pawn caster = parent != null ? parent.pawn : null;
            Pawn victim = target.Pawn;
            Map map = caster != null ? caster.MapHeld : null;
            if (caster == null || !caster.Spawned || caster.Dead || victim == null || !victim.Spawned
                || victim.Dead || victim.Map != map || !NeiyuFlowerSwordSkillUtility.IsHostile(caster, victim))
                return;

            IntVec3 hitCell = victim.Position;
            NeiyuWeaponVisualHooks.Notify(caster, "SwordExecute_DashTipForward", hitCell, Props.dashWeaponScale, Props.dashWeaponAngle);

            Vector3 impact = victim.DrawPos;
            Vector3 headOffset = default;
            Vector3 forward = AimDirection(caster, impact);
            if (victim.RaceProps.Humanlike && victim.story?.bodyType != null
                && victim.GetPosture() == PawnPosture.Standing && !victim.Crawling)
                headOffset = victim.Drawer.renderer.BaseHeadOffsetAt(victim.Rotation) * 0.72f;
            caster.rotationTracker?.Face(victim.DrawPos);
            caster.Drawer.Notify_MeleeAttackOn(victim);

            NeiyuBeheadingPhase? phase = DecapitateTarget(caster, victim);
            CultivationService.State(caster)?.Reactions.ExecutionFinished(phase == NeiyuBeheadingPhase.HeadCut);
            if (phase is { } outcome)
            {
                if (outcome == NeiyuBeheadingPhase.HeadCut)
                    impact += headOffset;
                int now = Find.TickManager.TicksGame;
                Vector3 across = new(-forward.z, 0f, forward.x);
                NeiyuBeheadingEmitter.Play(map, NeiyuVisualDefOf.MX_NY_BeheadingImpact, VfxAnchor.At(impact),
                    outcome, across, 2.75f, 2.40f, now, victim.thingIDNumber ^ caster.thingIDNumber ^ now);
            }

            NeiyuWeaponVisualHooks.Notify(caster, "SwordExecute_UppercutSlash", hitCell, Props.uppercutWeaponScale, Props.uppercutWeaponAngle);
        }

        private static Vector3 AimDirection(Pawn caster, Vector3 point)
        {
            Vector3 direction = point - caster.DrawPos;
            direction.y = 0f;
            return direction.sqrMagnitude > 0.001f ? direction.normalized : caster.Rotation.FacingCell.ToVector3();
        }

        private NeiyuBeheadingPhase? DecapitateTarget(Pawn caster, Pawn victim)
        {
            if (victim == null || victim.health == null || victim.health.hediffSet == null)
            {
                return null;
            }

            if (NeiyuPowerBalance.AbilitiesDisabled) return null;

            BodyPartRecord head = victim.health.hediffSet.GetNotMissingParts().FirstOrDefault(p => p.def == BodyPartDefOf.Head);
            if (head != null)
            {
                DamageInfo execution = new(DamageDefOf.ExecutionCut, 1f, 0f, -1f, caster, head, caster.equipment?.Primary?.def);
                if (ExecutionGuard.TryNegate(victim, execution)) return null;
                victim.health.AddHediff(HediffDefOf.MissingBodyPart, head, execution);
                return NeiyuBeheadingPhase.HeadCut;
            }

            if (!victim.Dead && Props.dashDamage > 0)
            {
                int amount = CultivationService.AbilityValues(caster, parent.def)?.headlessDamage ?? Props.dashDamage;
                DamageInfo hit = new(DamageDefOf.Cut, amount, 0f, -1f, caster);
                hit.SetIgnoreArmor(true);
                victim.TakeDamage(hit);
                return NeiyuBeheadingPhase.BodyHit;
            }

            return null;
        }

        private IntVec3 FindLandingCell(Pawn caster, Pawn victim, Map map)
        {
            if (caster == null || victim == null || map == null)
            {
                return IntVec3.Invalid;
            }

            IntVec3 preferred = victim.Position + NeiyuFlowerSwordSkillUtility.StepDirectionAwayFrom(victim.Position, caster.Position);
            preferred = NeiyuFlowerSwordSkillUtility.ClampToMap(preferred, map);

            bool found = false;
            IntVec3 bestCell = IntVec3.Invalid;
            int bestScore = int.MaxValue;

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(victim.Position, 1.9f, true))
            {
                if (!cell.InBounds(map) || cell == victim.Position || !cell.Standable(map))
                {
                    continue;
                }

                bool blockedByPawn = false;
                List<Thing> things = cell.GetThingList(map);
                for (int index = 0; index < things.Count; index++)
                {
                    Pawn pawn = things[index] as Pawn;
                    if (pawn != null && pawn != caster && pawn != victim)
                    {
                        blockedByPawn = true;
                        break;
                    }
                }

                if (blockedByPawn)
                {
                    continue;
                }

                int dx = cell.x - preferred.x;
                int dz = cell.z - preferred.z;
                int score = dx * dx + dz * dz;
                if (!found || score < bestScore)
                {
                    found = true;
                    bestScore = score;
                    bestCell = cell;
                }
            }

            return found ? bestCell : caster.Position;
        }
    }

    [HarmonyPatch(typeof(Pawn_DrawTracker), "DrawPos", MethodType.Getter)]
    public static class Patch_MXNeiyuSkyfall_DrawPos
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn ___pawn, ref Vector3 __result)
        {
            Pawn pawn = ___pawn;
            if (pawn == null || pawn.Destroyed || !pawn.Spawned)
            {
                return;
            }

            if (NeiyuSkyfallVisualTracker.TryGetOffset(pawn, out Vector3 offset))
            {
                __result += offset;
            }
        }
    }

    [HarmonyPatch(typeof(Need_Food), nameof(Need_Food.NeedInterval))]
    public static class Patch_MXNeiyuSword_HungerFloor
    {
            private static ThingDef cachedSwordDef;
        private static bool swordDefResolved;

        private static ThingDef SwordDef
        {
            get
            {
                if (!swordDefResolved)
                {
                    cachedSwordDef = DefDatabase<ThingDef>.GetNamedSilentFail("MX_Neiyu_Form_Weapon");
                    swordDefResolved = true;
                }

                return cachedSwordDef;
            }
        }

        [HarmonyPostfix]
        public static void Postfix(Need_Food __instance, Pawn ___pawn)
        {
            if (__instance == null)
            {
                return;
            }

            Pawn pawn = ___pawn;
            if (pawn == null || pawn.equipment == null || pawn.equipment.Primary == null)
            {
                return;
            }

            ThingDef swordDef = SwordDef;
            if (swordDef == null || pawn.equipment.Primary.def != swordDef)
            {
                return;
            }

            float hungerFloor = NeiyuPowerBalance.HungerFloorPercent;
            if (hungerFloor > 0f && __instance.CurLevelPercentage < hungerFloor)
            {
                __instance.CurLevelPercentage = hungerFloor;
            }
        }
    }
}
