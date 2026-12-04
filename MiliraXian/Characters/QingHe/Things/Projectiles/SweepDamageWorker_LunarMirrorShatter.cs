using MiliraXian.Characters.Common.AbnormalSystem;
using MiliraXian.Characters.Common.AbnormalSystem.Effects;
using MiliraXian.Characters.Common.SweepDamage;
using Verse;

namespace MiliraXian.Characters.QingHe.Things.Projectiles
{
    /// <summary>霜月镜碎镜爆发附带的寒冷积累配置。</summary>
    public class LunarMirrorShatterExtension : DefModExtension
    {
        public float coldAccumulation = 55f;
    }

    /// <summary>
    /// 霜月镜碎镜爆发的出伤处理：沿用常规区域伤害结算，并对命中的存活单位施加大量寒冷积累。
    /// </summary>
    public class SweepDamageWorker_LunarMirrorShatter : SweepDamageWorker
    {
        public override void ApplyHit(SweepDamageSource source, Thing target)
        {
            base.ApplyHit(source, target);
            if (target is not Pawn pawn || pawn.Dead)
            {
                return;
            }

            float baseCold = def?.GetModExtension<LunarMirrorShatterExtension>()?.coldAccumulation ?? 55f;
            if (baseCold <= 0f)
            {
                return;
            }

            float effectFactor = MX_QH_PerkUtility.GetSpellEffectFactor(source.caster);
            AbnormalSystem.ApplyAccumulation(source.caster, pawn, MX_AbnormalDefOf.MX_AbnormalCold, baseCold * effectFactor);
        }
    }
}
