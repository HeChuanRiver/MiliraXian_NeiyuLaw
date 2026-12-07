using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace MiliraXian.Characters.Neiyu
{
    public class JobGiver_NeiyuExtraNutrition : JobGiver_GetFood
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!pawn.Spawned || !pawn.IsColonistPlayerControlled || pawn.Drafted || pawn.Downed || pawn.InMentalState
                || pawn.needs?.food == null || pawn.needs.food.CurLevelPercentage < 0.95f
                || Hediff_NeiyuSoulRemnant.Get(pawn) is not { AutomaticNutritionWanted: > 0.0001f } soul) return null;
            Job job = base.TryGiveJob(pawn);
            if (job != null)
            {
                Thing food = job.targetA.Thing;
                int count = job.def == JobDefOf.Ingest ? ServingCount(pawn, soul, food) : 0;
                if (count > 0)
                {
                    job.def = NeiyuTraitDefOf.MX_Neiyu_ExtraNutrition;
                    job.count = count;
                    return job;
                }
                JobMaker.ReturnToPool(job);
            }

            FoodPreferability minPreference = pawn.genes?.DontMindRawFood == true
                ? FoodPreferability.RawBad : FoodPreferability.MealAwful;
            bool FitsRemainingAllowance(Thing food) => food.def.IsNutritionGivingIngestible && food.IngestibleNow
                && food is not Corpse && food.def.ingestible.preferability >= minPreference && !food.def.IsDrug
                && pawn.WillEat(food, pawn, careIfNotAcceptableForTitle: true) && ServingCount(pawn, soul, food) > 0;

            Thing alternative = pawn.inventory?.innerContainer.InnerListForReading.Find(FitsRemainingAllowance)
                ?? GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForGroup(ThingRequestGroup.FoodSourceNotPlantOrTree),
                    PathEndMode.ClosestTouch, TraverseParms.For(pawn), validator: food => FitsRemainingAllowance(food)
                        && !food.IsNotFresh() && !food.IsForbidden(pawn) && food.IsSociallyProper(pawn) && pawn.CanReserve(food, 10, 1));
            if (alternative == null) return null;

            job = JobMaker.MakeJob(NeiyuTraitDefOf.MX_Neiyu_ExtraNutrition, alternative);
            job.count = ServingCount(pawn, soul, alternative);
            return job;
        }

        private static int ServingCount(Pawn pawn, Hediff_NeiyuSoulRemnant soul, Thing food)
        {
            if (food == null || food is Corpse) return 0;
            ThingDef foodDef = FoodUtility.GetFinalIngestibleDef(food);
            if (!foodDef.IsNutritionGivingIngestible) return 0;

            int servings = food is Building_NutrientPasteDispenser ? 1 : food.stackCount;
            float nutrition = FoodUtility.GetNutrition(pawn, food, foodDef);
            return soul.AutomaticServingCount(nutrition, servings, foodDef.ingestible.maxNumToIngestAtOnce);
        }
    }

    public class JobGiver_NeiyuIdleSleep : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!pawn.IsColonistPlayerControlled || pawn.Drafted || pawn.Downed || pawn.InMentalState
                || pawn.story?.traits?.HasTrait(NeiyuTraitDefOf.MX_Neiyu_IdleSleeper) != true
                || RestUtility.DisturbancePreventsLyingDown(pawn)) return null;
            Building_Bed bed = RestUtility.FindBedFor(pawn);
            if (bed == null) return null;
            Job job = JobMaker.MakeJob(NeiyuTraitDefOf.MX_Neiyu_IdleSleep, bed);
            job.forceSleep = true;
            return job;
        }
    }

    [HarmonyPatch(typeof(ThinkNode_ConditionalMustKeepLyingDown), "Satisfied")]
    internal static class Patch_NeiyuIdleSleepCanWork
    {
        private static void Postfix(Pawn pawn, ref bool __result)
        {
            // The normal LayDown driver already rechecks jobs. This condition otherwise
            // traps an asleep pawn before the main work/needs tree, even at full rest.
            if (!pawn.Downed && pawn.CurJobDef == NeiyuTraitDefOf.MX_Neiyu_IdleSleep) __result = false;
        }
    }

    public class JobDriver_NeiyuSoulRecovery : JobDriver_LayDown
    {
        public override bool LookForOtherJobs => false;
        public override bool PlayerInterruptable => false;
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.AddEndCondition(() => NeiyuSoulRecoveryUtility.IsRecovering(pawn) ? JobCondition.Ongoing : JobCondition.Succeeded);
            if (Bed is not { } bed || bed.IsOwner(pawn))
            {
                yield return LayDownToil(Bed != null);
                yield break;
            }

            // Recovery already placed the pawn in a free slot. The ordinary bed toil would evict a non-owner.
            Toil borrowedBed = Toils_LayDown.LayDown(TargetIndex.A, hasBed: false, lookForOtherJobs: false,
                noBedLayingPosture: PawnPosture.LayingInBed);
            borrowedBed.FailOn(() => !bed.Spawned || bed.Map != pawn.Map || bed.IsBurning()
                || !bed.OccupiedRect().Contains(pawn.Position)
                || bed.GetCurOccupantAt(pawn.Position) is { } occupant && occupant != pawn);
            yield return borrowedBed;
        }
    }
}
