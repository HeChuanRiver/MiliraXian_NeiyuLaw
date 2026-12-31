using RimWorld;
using Verse;

namespace MiliraXian.Characters.Common;

internal static class CharacterNeeds
{
    internal static bool IsHungry(Pawn pawn) => pawn?.needs?.food is { CurCategory: not HungerCategory.Fed };
    internal static bool IsTired(Pawn pawn) => pawn?.needs?.rest is { CurCategory: not RestCategory.Rested };
    internal static bool IsRecreationLow(Pawn pawn) =>
        pawn?.needs?.joy?.CurCategory is JoyCategory.Low or JoyCategory.VeryLow or JoyCategory.Empty;
}
