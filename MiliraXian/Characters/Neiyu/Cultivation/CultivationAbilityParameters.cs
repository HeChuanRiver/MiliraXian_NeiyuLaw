using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraXian.Characters.Neiyu.Cultivation
{
    // PreActivate is the one vanilla cast commitment point. Existing Ability objects, charges and
    // cooldowns survive upgrades/load; only a new cast receives its authored tier's cooldown.
    [HarmonyPatch(typeof(Ability), "PreActivate")]
    internal static class Patch_NeiyuCultivation_CastCooldown
    {
        private static void Postfix(Ability __instance, LocalTargetInfo? target)
        {
            if (NeiyuPowerBalance.AbilitiesDisabled || !NeiyuEquipmentUtility.IsNeiyu(__instance.pawn)) return;
            CultivationService.State(__instance.pawn)?.NotifyCast(__instance, target);
            var values = CultivationService.AbilityValues(__instance.pawn, __instance.def);
            if (values == null || values.cooldownTicks < 0 || !__instance.HasCooldown
                || __instance.def.groupDef != null || __instance.CooldownTicksTotal == values.cooldownTicks) return;
            int charges = __instance.RemainingCharges;
            __instance.StartCooldown(values.cooldownTicks);
            __instance.RemainingCharges = charges;
        }
    }

    // Existing saves can retain the original vanilla verb instance.
    [HarmonyPatch(typeof(Verb), nameof(Verb.WarmupTime), MethodType.Getter)]
    internal static class Patch_NeiyuBarrageWarmup
    {
        private static void Postfix(Verb __instance, ref float __result)
        {
            if (__instance is Verb_CastAbility { ability: { } ability } && ability.def.defName == "MX_Neiyu_Bow_ArrowBarrage"
                && CultivationService.AbilityValues(ability.pawn, ability.def) is { warmupSeconds: >= 0 } values)
                __result = values.warmupSeconds;
        }
    }

    // The vanilla ability verb inherits this getter. A scoped hook also covers old saved verbs,
    // without replacing their trackers or adding one Ability subclass per character/condition.
    [HarmonyPatch(typeof(Verb), nameof(Verb.EffectiveRange), MethodType.Getter)]
    internal static class Patch_NeiyuCultivation_AbilityRange
    {
        private static void Postfix(Verb __instance, ref float __result)
        {
            if (__instance is not Verb_CastAbility { ability: { } ability }
                || !NeiyuEquipmentUtility.IsNeiyu(ability.pawn)) return;
            var values = CultivationService.AbilityValues(ability.pawn, ability.def);
            if (values?.range >= 0f) __result = values.range;
        }
    }

    // AbilityDef caches its summary per pawn using the shared verb range. Instance tooltips
    // need the live range and node values instead; the Def and its cache remain untouched.
    [HarmonyPatch(typeof(Ability), nameof(Ability.Tooltip), MethodType.Getter)]
    internal static class Patch_NeiyuCultivation_AbilityTooltip
    {
        private static void Postfix(Ability __instance, ref string __result)
        {
            if (!NeiyuEquipmentUtility.IsNeiyu(__instance.pawn)
                || __instance.CompOfType<CompAbilityEffect_NeiyuCultivationInfo>() == null) return;
            StringBuilder text = new();
            text.AppendLine(__instance.def.LabelCap);
            text.AppendLine();
            if (NeiyuPowerBalance.AbilitiesDisabled)
            {
                text.Append(NeiyuPowerBalance.AbilitiesDisabledReason);
            }
            else
            {
                text.AppendLine(__instance.def.description);
                text.AppendLine();
                string warmup = __instance.verb.WarmupTime.ToString("0.##");
                text.AppendLine("MX_Cultivation_CastTime".Translate("MX_Cultivation_Seconds".Translate(warmup)));
                var values = CultivationService.AbilityValues(__instance.pawn, __instance.def);
                float range = __instance.verb.EffectiveRange;
                if (range > 0f && values?.range is not >= 0f)
                    text.AppendLine("MX_Cultivation_StatAndValue".Translate(
                        "MX_Cultivation_Range".Translate(), "MX_Cultivation_Tiles".Translate(range.ToString("0.##"))));
                foreach (var effect in __instance.EffectComps)
                {
                    string extra = effect.ExtraTooltipPart();
                    if (!extra.NullOrEmpty()) text.AppendLine(extra);
                }
                if (__instance.UsesCharges) text.AppendLine("MX_Cultivation_ChargesRemaining".Translate(__instance.RemainingCharges).ToString());
            }
            __result = text.ToString().TrimEnd();
        }
    }

    public sealed class CompProperties_AbilityNeiyuCultivationInfo : CompProperties_AbilityEffect
    {
        public CompProperties_AbilityNeiyuCultivationInfo() => compClass = typeof(CompAbilityEffect_NeiyuCultivationInfo);
    }
    public sealed class CompAbilityEffect_NeiyuCultivationInfo : CompAbilityEffect
    {
        public override string ExtraTooltipPart()
        {
            if (NeiyuPowerBalance.AbilitiesDisabled) return NeiyuPowerBalance.AbilitiesDisabledReason;
            var values = CultivationService.AbilityValues(parent.pawn, parent.def);
            string summary = CultivationEffectText.SkillSummary(values);
            if (values?.strikeDamage > 0)
                summary += $"\n雷击间隔 {values.strikeInterval.min / 60f:0.##}～{values.strikeInterval.max / 60f:0.##} 秒，伤害 {values.strikeDamage}，EMP {values.empDamage}。";
            if (values?.headlessDamage > 0)
                summary += $"\n无可移除头部时造成 {values.headlessDamage} 点无视护甲伤害。";
            return summary;
        }
    }
}
