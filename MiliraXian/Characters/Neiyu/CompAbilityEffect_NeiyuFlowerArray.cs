using MiliraXian.Characters.Common.Vfx.Emitter;
using MiliraXian.Characters.Neiyu.Cultivation;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu;

public abstract class CompAbilityEffect_NeiyuFlowerArray : CompAbilityEffect
{
    private Stance_Warmup visualStance;
    private VfxEmitterHandle warmupVisual;

    private protected abstract float BaseRadius { get; }
    private protected abstract Color PreviewColor { get; }
    private protected abstract NeiyuFlowerArrayPhase WarmupPhase { get; }
    private protected float Radius =>
        CultivationService.AbilityValues(parent.pawn, parent.def)?.radius is >= 0f and var value ? value : BaseRadius;
    private protected int? WarmupStartTick => visualStance?.startedTick;
    public override bool CanCast => !NeiyuPowerBalance.AbilitiesDisabled && !ShouldHideGizmo;

    public override void CompTick()
    {
        base.CompTick();
        UpdateWarmupVisual();
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            LongEventHandler.ExecuteWhenFinished(UpdateWarmupVisual);
    }

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        if (target.IsValid)
            GenDraw.DrawRadiusRing(target.Cell, Radius, PreviewColor);
    }

    private void UpdateWarmupVisual()
    {
        Pawn caster = parent.pawn;
        if (!caster.Spawned || parent.verb.WarmupStance is not { } stance ||
            !CanCast || !stance.focusTarg.Cell.InBounds(caster.Map))
        {
            if (visualStance != null) EndWarmupVisual();
            return;
        }

        if (visualStance != stance || (!warmupVisual.IsNone && warmupVisual.Host.Map != caster.Map))
        {
            EndWarmupVisual();
            visualStance = stance;
            warmupVisual = NeiyuFlowerArrayEmitter.Play(caster.Map, NeiyuVisualDefOf.MX_NY_FlowerArrayWarmup,
                VfxAnchor.At(stance.focusTarg.Cell), WarmupPhase, Radius,
                caster.thingIDNumber ^ stance.startedTick, stance.startedTick,
                Find.TickManager.TicksGame + stance.ticksLeft + 1);
            if (caster.CurJob?.ability == parent)
                caster.jobs.curDriver?.AddFinishAction(_ =>
                {
                    if (visualStance == stance) EndWarmupVisual();
                });
        }
        warmupVisual.Host?.Maintain(warmupVisual);
    }

    private protected void EndWarmupVisual()
    {
        warmupVisual.Host?.Destroy(warmupVisual);
        warmupVisual = default;
        visualStance = null;
    }
}
