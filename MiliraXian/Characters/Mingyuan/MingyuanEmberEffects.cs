using System.Collections.Generic;
using MiliraXian.Characters.Common.Abilities;
using MiliraXian.Characters.Common.PerkSystem;
using RimWorld;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

public sealed class DamageWorker_MingyuanSafeOverburn : DamageWorker_AddInjury
{
    protected override void ExplosionDamageThing(Explosion explosion, Thing target, List<Thing> damagedThings,
        List<Thing> ignoredThings, IntVec3 cell)
    {
        if (explosion.instigator is Pawn caster &&
            ((target is Pawn && !target.HostileTo(caster)) || (target is Building && target.Faction == caster.Faction)))
            return;
        base.ExplosionDamageThing(explosion, target, damagedThings, ignoredThings, cell);
    }
}

/// <summary>Load-only aliases are hidden and unusable until the book removes their old instances.</summary>
public sealed class AbilityRequirement_RetiredEmberArt : AbilityRequirement
{
    public override bool Met(Pawn pawn) => false;
    public override string DisabledReason(Pawn pawn) => EmberText.Get("RetiredArt", "此术式已停用。");
}

// The old type name can be present inside a saved VerbTracker. It has no casting implementation.
public sealed class Verb_MingyuanEmberArt : Verb_CastAbility
{
    protected override bool TryCastShot() => false;
}

public sealed class Thing_MingyuanEmberGround : Thing
{
    // An instance saved by the former field transfers its remaining pulses to the common trail.
    private Pawn caster;
    private MingyuanEmberNodeDef node;
    private int expires, nextPulse;

    public override void ExposeData()
    {
        base.ExposeData(); Scribe_References.Look(ref caster, "emberCaster");
        // All node defs live in the base DefDatabase.
        CharacterPerkNodeDef stored = node;
        Scribe_Defs.Look(ref stored, "emberNode"); node = stored as MingyuanEmberNodeDef;
        Scribe_Values.Look(ref expires, "emberExpires"); Scribe_Values.Look(ref nextPulse, "emberNextPulse");
    }
    protected override void Tick()
    {
        int now = Find.TickManager.TicksGame;
        if (expires > now && caster is { Dead: false } && caster.MapHeld == Map
            && node != null && MingyuanEmberBook.Has(caster, node.effect))
            Thing_MingyuanAscendantFlameScorch.IgniteArea(Map, Position, caster, node.radius, expires - now, nextPulse);
        Destroy();
    }
}
