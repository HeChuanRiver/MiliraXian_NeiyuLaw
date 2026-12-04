using HarmonyLib;
using MiliraXian.Characters.Mingyuan;
using MiliraXian.Characters.Neiyu.Cultivation;
using RimWorld;
using Verse;

namespace MiliraXian.Characters.Common.Abilities;

// Both local and world casts commit here once, before an area ability applies to individual targets.
[HarmonyPatch(typeof(Ability), "PreActivate")]
internal static class CharacterAbilityCast
{
    private static void Postfix(Ability __instance, LocalTargetInfo? target)
    {
        NeiyuCultivationCast.OnCast(__instance, target);
        MingyuanEmberBook.For(__instance.pawn)?.NotifyCast(__instance, target);
    }
}
