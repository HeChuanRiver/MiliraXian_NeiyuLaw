using System.Collections.Generic;
using MiliraXian.Characters.Common;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

public class Thing_MingyuanAshesField : ThingWithComps
{
    private MingyuanVisualBinding visualBinding;

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        var layers = visualBinding.BeginFrame(this, MingyuanVisualDefOf.MX_MY_Fire);
        if (layers == null) return;
        var field = GetComp<CompMingyuanBurningField>();
        if (field.ActiveSource is { } source)
            MingyuanFireVfx.DrawAshesField(layers, CompMingyuanBurningField.DrawCenter(source), field.Radius, field.RemainingTicks);
    }
}

public class CompProperties_MingyuanBurningField : CompProperties
{
    public float radius = 4f;
    public int durationTicks = 1800;
    public int pulseIntervalTicks = 30;
    public float damageAmount = 1f;
    public float lifeBurnLayers = 150f;
    public float bloodLossRecovery = 0.03f;
    public Color previewRingColor = new(1f, 0.75f, 0.34f, 0.64f);

    public CompProperties_MingyuanBurningField() => compClass = typeof(CompMingyuanBurningField);
}

public class CompMingyuanBurningField : ThingComp
{
    private Pawn caster;
    private int expireTick;
    private int ticksToPulse;

    public CompProperties_MingyuanBurningField PropsField => (CompProperties_MingyuanBurningField)props;
    internal float Radius => RadiusFor(caster, PropsField);
    internal static float RadiusFor(Pawn pawn, CompProperties_MingyuanBurningField props) =>
        props.radius + MingyuanEmberBook.Value(pawn, EmberEffect.AshesRadius);
    internal int RemainingTicks => expireTick - Find.TickManager.TicksGame;
    internal Thing ActiveSource
    {
        get
        {
            if (MingyuanPowerBalance.Sealed || RemainingTicks <= 0
                || caster is not { Dead: false, Destroyed: false }) return null;

            if (caster.Spawned) return caster.Map == parent.Map ? caster : null;

            // A jump or knockback temporarily despawns the pawn into its flyer.
            if (caster.ParentHolder is PawnFlyer { Spawned: true } flyer
                && flyer.FlyingPawn == caster && flyer.Map == parent.Map) return flyer;

            return null;
        }
    }

    internal static Vector3 DrawCenter(Thing source) =>
        source is PawnFlyer_MingyuanAscendantFlameDash dash ? dash.GroundDrawPos : source.DrawPos;

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_References.Look(ref caster, "caster");
        Scribe_Values.Look(ref expireTick, "expireTick", 0);
        Scribe_Values.Look(ref ticksToPulse, "ticksToPulse", 0);
    }

    public void Init(Pawn newCaster)
    {
        caster = newCaster;
        expireTick = Find.TickManager.TicksGame + PropsField.durationTicks;
        ticksToPulse = 1;
    }

    public override void CompTick()
    {
        var source = ActiveSource;
        if (source == null)
        {
            parent.Destroy(DestroyMode.Vanish);
            return;
        }

        IntVec3 center = source == caster
            ? caster.Position
            : DrawCenter(source).Yto0().ToIntVec3().ClampInsideMap(parent.Map);
        if (parent.Position != center) parent.Position = center;
        if (--ticksToPulse > 0) return;

        ticksToPulse = Mathf.Max(1, PropsField.pulseIntervalTicks);
        Pulse(center);
    }

    public override string CompInspectStringExtra() =>
        "MX_Mingyuan_AshesField_Inspect".Translate(
            Radius.ToString("0.#"), PropsField.damageAmount.ToString("0.#"),
            PropsField.lifeBurnLayers.ToString("0.#"), Mathf.CeilToInt(Mathf.Max(0, RemainingTicks) / 60f));

    private void Pulse(IntVec3 center)
    {
        Map map = parent.Map;
        float radius = Radius;
        List<Thing> targets = CombatTargetSnapshot.Rent(GenRadial.RadialDistinctThingsAround(center, map, radius, true));
        try
        {
            foreach (Thing thing in targets)
            {
                if (ActiveSource == null) break;
                if (!MingyuanUtility.IsHostilePawn(thing, caster, out Pawn target)
                    || !target.Spawned || target.Map != map || !center.InHorDistOf(target.Position, radius)) continue;

                DamageWorker.DamageResult result = MingyuanUtility.ApplyTrueDamage(
                    target, DamageDefOf.Burn, PropsField.damageAmount, caster, scaleWithSelfBurn: true);
                if (result?.totalDamageDealt > 0f)
                {
                    MingyuanUtility.AddLifeBurn(target, caster, PropsField.lifeBurnLayers, scaleWithOverburn: true);
                    if (ActiveSource == null) break;
                    MingyuanUtility.HealOneInjury(caster);
                    float loss = MingyuanSurvival.BloodLoss(caster);
                    if (loss > 0f)
                        HealthUtility.AdjustSeverity(caster, HediffDefOf.BloodLoss, -Mathf.Min(loss, PropsField.bloodLossRecovery));
                }
            }
        }
        finally
        {
            CombatTargetSnapshot.Return(targets);
        }
    }
}
