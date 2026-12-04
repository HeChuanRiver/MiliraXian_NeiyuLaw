using MiliraXian.Characters.Common.Vfx.Emitter;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu;

public sealed class Projectile_NeiyuBarrageArrow : Bullet
{
    private VfxEmitterHandle flightVisual;
    private bool accented;

    internal void Accentuate() => accented = true;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref accented, "mxBarrageAccent", false);
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        base.DrawAt(drawLoc, flip);
        Map map = Map;
        var host = map.GetComponent<MapComponent_VfxEmitterHost>();
        NeiyuBarrageArrowEmitter visual = FlightEmitter;
        if (visual == null)
        {
            flightVisual = NeiyuBarrageEmitter.Spawn(map, NeiyuVisualDefOf.MX_NY_BarrageFlight, VfxAnchor.Attached(this));
            host.TryGetEmitter(flightVisual, out visual);
        }

        if (visual == null) return;

        // Match the projection in Projectile.DrawAt so the trail meets the arrowhead.
        float arc = Mathf.Min(def.projectile.arcHeightFactor, (destination - origin).MagnitudeHorizontal() * 0.2f)
            * GenMath.InverseParabola(DistanceCoveredFractionArc);
        host.Maintain(flightVisual);
        visual.PushFlight(drawLoc + Vector3.forward * arc, ExactRotation,
            (drawLoc - origin).MagnitudeHorizontal(), accented, thingIDNumber);
    }

    protected override void Impact(Thing hitThing, bool blockedByShield = false)
    {
        Map map = Map;
        Vector3 position = ExactPosition;
        float angle = ExactRotation.eulerAngles.y;
        base.Impact(hitThing, blockedByShield);
        NeiyuBarrageArrowEmitter.PlayImpact(map, position, angle, accented, hitThing != null, blockedByShield, thingIDNumber);
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        if (FlightEmitter != null) flightVisual.Host.Destroy(flightVisual);
        flightVisual = default;
        base.DeSpawn(mode);
    }

    private NeiyuBarrageArrowEmitter FlightEmitter =>
        flightVisual.Host is { } host && host.TryGetEmitter(flightVisual, out NeiyuBarrageArrowEmitter visual)
            && visual.Anchor.Thing == this ? visual : null;
}
