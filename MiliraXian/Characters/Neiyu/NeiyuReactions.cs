using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Common.Combat;
using MiliraXian.Characters.Common.Reactions;
using MiliraXian.Characters.Neiyu.Cultivation;
using MiliraXian.Characters.QingHe;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using static MiliraXian.Characters.Common.Reactions.ReactionFace;

namespace MiliraXian.Characters.Neiyu;

[StaticConstructorOnStartup]
internal sealed class NeiyuReactions(Hediff_NeiyuCultivation owner) : PawnReactions
{
    private static readonly Texture2D[] Icons = ReactionTextures.Load("MiliraXianNeiyu/UI/Reactions/NY");
    internal static NeiyuReactions Get(Pawn pawn) => CultivationService.State(pawn)?.Reactions;
    protected override Texture2D[] Faces => Icons;
    protected override Pawn Pawn => owner.pawn;
    protected override bool InCombat => owner.InCombat;
    protected override bool Dormant => NeiyuSoulRecoveryUtility.IsRecovering(Pawn);
    protected override bool IdleSleep(JobDef def) => def != null && def == NeiyuTraitDefOf.MX_Neiyu_IdleSleep;
    protected override bool ExtraMeal(JobDef def) => def != null && def == NeiyuTraitDefOf.MX_Neiyu_ExtraNutrition;
    protected override bool Satisfied => !NeiyuPowerBalance.PassivesDisabled && NeiyuThoughtUtility.AreNeedsNormal(Pawn);
    internal override void SawInjury(Pawn victim, Thing attacker, float damage)
    {
        if (damage >= 20f && victim.Faction == Faction.OfPlayer && IsStudent(victim)) Witness(victim, false, true);
    }

    protected override bool IsStudent(Pawn other) => MX_QHCharacterUtility.IsQinghe(other);
    protected override bool Enemy(Pawn other) => owner.ValidEnemy(other);
    protected override bool SpecialFood(ThingDef food) => food.defName is "Chocolate" or "InsectJelly" or "MealSurvivalPack";

    protected override int SleepDelay => IdleSleep(Pawn.CurJobDef) || Pawn.needs.comfort?.CurLevel >= .85f ? 60 : 300;
    private bool grew, stored;
    protected override void BeginFood(ThingDef food)
    {
        grew = stored = false;
        badFood = food.defName == "MealNutrientPaste";
    }

    internal void Surplus(bool advanced, bool saved)
    {
        grew = advanced;
        stored = saved;
    }

    protected override ReactionFace MealResult(bool plain, bool fine, bool repeated, float nutrition)
    {
        if (grew) return Delicious;
        if (stored) return Innocent;
        if (repeated) return Disgust;
        return fine || plain && Rand.ChanceSeeded(.18f, Gen.HashCombineInt(Pawn.thingIDNumber, Now)) ? Delicious : None;
    }

    private int bowUntil = -1, checkUntil;
    private List<Pawn> patients;
    private Pawn executionTarget;
    private readonly Dictionary<int, int> reflected = new();
    private int lastBurst, castCount, lastBlow, blows, strongUntil;
    protected override void ResetVisit()
    {
        bowUntil = lastStorm = -1;
        patients = null;
        blows = castCount = 0;
        executionTarget = null;
        reflected.Clear();
    }

    protected override void TickSpecial()
    {
        if (patients != null) CheckPatients();
    }

    protected override void ReviewSpecial()
    {
        foreach (int id in reflected.Keys)
            if (reflected[id] < Now) reflected.Remove(id);
    }

    internal void Parried(bool perfect)
    {
        engagedUntil = Now + 600;
        if (perfect) Offer(Focus);
    }

    internal void BowHit() => bowUntil = Now + 1800;

    internal void SwitchForm(ThingDef before, ThingDef after, bool finale, bool unharmed)
    {
        if (finale) Offer(Victory);
        if (after.defName == "MX_Neiyu_Form_Weapon" && Fighting) Offer(Focus);
        if (before.defName != "MX_Neiyu_Form_Bow") return;
        if (!finale && unharmed && after.defName == "MX_Neiyu_Form_Flower" && Now <= bowUntil) Offer(Wink, wait: 240);
        bowUntil = -1;
    }

    internal void Prayer(int affected, List<Pawn> healed, bool serious)
    {
        if (affected == 0) Offer(StunnedSilent);
        else if (serious) Offer(Relief);
        else if (healed == null) RecordDecision(Relief, "祈生范围内有目标，但未治到重伤的同伴");
        patients = healed;
        checkUntil = Now + 600;
        if (patients != null) CheckPatients();
    }

    private void CheckPatients()
    {
        if (Now <= checkUntil && Pawn.Map == Find.CurrentMap && !Pawn.Downed)
        {
            foreach (Pawn patient in patients)
            {
                if (!patient.Spawned || patient.Map != Pawn.Map || patient.Dead || patient.Downed) continue;
                patients = null;
                Saved(patient);
                return;
            }
            return;
        }
        if (Now > checkUntil) RecordDecision(Relief, "祈生后未确认同伴站起");
        patients = null;
    }

