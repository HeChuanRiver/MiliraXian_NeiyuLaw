using System;
using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Common.Biography;
using MiliraXian.Characters.Common.Vfx;
using RimWorld;
using Verse;

namespace MiliraXian.Characters.Common
{
    // Exact references from older saves, routed to the existing owners of their data.
    // This does not rewrite namespaces generally or add a second component/state implementation.
    internal static class LegacySaveReferences
    {
        internal static readonly Dictionary<string, Type> Types = new(StringComparer.Ordinal)
        {
            { "MiliraXian.Characters.GameComponent_CharacterPowerTransition", typeof(GameComponent_CharacterPowerTransition) },
            { "MiliraXian.Characters.GameComponent_CharacterUnityVfx", typeof(GameComponent_CharacterUnityVfx) },
            { "MiliraXian.Characters.GameComponent_SpecialPawnPrimaryCultureConversion", typeof(GameComponent_SpecialPawnPrimaryCultureConversion) },
            { "MiliraXian.Characters.Biography.GameComponent_BiographyFramework", typeof(GameComponent_BiographyFramework) },
            { "MiliraXian.Characters.Biography.Hediff_BiographyTracker", typeof(Hediff_BiographyTracker) },
            { "MiliraXian.Characters.Neiyu.GameComponent_NeiyuLawUpdateLog", typeof(GameComponent_NeiyuLawUpdateLog) },
            { "MiliraXian.Characters.Vfx.MapComponent_PawnAfterimages", typeof(MapComponent_PawnAfterimages) },
            { "MiliraXian.Characters.QingHe.Vfx.MapComponent_QingheVfx", typeof(RetiredQingheVisuals) },
            // Qinghe's posture moved to the shared combat posture (Common/Combat).
            { "MiliraXian.Characters.Neiyu.Hediff_NeiyuPosture", typeof(Combat.Hediff_CombatPosture) },
            { "MiliraXian.Characters.Neiyu.JobDriver_NeiyuPostureBroken", typeof(Combat.JobDriver_CombatPostureBroken) },
            // Qinghe's per-map VFX component, renamed with the Kyouka Suigetsu move.
            { "MiliraXian.Characters.QingHe.Vfx.MapComponent_MirrorVisuals", typeof(MiliraXian.Characters.QingHe.Vfx.MapComponent_KyoukaVisuals) }
        };

        // Defs renamed in place; the saved data keeps its meaning under the new name.
        internal static readonly Dictionary<(Type, string), string> RenamedDefs = new()
        {
            { (typeof(HediffDef), "MX_NeiyuSwordPosture"), "MX_CombatPosture" },
            { (typeof(JobDef), "MX_NeiyuPostureBroken"), "MX_CombatPostureBroken" },
            // Qinghe's apparel: worn or stored items would otherwise vanish from old saves.
            { (typeof(ThingDef), "MX_QingheNormal"), "MX_QH_Apparel_Normal" },
            { (typeof(ThingDef), "MX_QingheHeaddress"), "MX_QH_Apparel_Headdress" },
            // Qinghe's learned skills: the perk tree never re-grants them, so a missing def means losing the ability.
            { (typeof(AbilityDef), "MX_QH_IllusoryReflection"), "MX_QH_Kyouka_Suigetsu" },
            { (typeof(AbilityDef), "MX_QH_SummerRain"), "MX_QH_LotusRain" }
        };

        internal static readonly Dictionary<string, string> FlightAnimations = CreateFlightAliases();

        private static Dictionary<string, string> CreateFlightAliases()
        {
            var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            // These sixteen defs were replaced by the shared race animation and CL's frame binding.
            foreach (string character in new[] { "Neiyu", "Zhaoli", "Qinghe", "Mingyuan" })
                foreach (string direction in new[] { "North", "East", "South", "West" })
                    aliases.Add("Milira_Fly" + direction + "_" + character, "Milira_Fly" + direction);
            return aliases;
        }
    }

    // 旧渲染器只留下空节点。同一张地图已保存共用渲染器，直接改名会让它绘制两次。
    // CustomMapComponent 不会为新地图自动创建，读完旧档就从该地图移除。
    internal sealed class RetiredQingheVisuals : CustomMapComponent
    {
        public RetiredQingheVisuals(Map map) : base(map) { }

        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit) map.components.Remove(this);
        }
    }

    [HarmonyPatch(typeof(BackCompatibility), nameof(BackCompatibility.GetBackCompatibleType))]
    internal static class Patch_BackCompatibility_LegacyCharacterTypes
    {
        [HarmonyPostfix]
        private static void Postfix(Type baseType, string providedClassName, ref Type __result)
        {
            if (__result != null || Scribe.mode != LoadSaveMode.LoadingVars || providedClassName == null) return;
            if (LegacySaveReferences.Types.TryGetValue(providedClassName, out Type current)
                && baseType != null && baseType.IsAssignableFrom(current))
                __result = current;
        }
    }

    [HarmonyPatch(typeof(BackCompatibility), nameof(BackCompatibility.BackCompatibleDefName))]
    internal static class Patch_BackCompatibility_LegacyCharacterFlight
    {
        [HarmonyPostfix]
        private static void Postfix(Type defType, string defName, bool forDefInjections, ref string __result)
        {
            if (forDefInjections || Scribe.mode == LoadSaveMode.Inactive || defName == null || __result != defName) return;
            if (defType != null && LegacySaveReferences.RenamedDefs.TryGetValue((defType, defName), out string renamed))
            {
                __result = renamed;
                return;
            }
            if (defType != typeof(AnimationDef)) return;
            if (LegacySaveReferences.FlightAnimations.TryGetValue(defName, out string current)
                && DefDatabase<AnimationDef>.GetNamedSilentFail(defName) == null
                && DefDatabase<AnimationDef>.GetNamedSilentFail(current) != null)
                __result = current;
        }
    }
}
