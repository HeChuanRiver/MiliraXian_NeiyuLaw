using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common.Vfx.Emitter
{
    internal interface IHediffVfxEmitter
    {
        void UpdateHediffState(Hediff hediff, float remainingFraction);
    }

    public class HediffCompProperties_VfxEmitter : HediffCompProperties
    {
        public VfxDef vfxDef;

        public HediffCompProperties_VfxEmitter()
        {
            compClass = typeof(HediffComp_VfxEmitter);
        }
    }

    /// <summary>
    /// Maintains one <see cref="VfxEmitter"/> anchored to the pawn while this hediff is active.
    /// The handle is runtime-only and re-spawns lazily after save/load or map transfers; on
    /// removal the handle is simply released so the VfxDef's fadeOutSeconds plays out smoothly.
    /// </summary>
    public class HediffComp_VfxEmitter : HediffComp
    {
        private VfxEmitterHandle handle;

        public HediffCompProperties_VfxEmitter Props => (HediffCompProperties_VfxEmitter)props;

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            MaintainVisual();
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            MaintainVisual();
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            // Stop maintaining so VfxDef.fadeOutSeconds fades the visual cleanly instead of popping.
            handle = default;
        }

        private void MaintainVisual()
        {
            VfxDef def = Props.vfxDef;
            if (def == null || Pawn == null || Pawn.Dead || !Pawn.Spawned || Pawn.Map == null)
            {
                if (!handle.IsNone)
                {
                    handle = default;
                }
                return;
            }

            MapComponent_VfxEmitterHost host = Pawn.Map.GetComponent<MapComponent_VfxEmitterHost>();
            if (host == null)
            {
                return;
            }

            if (!handle.IsNone && handle.Host != host)
            {
                handle.Host?.Destroy(handle);
                handle = default;
            }

            if (handle.IsNone || host.Resolve(handle) == null)
            {
                handle = host.Spawn(def, VfxAnchor.Follow(Pawn));
            }
            if (handle.IsNone)
            {
                return;
            }

            host.Maintain(handle);

            if (host.Resolve(handle) is IHediffVfxEmitter hediffEmitter)
            {
                HediffComp_Disappears disappears = parent.TryGetComp<HediffComp_Disappears>();
                float remaining = disappears != null ? Mathf.Clamp01(1f - disappears.Progress) : 1f;
                hediffEmitter.UpdateHediffState(parent, remaining);
            }
        }
    }
}
