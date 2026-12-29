using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Common;
using RimWorld;
using Verse;

namespace MiliraXian.Characters.Neiyu.Cultivation;

// Resolve the actual recipient before armor. Commit one-shot effects only after positive damage,
// including a killing blow that despawns the recipient during the damage worker.
[HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
internal static class Patch_NeiyuCultivationDamage
{
    internal readonly record struct Hit(Hediff_NeiyuCultivation State, Pawn Enemy, Hediff_NeiyuCultivation.NormalHit Form, bool First, bool Counter);
    private static void Prefix(Thing __instance, ref DamageInfo dinfo, out Hit __state)
    {
        __state = default;
        if (dinfo.Amount <= 0f || dinfo.Instigator is not Pawn attacker || !attacker.Spawned
            || __instance == attacker || __instance.MapHeld != attacker.Map || NeiyuPowerBalance.PassivesDisabled
            || CultivationService.State(attacker) is not { } state) return;
        var form = Hediff_NeiyuCultivation.HitForm(dinfo);
        if (__instance is not Pawn enemy || !state.ValidEnemy(enemy))
        {
            if (form == Hediff_NeiyuCultivation.NormalHit.Sword && __instance is Pawn or Building)
                __state = new(state, null, form, false, false);
            return;
        }
        float factor = state.BeginDamage(enemy, form, out bool first, out bool counter);
        __state = new(state, enemy, form, first, counter);
        dinfo.SetAmount(dinfo.Amount * factor);
    }
    private static void Finalizer(Thing __instance, DamageInfo dinfo, Hit __state, DamageWorker.DamageResult __result, System.Exception __exception)
    {
        if (__exception == null && __result?.totalDamageDealt >= 20f && __instance is Pawn { Spawned: true, Downed: false } victim
            && QingHe.MX_QHCharacterUtility.IsQinghe(victim) && victim.Faction == Faction.OfPlayer && dinfo.Instigator?.HostileTo(victim) == true)
            Patch_NeiyuWitness.Witnesses(victim, victim.Map, false, dinfo.Instigator);
        if (__state.State == null) return;
        if (__exception == null && __result != null)
            __state.State.LandedHit(__state.Form, __state.Enemy != null);
        if (__state.Enemy == null) return;
        if (__exception == null && __result?.totalDamageDealt > 0f)
            __state.State.ConfirmDamage(__state.Enemy, __state.Form);
        else
            __state.State.CancelDamage(__state.Enemy, __state.First, __state.Counter);
    }
}

[HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.Notify_EquipmentRemoved))]
internal static class Patch_NeiyuWeaponRemoved
{
    private static void Postfix(Pawn_EquipmentTracker __instance, ThingWithComps eq)
    {
        if (eq.def.equipmentType == EquipmentType.Primary)
            CultivationService.State(__instance.pawn)?.RemoveWeapon(eq);
    }
}

[HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.Notify_EquipmentAdded))]
internal static class Patch_NeiyuWeaponEquipped
{
    private static void Postfix(Pawn_EquipmentTracker __instance, ThingWithComps eq)
    {
        if (eq == __instance.Primary) CultivationService.State(__instance.pawn)?.EquipWeapon(eq);
    }
}

public sealed class ThoughtWorker_NeiyuSteadyHeart : ThoughtWorker
{
    protected override ThoughtState CurrentStateInternal(Pawn pawn) =>
        CultivationService.State(pawn)?.Has(CultivationEffect.SteadyHeart) == true;
}

public sealed class ThoughtWorker_NeiyuOverload : ThoughtWorker
{
    protected override ThoughtState CurrentStateInternal(Pawn pawn) =>
        CultivationService.State(pawn)?.Active(CultivationEffect.ShieldOverload) == true;
}

public sealed class CompProperties_SwordResonance : HediffCompProperties_PawnSpecialResource
{
    public CompProperties_SwordResonance() => compClass = typeof(HediffComp_SwordResonance);
}

public sealed class HediffComp_SwordResonance : HediffComp_PawnSpecialResource
{
    private bool Learned => parent is Hediff_NeiyuCultivation state && state.Has(CultivationEffect.SwordResonance);

    public override string CompDescriptionExtra => Learned
        ? $"\n{ResourceLabel}（{CurrentValue:0}/{MaxValue:0}）　{ResourceDescription}" : null;

    public override IEnumerable<Gizmo> CompGetGizmos()
    {
        if (Learned && Pawn.equipment?.Primary?.def.defName == "MX_Neiyu_Form_Weapon")
            return base.CompGetGizmos();
        return System.Array.Empty<Gizmo>();
    }

    public override void CompExposeData()
    {
        base.CompExposeData();
        if (Scribe.mode == LoadSaveMode.PostLoadInit && parent.def == CultivationDefOf.MX_Neiyu_SwordResonance)
            LongEventHandler.ExecuteWhenFinished(MigrateLegacyMeter);
    }

    private void MigrateLegacyMeter()
    {
        var meter = CultivationService.State(Pawn)?.GetComp<HediffComp_SwordResonance>();
        if (meter == null) return;
        meter.SetValue(System.Math.Max(meter.CurrentValue, CurrentValue));
        Pawn.health.RemoveHediff(parent);
    }
}
