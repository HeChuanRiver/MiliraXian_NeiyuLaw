using MiliraXian.Characters.QingHe.Things;
using MiliraXian.Characters.QingHe.Defs;
using MiliraXian.Characters.QingHe.Things.Weapons;
using RimWorld;
using UnityEngine;
using Verse;
using MiliraXian.Characters.Common;

namespace MiliraXian.Characters.QingHe.Abilities
{
    public class CompProperties_AbilityLunarMirror : CompProperties_AbilityEffect
    {
        public ThingDef shieldDef;
        public int durationTicks = 2700;

        public CompProperties_AbilityLunarMirror()
        {
            compClass = typeof(CompAbilityEffect_LunarMirror);
        }
    }

    public class CompAbilityEffect_LunarMirror : CompAbilityEffect
    {
        public new CompProperties_AbilityLunarMirror Props => (CompProperties_AbilityLunarMirror)props;

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn caster = parent?.pawn;
            if (caster == null || caster.Map == null || Props.shieldDef == null)
            {
                return;
            }

            IntVec3 cell = target.Cell;
            if (!cell.IsValid || !cell.InBounds(caster.Map) || !cell.Standable(caster.Map))
            {
                return;
            }

            Thing thing = GenSpawn.Spawn(Props.shieldDef, cell, caster.Map, WipeMode.Vanish);
            CompLunarMirrorShield shield = thing.TryGetComp<CompLunarMirrorShield>();
            shield?.Init(caster, Props.durationTicks);
        }

        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            base.DrawEffectPreview(target);
            Map map = Find.CurrentMap;
            if (map == null || !target.Cell.IsValid)
            {
                return;
            }

            GenDraw.DrawRadiusRing(
                target.Cell,
                ResolveShieldRadius(),
                new Color(0.62f, 0.88f, 1f, 0.30f));
        }

        private float ResolveShieldRadius()
        {
            if (Props.shieldDef?.comps != null)
            {
                for (int i = 0; i < Props.shieldDef.comps.Count; i++)
                {
                    if (Props.shieldDef.comps[i] is CompProperties_LunarMirrorShield shieldProps)
                    {
                        return shieldProps.radius;
                    }
                }
            }

            return 4f;
        }
    }
}