    private int lastStorm = -1, firstThunder;
    internal void ThunderHit(int cast, Pawn target)
    {
        if (lastStorm != cast)
        {
            lastStorm = cast;
            firstThunder = target.thingIDNumber;
        }
        else if (firstThunder > 0 && firstThunder != target.thingIDNumber)
        {
            firstThunder = 0;
            Offer(Wink, wait: 180);
        }
    }
    internal void Blocked(bool heavy)
    {
        JoinBattle();
        if (heavy || Now - lastBlow >= 600) Offer(Shield, wait: 100);
        else Offer(Shield);
        Blows();
    }

    private void Blows()
    {
        blows = Now - lastBlow > 180 ? 1 : blows + 1;
        lastBlow = Now;
        if (blows < 4) return;
        blows = 0;
        Offer(Angry, wait: 240);
    }

    internal void Reflected(Projectile shot, bool perfect)
    {
        reflected[shot.thingIDNumber] = Now + 900;
        if (!perfect) Offer(Wink, wait: 130);
    }

    protected override void OnDamageDealt(Pawn target)
    {
        bool returned = Patch_CombatBlockProjectile.Current is { } shot && reflected.Remove(shot.thingIDNumber);
        if (target.Faction == Faction.OfPlayer)
        {
            if (!target.Dead) Offer(Awkward, use: Scene.Battle, wait: 120);
            return;
        }
        if (!target.HostileTo(Pawn)) return;
        if (returned) Offer(Giggle, use: Scene.Battle, wait: 300);
        if (target.kindDef.combatPower >= 250f && (target.Dead || target.Downed)) Offer(Victory, wait: 240);
    }

    protected override void OnHit(Thing attacker)
    {
        if (attacker?.HostileTo(Pawn) == true) Blows();
        else if (attacker?.Faction == Faction.OfPlayer && Pawn.MentalStateDef != MentalStateDefOf.SocialFighting)
            Offer(HurtFeelings, attacker.thingIDNumber, wait: 360);
    }

    internal void Cast()
    {
        if (lastBurst == 0 || Now - lastBurst > 1200) { castCount = 0; lastBurst = Now; }
        if (++castCount >= 3)
        {
            castCount = 0;
            Offer(Exhausted, wait: 240);
        }
    }

    protected override void CheckWarmup(Stance_Warmup warmup, bool initial)
    {
        if (executionTarget != null)
        {
            if (executionTarget.Dead) Offer(StunnedSilent, use: Scene.Battle, wait: 180);
            if (executionTarget.Dead || warmup?.startedTick != lastAimTick) executionTarget = null;
        }
        if (warmup == null || warmup.startedTick == lastAimTick) return;
        string spell = (warmup.verb as Verb_CastAbility)?.ability?.def.defName;
        if (spell == "MX_Neiyu_Sword_ExecuteHead") executionTarget = warmup.focusTarg.Pawn;
        if (!initial && spell is ("MX_Neiyu_Sword_Skyfall" or "MX_Neiyu_Sword_ExecuteHead")) Offer(Focus);
        if (!initial && warmup.focusTarg.Pawn is { Spawned: true, Dead: false, Downed: false } enemy
            && Enemy(enemy) && enemy.kindDef.combatPower >= 250f && Now >= strongUntil)
        {
            strongUntil = Now + 1200;
            Offer(Focus);
        }
    }

    internal void ExecutionFinished(bool cut)
    {
        executionTarget = null;
        if (cut) Offer(Victory, wait: 210);
    }
}

[HarmonyPatch(typeof(CompFoodPoisonable), nameof(CompFoodPoisonable.Notify_RecipeProduced))]
internal static class Patch_NeiyuBadCooking
{
    private static void Postfix(CompFoodPoisonable __instance, Pawn pawn)
    {
        if (__instance.PoisonPercent > 0f && __instance.Cause is FoodPoisonCause.FilthyKitchen or FoodPoisonCause.IncompetentCook)
            CultivationService.State(pawn)?.Reactions.Offer(Awkward);
    }
}

[HarmonyPatch(typeof(Recipe_Surgery), "CheckSurgeryFail")]
internal static class Patch_NeiyuFailedSurgery
{
    private static void Postfix(Pawn surgeon, Pawn patient, bool __result)
    {
        if (__result && !patient.Dead) CultivationService.State(surgeon)?.Reactions.Offer(Awkward);
    }
}

// 复用原版找食物和娱乐的结果，不为了画气泡再搜索一次地图。
[HarmonyPatch(typeof(JobGiver_GetFood), "TryGiveJob")]
internal static class Patch_NeiyuNoFood
{
    private static void Postfix(JobGiver_GetFood __instance, Pawn pawn, Job __result)
    {
        if (__result == null && NeiyuEquipmentUtility.IsNeiyu(pawn) && Common.CharacterNeeds.IsHungry(pawn)
            && __instance.GetPriority(pawn) > 0f)
            CultivationService.State(pawn)?.Reactions.UnmetNeed();
    }
}

[HarmonyPatch(typeof(JobGiver_GetJoy), "TryGiveJob")]
internal static class Patch_NeiyuNoJoy
{
    private static void Postfix(Pawn pawn, Job __result)
    {
        if (__result == null && NeiyuEquipmentUtility.IsNeiyu(pawn) && pawn.needs?.joy?.CurLevelPercentage < .15f)
            CultivationService.State(pawn)?.Reactions.UnmetNeed();
    }
}
