using RimWorld;
using Verse;

namespace MiliraXian.Characters.Common;

internal static class CharacterApparelUtility
{
    internal static Apparel FindWornApparel(Pawn pawn, string defName)
    {
        var wornApparel = pawn?.apparel?.WornApparel;
        if (wornApparel == null) return null;
        foreach (Apparel apparel in wornApparel)
            if (apparel.def.defName == defName)
                return apparel;
        return null;
    }

    internal static void EnsureDefaultApparel(Pawn pawn, string defName)
    {
        if (pawn?.apparel == null) return;
        Apparel apparel = FindWornApparel(pawn, defName);
        if (apparel == null)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamed(defName);
            if (def == null || !ApparelUtility.HasPartsToWear(pawn, def)) return;
            if (ThingMaker.MakeThing(def) is not Apparel newApparel)
            {
                Log.Error("[MiliraXian] Default apparel is not Apparel: " + defName);
                return;
            }
            PawnGenerator.PostProcessGeneratedGear(newApparel, pawn);
            pawn.apparel.Wear(newApparel, dropReplacedApparel: true);
            if (newApparel.Wearer != pawn)
            {
                newApparel.Destroy();
                return;
            }
            apparel = newApparel;
        }

        if (pawn.apparel.IsLocked(apparel)) pawn.apparel.Unlock(apparel);
        pawn.outfits?.forcedHandler?.SetForced(apparel, forced: true);
    }
}
