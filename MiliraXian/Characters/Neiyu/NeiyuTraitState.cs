using System;
using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Common;
using MiliraXian.Characters.Neiyu.Cultivation;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MiliraXian.Characters.Neiyu
{
    [DefOf]
    public static class NeiyuTraitDefOf
    {
        public static TraitDef MX_Neiyu_SoulRemnant;
        public static TraitDef MX_Neiyu_IdleSleeper;
        public static TraitDef MX_Neiyu_Nishang;
        public static HediffDef MX_Neiyu_SoulRemnantState;
        public static HediffDef MX_Neiyu_SoulRecovery;
        public static JobDef MX_Neiyu_ExtraNutrition;
        public static JobDef MX_Neiyu_IdleSleep;
        public static JobDef MX_Neiyu_RecoverSoul;

        static NeiyuTraitDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(NeiyuTraitDefOf));
    }

    public class NeiyuSoulRemnantExtension : DefModExtension
    {
        public float dailyStorageLimit = 5f;
        public float dailyAutomaticNutrition = 2f;
        [MustTranslate] public string extraNutritionLabel;
        [MustTranslate] public string extraNutritionDescription;
        [MustTranslate] public string nutritionStatusFormat;
    }

    public class Hediff_NeiyuSoulRemnant : HediffWithComps
    {
        private bool allowExtraNutrition;
        private int nutritionDay = -1;
        private float nutritionStoredToday;

        private NeiyuSoulRemnantExtension Rules => def.GetModExtension<NeiyuSoulRemnantExtension>();
        public bool Active => CharacterTraitEffects.Grants(pawn, def);
        // Severity is the sole saved authority for cumulative nutrition; stages are authored in XML.
        public override bool ShouldRemove => false;
        public override bool Visible => Active;
        public override HediffStage CurStage => Active ? base.CurStage : null;
        private int CurrentDay => GenLocalDate.Year(pawn) * GenDate.DaysPerYear + GenLocalDate.DayOfYear(pawn);
        public float StoredToday => CurrentDay > nutritionDay ? 0f : nutritionStoredToday;
        public float AutomaticNutritionWanted => Active && allowExtraNutrition && !NeiyuSoulRecoveryUtility.IsRecovering(pawn)
            ? Mathf.Max(0f, Mathf.Min(Mathf.Min(Rules.dailyAutomaticNutrition, Rules.dailyStorageLimit) - StoredToday, def.maxSeverity - Severity)) : 0f;

        internal int AutomaticServingCount(float nutritionPerServing, int availableServings, int maxPerMeal)
        {
            float remaining = AutomaticNutritionWanted;
            if (availableServings <= 0 || !float.IsFinite(nutritionPerServing)
                || nutritionPerServing <= 0f || nutritionPerServing >= remaining) return 0;

            int available = maxPerMeal > 0 ? Math.Min(availableServings, maxPerMeal) : availableServings;
            int count = (int)Math.Min(available, Math.Ceiling(remaining / (double)nutritionPerServing) - 1d);
            return count * nutritionPerServing < remaining ? count : count - 1;
        }

        public void RecordSurplus(float nutrition, bool automatic)
        {
            if (!Active || nutrition <= 0f || !float.IsFinite(nutrition)) return;
            int day = CurrentDay;
            if (day > nutritionDay)
            {
                nutritionDay = day;
                nutritionStoredToday = 0f;
            }
            float limit = automatic ? Mathf.Min(Rules.dailyStorageLimit, Rules.dailyAutomaticNutrition) : Rules.dailyStorageLimit;
            float stored = Mathf.Min(nutrition, Mathf.Max(0f, limit - nutritionStoredToday), def.maxSeverity - Severity);
            if (stored <= 0f) return;
            nutritionStoredToday += stored;
            Severity += stored;
        }

        public void ResetBodyGrowth()
        {
            // Death resets only body growth, never perk/cultivation progress, abilities or
            // today's already-used allowance. Repeated deaths cannot reopen the daily cap.
            Severity = 0f;
        }

        public override string LabelInBrackets => $"{Severity:0.##}/{def.maxSeverity:0.##}";

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            if (!Active || pawn.Faction != Faction.OfPlayer) yield break;
            yield return new Command_Toggle
            {
                defaultLabel = Rules.extraNutritionLabel,
                defaultDesc = Rules.extraNutritionDescription + "\n\n" + string.Format(Rules.nutritionStatusFormat,
                    Severity.ToString("0.##"), def.maxSeverity.ToString("0.##"), StoredToday.ToString("0.##"), Rules.dailyStorageLimit.ToString("0.##")),
                icon = TexCommand.ForbidOff,
                isActive = () => allowExtraNutrition,
                toggleAction = ToggleExtraNutrition
            };
        }

        private void ToggleExtraNutrition()
        {
            allowExtraNutrition = !allowExtraNutrition;
            if (!allowExtraNutrition && pawn.CurJobDef == NeiyuTraitDefOf.MX_Neiyu_ExtraNutrition)
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref allowExtraNutrition, "allowExtraNutrition", false);
            Scribe_Values.Look(ref nutritionDay, "nutritionDay", -1);
            Scribe_Values.Look(ref nutritionStoredToday, "nutritionStoredToday", 0f);
        }

        internal static Hediff_NeiyuSoulRemnant Get(Pawn pawn) =>
            pawn?.health?.hediffSet?.GetFirstHediffOfDef(NeiyuTraitDefOf.MX_Neiyu_SoulRemnantState) as Hediff_NeiyuSoulRemnant;
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.Ingested))]
    internal static class Patch_NeiyuSoulNutrition
    {
        private static bool Prefix(Thing __instance, Pawn ingester, ref float nutritionWanted, ref float __result,
            out (Hediff_NeiyuSoulRemnant soul, float foodDeficit, bool automatic) __state)
        {
            var soul = Hediff_NeiyuSoulRemnant.Get(ingester);
            if (__instance.def.IsNutritionGivingIngestible)
                CultivationService.State(ingester)?.Reactions.BeginMeal(__instance.def);
            Need_Food food = ingester?.needs?.food;
            bool automatic = ingester?.CurJobDef == NeiyuTraitDefOf.MX_Neiyu_ExtraNutrition;
            float deficit = food == null ? 0f : Mathf.Max(0f, food.MaxLevel - food.CurLevel);
            __state = (soul, deficit, automatic);
            if (!automatic) return true;

            if (soul != null && __instance is not Corpse && __instance.def.IsNutritionGivingIngestible && __instance.IngestibleNow)
            {
                float nutrition = FoodUtility.NutritionForEater(ingester, __instance);
                int available = Math.Min(__instance.stackCount, ingester.CurJob.count);
                int count = soul.AutomaticServingCount(nutrition, available, __instance.def.ingestible.maxNumToIngestAtOnce);
                if (count > 0)
                {
                    // Vanilla rounds the requested nutrition up to a whole serving count.
                    nutritionWanted = (count - 0.5f) * nutrition;
                    return true;
                }
            }

            __result = 0f;
            return false;
        }

        private static void Postfix(Thing __instance, Pawn ingester, float __result,
            (Hediff_NeiyuSoulRemnant soul, float foodDeficit, bool automatic) __state)
        {
            if (ingester.Dead || !__instance.def.IsNutritionGivingIngestible) return;
            // Thing.Ingested returns actual nutrition before callers fill/clamp the food need.
            // Ordinary sustenance always wins; only otherwise-wasted surplus becomes growth.
            var soul = __state.soul;
            float before = soul?.Severity ?? 0f;
            int stage = soul?.CurStageIndex ?? 0;
            if (soul?.Active == true) soul.RecordSurplus(Mathf.Max(0f, __result - __state.foodDeficit), __state.automatic);
            CultivationService.State(ingester)?.Reactions.FinishMeal(__result, soul?.CurStageIndex > stage,
                __state.automatic && soul?.Severity > before);
        }
    }

    public class Hediff_NeiyuSoulRecovery : HediffWithComps
    {
        // HealthTick removes hediffs by index. Finish cleaning in the tick phase before it can remove this protection.
        public override bool ShouldRemove => base.ShouldRemove && !HasRebirthDamage;

        private bool HasRebirthDamage => pawn.health.hediffSet.hediffs.Exists(CharacterHealthUtility.CanClearForRebirth);

        public override void PostTick()
        {
            base.PostTick();
            if (!base.ShouldRemove && !pawn.IsHashIntervalTick(60)) return;

            if (HasRebirthDamage) CharacterHealthUtility.RestoreForRebirth(pawn);
            CharacterHealthUtility.ClearControlStates(pawn);
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            if (pawn.CurJobDef == NeiyuTraitDefOf.MX_Neiyu_RecoverSoul)
                pawn.jobs.EndCurrentJob(JobCondition.Succeeded, startNewJob: false);
            if (GetComp<HediffComp_Disappears>()?.ticksToDisappear <= 0)
                CultivationService.State(pawn)?.Reactions.WakeFromRecovery();
        }
    }

    internal static class NeiyuSoulRecoveryUtility
    {
        internal static bool IsRecovering(Pawn pawn) =>
            pawn?.health?.hediffSet?.HasHediff(NeiyuTraitDefOf.MX_Neiyu_SoulRecovery) == true;

        internal static bool TryPreventDeath(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || Hediff_NeiyuSoulRemnant.Get(pawn) is not { Active: true } soul) return false;
            bool alreadyRecovering = IsRecovering(pawn);
            CharacterHealthUtility.RestoreForRebirth(pawn);
            if (alreadyRecovering) return true;

            soul.ResetBodyGrowth();
            CharacterHealthUtility.ClearControlStates(pawn);
            // A pawn killed by starvation must not rebuild malnutrition throughout the
            // uninterruptible sleep. This restores sustenance, never stored body growth.
            if (pawn.needs?.food is { } food) food.CurLevel = Mathf.Max(food.CurLevel, food.MaxLevel * 0.5f);
            pawn.jobs?.StopAll();
            if (pawn.drafter != null) pawn.drafter.Drafted = false;
            Building_Bed bed = FindRecoveryBed(pawn, out IntVec3 cell, out bool useBed);
            if (bed != null) MoveToRecoveryPosition(pawn, bed.Map, cell);
            // Without any usable bed, recovery still preserves the pawn and runs on the
            // ground (or in its world holder) rather than silently allowing death.
            pawn.health.AddHediff(NeiyuTraitDefOf.MX_Neiyu_SoulRecovery);
            if (pawn.Spawned && pawn.jobs != null)
                pawn.jobs.StartJob(MakeRecoveryJob(pawn, useBed ? bed : null), JobCondition.InterruptForced);
            return true;
        }

        private static Job MakeRecoveryJob(Pawn pawn, Building_Bed bed)
        {
            Job job = bed != null
                ? JobMaker.MakeJob(NeiyuTraitDefOf.MX_Neiyu_RecoverSoul, bed)
                : JobMaker.MakeJob(NeiyuTraitDefOf.MX_Neiyu_RecoverSoul, pawn.Position);
            job.forceSleep = true;
            job.ignoreForbidden = true;
            return job;
        }

        private static Building_Bed FindRecoveryBed(Pawn pawn, out IntVec3 cell, out bool useBed)
        {
            Building_Bed owned = pawn.ownership?.OwnedBed;
            if (owned is { Spawned: true } && !owned.IsBurning() && TryGetRecoveryCell(owned, pawn, out cell, out useBed))
                return owned;

            Building_Bed best = null;
            float distance = float.MaxValue;
            cell = IntVec3.Invalid;
            useBed = false;
            foreach (Map map in Find.Maps)
            {
                bool comparableTiles = pawn.Tile.Valid && map.Tile.Valid && pawn.Tile.Layer == map.Tile.Layer;
                float mapDistance = pawn.MapHeld == map ? 0f
                    : 1000000f + (comparableTiles ? Find.WorldGrid.ApproxDistanceInTiles(pawn.Tile, map.Tile) * 1000f : 1000000f);
                foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Bed))
                {
                    if (thing is not Building_Bed bed || bed.Faction != Faction.OfPlayer
                        || !bed.def.BuildableByPlayer || bed.IsBurning()) continue;

                    float candidateDistance = mapDistance + (pawn.MapHeld == map ? pawn.PositionHeld.DistanceToSquared(bed.Position) : 0f);
                    if (candidateDistance >= distance || !TryGetRecoveryCell(bed, pawn, out IntVec3 candidate, out bool canUseBed)) continue;
                    best = bed;
                    cell = candidate;
                    useBed = canUseBed;
                    distance = candidateDistance;
                }
            }
            return best;
        }

        private static bool TryGetRecoveryCell(Building_Bed bed, Pawn pawn, out IntVec3 cell, out bool useBed)
        {
            useBed = TryGetFreeSlot(bed, pawn, out cell);
            if (useBed) return true;

            Map map = bed.Map;
            CellRect bedRect = bed.OccupiedRect();
            foreach (IntVec3 candidate in GenRadial.RadialCellsAround(bed.Position, 5f, useCenter: false))
            {
                if (!candidate.InBounds(map) || bedRect.Contains(candidate) || !candidate.Standable(map)
                    || candidate.GetFirstPawn(map) is { } occupant && occupant != pawn || candidate.ContainsStaticFire(map)) continue;
                cell = candidate;
                return true;
            }
            return false;
        }

        private static bool TryGetFreeSlot(Building_Bed bed, Pawn pawn, out IntVec3 slot)
        {
            slot = IntVec3.Invalid;
            if (bed.ForPrisoners != pawn.IsPrisoner || bed.ForSlaves != pawn.IsSlave
                || !RestUtility.CanUseBedEver(pawn, bed.def)) return false;
            if (bed.IsOwner(pawn, out int? assigned))
            {
                int index = assigned ?? 0;
                Pawn occupant = bed.GetCurOccupant(index);
                if (occupant != null && occupant != pawn) return false;
                slot = bed.GetSleepingSlotPos(index);
                return true;
            }
            for (int i = 0; i < bed.SleepingSlotsCount; i++)
            {
                if (bed.GetCurOccupant(i) is { } occupant && occupant != pawn) continue;
                slot = bed.GetSleepingSlotPos(i);
                return true;
            }
            return false;
        }

        private static void MoveToRecoveryPosition(Pawn pawn, Map map, IntVec3 cell)
        {
            if (pawn.Spawned && pawn.Map == map)
            {
                pawn.Position = cell;
                pawn.Notify_Teleported();
                return;
            }
            pawn.GetCaravan()?.RemovePawn(pawn);
            if (pawn.Spawned) pawn.DeSpawn();
            pawn.holdingOwner?.Remove(pawn);
            if (pawn.IsWorldPawn()) Find.WorldPawns.RemovePawn(pawn);
            GenSpawn.Spawn(pawn, cell, map);
            pawn.Notify_Teleported();
        }
    }
}
