using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.QingHe.Things
{
    /// <summary>
    /// 冬季共鸣花信风铃短时地面白霜视觉发射器：
    /// 复用 MX_QH_LunarMirrorGround 的模式 1（实心柔和白冰晶霜 + 3 朵淡六角雪花），
    /// 0.28 秒快速结霜成形、结束前 0.60 秒柔和化去。
    /// </summary>
    internal sealed class WinterFrostPatchEmitter : VfxEmitter
    {
        private CompWinterFrostPatch patch;
        private float patchSeed;

        private int frostQuadSlot;
        private int frostMetaSlot;
        private int frostParamsSlot;

        internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
        {
            base.Reset(effect, anchor, version, nowTick, position);

            frostQuadSlot = effect.RequireVectorSlot("frostQuad");
            frostMetaSlot = effect.RequireVectorSlot("frostMeta");
            frostParamsSlot = effect.RequireVectorSlot("frostParams");

            patch = anchor.Kind == VfxAnchorKind.ThingComp ? anchor.Comp as CompWinterFrostPatch : null;
            uint seed = patch?.parent != null
                ? (uint)(patch.parent.thingIDNumber * 2654435761u + 547u)
                : 418931u;
            patchSeed = (seed % 997u) * 0.149f;
        }

        internal override bool Advance(float deltaSeconds, int nowTick, Map map)
        {
            if (!base.Advance(deltaSeconds, nowTick, map))
            {
                return false;
            }

            CompWinterFrostPatch owner = patch;
            if (owner == null || owner.parent == null || owner.parent.Destroyed || owner.parent.Map != map)
            {
                return false;
            }

            float radius = Mathf.Max(0.5f, owner.CurrentRadius);
            float t = owner.AgeSeconds;
            float remaining = owner.RemainingSeconds;

            float env = Smooth01(t / 0.28f) * Smooth01(remaining / 0.60f);
            float halfSide = radius + 1.1f;

            SetVectorChannel(frostQuadSlot, new Vector4(halfSide, halfSide, 0f, 0f));
            SetVectorChannel(frostMetaSlot, new Vector4(radius, env, t, patchSeed));
            SetVectorChannel(frostParamsSlot, new Vector4(1f, 0.58f, 0.55f, 0.40f));

            return true;
        }

        private static float Smooth01(float x)
        {
            float t = Mathf.Clamp01(x);
            return t * t * (3f - 2f * t);
        }
    }
}
