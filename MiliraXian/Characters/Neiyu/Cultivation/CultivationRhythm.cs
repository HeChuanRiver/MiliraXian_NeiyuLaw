using System;
using System.Collections.Generic;
using System.Linq;
using MiliraXian.Characters.Common.Combat;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu.Cultivation;

internal static class CultivationTrials
{
    internal static string ProgressText(CultivationTrial trial, int current, int target) => trial == CultivationTrial.ColonyTime
        ? $"{Math.Floor(current / 600d) / 100:0.00} / {target / 60000d:0.##} 天"
        : $"{current} / {target}";

    internal static string Label(CultivationTrial trial) => trial switch
    {
        CultivationTrial.Attack => "MX_Cultivation_TrialAttack".Translate().ToString(), CultivationTrial.Switch => "MX_Cultivation_TrialSwitch".Translate().ToString(),
        CultivationTrial.Block => "MX_Cultivation_TrialBlock".Translate().ToString(), CultivationTrial.Dodge => "MX_Cultivation_TrialDodge".Translate().ToString(),
        CultivationTrial.Kills => "MX_Cultivation_TrialKills".Translate().ToString(), CultivationTrial.Skill => "MX_Cultivation_TrialSkill".Translate().ToString(),
        CultivationTrial.ColonyTime => "在殖民地居住", CultivationTrial.SwordHit => "剑形态普攻命中目标",
        CultivationTrial.ShieldAbsorb => "护身抵消攻击", CultivationTrial.BowHit => "弓形态普攻命中敌人", _ => "MX_Cultivation_TrialNone".Translate().ToString()
    };
}

public sealed partial class Hediff_NeiyuCultivation
{
    private readonly Dictionary<CultivationEffect, float> bonuses = new();
    private Dictionary<CultivationEffect, int> readyAt = new(), activeUntil = new();
    private HashSet<int> struckEnemies = new();
    private int combatUntil, combatMap = -1, spellForms;
    private int lastSwitchCount = -1000, lastCastCount = -1, nextQuietRecovery, lastDamage = -300;
    private int focusedTarget = -1, bowHasteUntil;
    [Flags] private enum FocusBuff { None, Damage = 1, Penetration = 2 }
    private FocusBuff focusBuff;
    private bool counterReady;
    internal static int Now => Find.TickManager?.TicksGame ?? 0;
    internal bool InCombat => pawn.Spawned && combatMap == pawn.Map.uniqueID && combatUntil > Now;
    internal float Bonus(CultivationEffect effect) => NeiyuPowerBalance.PassivesDisabled ? 0f : bonuses.GetValueOrDefault(effect);
    internal bool Has(CultivationEffect effect) => !NeiyuPowerBalance.PassivesDisabled && bonuses.ContainsKey(effect);
    internal static NeiyuCultivationNodeDef Definition(CultivationEffect effect) => CultivationService.ExtensionNodes[effect];
    internal bool Active(CultivationEffect effect) => Has(effect) && activeUntil.GetValueOrDefault(effect) > Now;
    internal bool Trigger(CultivationEffect effect)
    {
        if (!Has(effect) || readyAt.GetValueOrDefault(effect) > Now) return false;
        var node = Definition(effect);
        if (node.cooldownTicks > 0) readyAt[effect] = Now + node.cooldownTicks;
        if (node.durationTicks > 0)
        {
            activeUntil[effect] = Now + node.durationTicks;
            nextExpiry = Math.Min(nextExpiry, activeUntil[effect]);
            RefreshRhythmStats();
        }
        return true;
    }

    internal bool ValidEnemy(Thing target) => pawn.Spawned && !pawn.Dead && target is Pawn enemy
        && enemy.MapHeld == pawn.Map && enemy.HostileTo(pawn);
    private void Combat()
    {
        if (!pawn.Spawned || pawn.Dead) return;
        if (!InCombat) spellForms = 0;
        combatMap = pawn.Map.uniqueID;
        combatUntil = Now + 600;
    }

    private ThingDef removedWeapon;
    private int removedWeaponId = -1;
    internal void RemoveWeapon(ThingWithComps weapon)
    {
        ResetWeaponFocus();
        removedWeapon = weapon.def;
        removedWeaponId = weapon.thingIDNumber;
    }

    internal void EquipWeapon(ThingWithComps weapon)
    {
        var before = removedWeapon;
        int previousId = removedWeaponId;
        removedWeapon = null;
        removedWeaponId = -1;
        if (before == null || previousId == weapon.thingIDNumber || !pawn.Spawned || pawn.Dead) return;
        if (MXNeiyuShieldUtility.TryGetShieldComp(pawn, out var shield) && shield.Stage == 2
            && Trigger(CultivationEffect.SwitchShield))
            shield.RestoreCultivationCharges((int)Bonus(CultivationEffect.SwitchShield));

        var after = weapon.def;
        if (before == after || !IsForm(before) || !IsForm(after)) return;
        if (InCombat && Now - lastSwitchCount >= 120)
        {
            Count(CultivationTrial.Switch);
            lastSwitchCount = Now;
        }
        if (before.defName == "MX_Neiyu_Form_Flower" && after.defName == "MX_Neiyu_Form_Weapon"
            && Has(CultivationEffect.FlowerSword))
            pawn.abilities?.GetAbility(CultivationDefOf.MX_Neiyu_Flower_BlessingField)?
                .CompOfType<CompAbilityEffect_NeiyuFlowerBless>()?.BlessCaster();
        if (Trigger(CultivationEffect.SwitchCooldown) && pawn.abilities != null)
        {
            int reduction = (int)Bonus(CultivationEffect.SwitchCooldown);
            foreach (var ability in pawn.abilities.AllAbilitiesForReading)
                if (ability.def.category == CultivationDefOf.MX_NeiyuSkill && ability.CooldownTicksRemaining > 0)
                    Common.GameComponent_CharacterPowerTransition.ShortenCooldown(ability, reduction);
        }
        bool finale = InCombat && spellForms == 7 && Trigger(CultivationEffect.Finale);
        if (finale) spellForms = 0;
        Reactions.SwitchForm(before, after, finale, Now - lastDamage >= 180);
    }

    private static bool IsForm(ThingDef weapon) =>
        weapon.defName is "MX_Neiyu_Form_Flower" or "MX_Neiyu_Form_Weapon" or "MX_Neiyu_Form_Bow";

    internal void NotifyDodge(Pawn attacker)
    {
        if (!ValidEnemy(attacker)) return;
        Combat();
        Count(CultivationTrial.Dodge);
        Trigger(CultivationEffect.DodgeStep);
        Reactions.Offer(NeiyuReaction.Dodge);
    }
    internal void NotifyParry(bool perfect)
    {
        counterReady = Has(CultivationEffect.ParryCounter);
        Reactions.Parried(perfect);
    }
    internal void NotifyShield(DamageInfo damage, int before, int after, bool overloaded)
    {
        if (before != 3 && after == 3) Reactions.Offer(NeiyuReaction.Startled);
        else if (overloaded) Reactions.Offer(NeiyuReaction.Exhausted);
        else if (after != 3 && damage.Instigator?.HostileTo(pawn) == true) Reactions.Blocked(damage.Amount >= 30f);
        else if (after != 3) Reactions.RecordDecision(NeiyuReaction.Shield, "护身已全挡，未确认敌对攻击者");
        Count(CultivationTrial.ShieldAbsorb);
        if (damage.Instigator == null || !damage.Instigator.HostileTo(pawn)) return;
        Combat();
        Count(CultivationTrial.Block);
    }
    internal void NotifyCast(Ability ability, LocalTargetInfo? target)
    {
        if (NeiyuPowerBalance.AbilitiesDisabled || !pawn.Spawned || ability?.def == null) return;
        if (SpellForm(ability.def) != 0) Reactions.Cast();
        if (!InCombat && !(target.HasValue && ValidEnemy(target.Value.Thing))
            && !pawn.Map.mapPawns.AllPawnsSpawned.Any(p => p.HostileTo(pawn) && !p.Dead && !p.Downed
                && p.Position.DistanceToSquared(pawn.Position) <= 1600)) return;
        Combat();
        if (lastCastCount != Now) { Count(CultivationTrial.Skill); lastCastCount = Now; }
        spellForms |= SpellForm(ability.def);
    }

    internal static int SpellForm(AbilityDef ability) => ability.defName switch
    {
        "MX_Neiyu_Flower_BlessingField" or "MX_Neiyu_Flower_ToxinGarden" => 1,
        "MX_Neiyu_Sword_Skyfall" or "MX_Neiyu_Sword_ExecuteHead" => 2,
        "MX_Neiyu_Bow_ArrowBarrage" or "MX_Neiyu_ThunderMarkedStorm" => 4,
        _ => 0
    };
    public override void Notify_PawnPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
    {
        base.Notify_PawnPostApplyDamage(dinfo, totalDamageDealt);
        if (totalDamageDealt <= 0) return;
        lastDamage = Now;
        if (ValidEnemy(dinfo.Instigator)) Combat();
        if (!dinfo.Def.ExternalViolenceFor(pawn) || dinfo.Instigator == pawn) return;
        // 坍塌和无来源的直接打击也会造成实伤。周期伤害不能凭扣血单独触发。
        var armor = dinfo.Def.armorCategory?.armorRatingStat;
        if (armor == StatDefOf.ArmorRating_Sharp || armor == StatDefOf.ArmorRating_Blunt
            || dinfo.Tool != null || dinfo.Weapon != null || dinfo.Def.isExplosive
            || dinfo.Instigator is Pawn or Building or Projectile || Patch_CombatBlockProjectile.Current != null)
            Reactions.HitBy(dinfo.Instigator);
    }
    public override void Notify_PawnDamagedThing(Thing thing, DamageInfo dinfo, DamageWorker.DamageResult result)
    {
        base.Notify_PawnDamagedThing(thing, dinfo, result);
        if (pawn.Spawned && thing is Pawn victim && result?.totalDamageDealt > 0f && dinfo.Def.ExternalViolenceFor(victim))
            Reactions.Damaged(victim);
    }
    public override void Notify_PawnUsedVerb(Verb verb, LocalTargetInfo targets)
    {
        base.Notify_PawnUsedVerb(verb, targets);
        if (targets.Thing is Pawn { Spawned: true, Dead: false, Downed: false } enemy && ValidEnemy(enemy))
            Reactions.Engage();
    }
    public override void Notify_KilledPawn(Pawn victim, DamageInfo? dinfo)
    {
        base.Notify_KilledPawn(victim, dinfo);
        if (pawn.Spawned && victim != pawn && victim.HostileTo(pawn) && dinfo?.Instigator == pawn)
        { Combat(); Count(CultivationTrial.Kills); }
    }
    private void ResetWeaponFocus()
    {
        focusBuff = FocusBuff.None;
        focusedTarget = -1;
    }
    internal void AimAt(Thing target)
    {
        if (target?.thingIDNumber != focusedTarget) ResetWeaponFocus();
    }

    internal enum NormalHit { None, Other, Sword, Bow }
    internal static NormalHit HitForm(DamageInfo damage)
    {
        if (Patch_CombatBlockProjectile.Current is Projectile projectile)
        {
            if (projectile.Launcher != damage.Instigator || damage.Def != projectile.DamageDef) return NormalHit.None;
            if (projectile is Projectile_HomingShard or Projectile_BigArrowSplit) return NormalHit.Bow;
            return damage.Weapon?.IsRangedWeapon == true && projectile is not Projectile_NeiyuBarrageArrow ? NormalHit.Other : NormalHit.None;
        }
        if (damage.Tool == null || damage.Instigator is not Pawn p || p.jobs?.curDriver is IPostureExecutionDriver) return NormalHit.None;
        return damage.Weapon?.defName switch
        {
            "MX_Neiyu_Form_Weapon" => NormalHit.Sword, _ => NormalHit.Other
        };
    }
    private bool Equipped(NormalHit form) => pawn.equipment?.Primary?.def.defName == (form == NormalHit.Sword ? "MX_Neiyu_Form_Weapon" : "MX_Neiyu_Form_Bow");
    internal float BeginDamage(Pawn enemy, NormalHit form, out bool first, out bool counter)
    {
        // Reserve one-shot bonuses before the damage worker can produce another damage packet.
        first = Has(CultivationEffect.FirstStrike) && struckEnemies.Add(enemy.thingIDNumber);
        counter = counterReady && Has(CultivationEffect.ParryCounter);
        float factor = first ? Bonus(CultivationEffect.FirstStrike) : 1f;
        if (counter)
        {
            counterReady = false;
            factor *= 1f + Bonus(CultivationEffect.ParryCounter);
        }
        if ((form == NormalHit.Sword || form == NormalHit.Bow) && Equipped(form))
        {
            AimAt(enemy);
            if ((focusBuff & FocusBuff.Damage) != 0)
                factor *= 1f + Bonus(form == NormalHit.Sword ? CultivationEffect.SwordFocus : CultivationEffect.BowFocus);
        }
        return factor;
    }
    internal void CancelDamage(Pawn enemy, bool first, bool counter)
    {
        if (first) struckEnemies.Remove(enemy.thingIDNumber);
        if (counter) counterReady = true;
    }

    internal void LandedHit(NormalHit form, bool hostile)
    {
        if (form == NormalHit.None) return;
        if (hostile)
        {
            Reactions.Engage();
            Combat();
            Count(CultivationTrial.Attack);
        }
        if (form == NormalHit.Other) return;
        Count(form == NormalHit.Sword ? CultivationTrial.SwordHit : CultivationTrial.BowHit);
        if (form == NormalHit.Sword && Has(CultivationEffect.SwordResonance)
            && MXNeiyuShieldUtility.TryGetShieldComp(pawn, out var shield) && shield.Stage == 2)
        {
            var meter = SwordMeter;
            meter?.AddValue(1);
            SettleSwordMeter(meter, shield);
        }
    }

    internal void ConfirmDamage(Pawn enemy, NormalHit form)
    {
        if (form == NormalHit.Bow && Equipped(form)) Reactions.BowHit();
        if (form == NormalHit.None) Combat();
        if (form is not (NormalHit.Sword or NormalHit.Bow) || !Equipped(form)) return;
        AimAt(enemy);
        focusedTarget = enemy.thingIDNumber;
        if (Has(form == NormalHit.Sword ? CultivationEffect.SwordFocus : CultivationEffect.BowFocus))
            focusBuff |= FocusBuff.Damage;
        if (form == NormalHit.Sword && Has(CultivationEffect.ArmorFocus))
            focusBuff |= FocusBuff.Penetration;
        if (form == NormalHit.Bow && Has(CultivationEffect.BowCooldown))
        {
            if (bowHasteUntil <= Now && pawn.stances?.curStance is Stance_Cooldown { verb: not Verb_CastAbility } cooldown
                && cooldown.verb?.EquipmentSource?.def.defName == "MX_Neiyu_Form_Bow")
                cooldown.ticksLeft = Mathf.Max(1, Mathf.RoundToInt(cooldown.ticksLeft * (1f - Bonus(CultivationEffect.BowCooldown))));
            bowHasteUntil = Now + Definition(CultivationEffect.BowCooldown).durationTicks;
        }
    }

    internal float SwordPenetration(Verb verb) => verb is Verb_MeleeAttack && pawn.jobs?.curDriver is not IPostureExecutionDriver
        && verb.EquipmentSource?.def.defName == "MX_Neiyu_Form_Weapon"
        && (focusBuff & FocusBuff.Penetration) != 0 && verb.CurrentTarget.Thing?.thingIDNumber == focusedTarget ? Bonus(CultivationEffect.ArmorFocus) : 0f;
    internal float AttackCooldown(Verb verb, float seconds) => verb is not Verb_CastAbility
        && verb?.EquipmentSource?.def.defName == "MX_Neiyu_Form_Bow" && bowHasteUntil > Now
            ? seconds * (1f - Bonus(CultivationEffect.BowCooldown)) : seconds;

    private HediffComp_SwordResonance SwordMeter => GetComp<HediffComp_SwordResonance>();
    private void SettleSwordMeter(Common.HediffComp_PawnSpecialResource meter, HediffComp_MXNeiyuCountShield shield)
    {
        if (meter != null && meter.CurrentValue >= meter.MaxValue && Trigger(CultivationEffect.SwordResonance))
        {
            meter.SetValue(0);
            shield.RestoreCultivationCharges((int)Bonus(CultivationEffect.SwordResonance));
        }
    }
    private void AddRhythmStats(Dictionary<StatDef, float> offsets, Dictionary<StatDef, float> factors)
    {
        float speed = Bonus(CultivationEffect.MoveSpeed);
        if (Active(CultivationEffect.DodgeStep)) speed += Bonus(CultivationEffect.DodgeStep);
        if (Active(CultivationEffect.BreakStep)) speed += Bonus(CultivationEffect.BreakStep);
        if (Active(CultivationEffect.ShieldOverload)) speed -= .2f;
        if (speed != 0f) offsets[StatDefOf.MoveSpeed] = offsets.GetValueOrDefault(StatDefOf.MoveSpeed) + speed;
        if (Active(CultivationEffect.Finale)) factors[StatDefOf.MoveSpeed] = factors.GetValueOrDefault(StatDefOf.MoveSpeed, 1f) * (1f + Bonus(CultivationEffect.Finale));
        if (Has(CultivationEffect.ApparelProtection) && WearingNeiyuApparel)
            factors[StatDefOf.IncomingDamageFactor] = factors.GetValueOrDefault(StatDefOf.IncomingDamageFactor, 1f) * (1f - Bonus(CultivationEffect.ApparelProtection));
    }
    private bool WearingNeiyuApparel => pawn.apparel?.WornApparel.Any(a => a.def == CultivationDefOf.MiliraXian_NeiyuNormal) == true;
    public override void TickInterval(int delta)
    {
        base.TickInterval(delta);
        if (pawn.Dead) return;
        if (nextExpiry <= Now) ExpireEffects();
        if (!pawn.Spawned) return;
        if (pawn.Map.IsPlayerHome && pawn.IsFreeColonist) Count(CultivationTrial.ColonyTime, delta);
        if (!Has(CultivationEffect.SwordResonance) && !Has(CultivationEffect.QuietShield)) return;
        if (!pawn.IsHashIntervalTick(60, delta)) return;
        if (!MXNeiyuShieldUtility.TryGetShieldComp(pawn, out var shield) || shield.Stage != 2) return;
        if (Has(CultivationEffect.SwordResonance)) SettleSwordMeter(SwordMeter, shield);
        if (!pawn.Drafted && Has(CultivationEffect.QuietShield) && Now - lastDamage >= 300 && Now >= nextQuietRecovery)
        {
            var recovery = Definition(CultivationEffect.QuietShield);
            nextQuietRecovery = Now + recovery.cooldownTicks;
            shield.RestoreCultivationCharges((int)recovery.value, Mathf.FloorToInt(shield.Phase2MaxCharges * recovery.secondary));
        }
    }
    private int nextExpiry = int.MaxValue;
    private void ExpireEffects()
    {
        foreach (var effect in activeUntil.Where(pair => pair.Value <= Now).Select(pair => pair.Key).ToArray())
            activeUntil.Remove(effect);
        nextExpiry = activeUntil.Values.DefaultIfEmpty(int.MaxValue).Min();
        RefreshRhythmStats();
    }
    private void RefreshRhythmStats()
    {
        base.Notify_PerkTreeChanged(pawn, Tree);
        StatDefOf.MoveSpeed.Worker.ClearCacheForThing(pawn);
        pawn.health.Notify_HediffChanged(this);
        pawn.needs?.mood?.thoughts?.situational?.Notify_SituationalThoughtsDirty();
    }
    private void ExposeRhythm()
    {
        ExposeTrials();
        // Redesigned effects have different durations and trigger conditions than the retired clocks.
        Scribe_Collections.Look(ref readyAt, "rhythmReadyAt", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref activeUntil, "rhythmActiveUntil", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref struckEnemies, "rhythmStruckEnemies", LookMode.Value);
        Scribe_Defs.Look(ref removedWeapon, "rhythmRemovedWeapon");
        Scribe_Values.Look(ref removedWeaponId, "rhythmRemovedWeaponId", -1);
        Scribe_Values.Look(ref counterReady, "rhythmCounter");
        Scribe_Values.Look(ref focusBuff, "rhythmFocusBuff");
        Scribe_Values.Look(ref focusedTarget, "rhythmFocus", -1);
        Scribe_Values.Look(ref bowHasteUntil, "rhythmBowHaste");
        Scribe_Values.Look(ref combatUntil, "featherCombatUntil"); Scribe_Values.Look(ref combatMap, "featherCombatMap", -1);
        Scribe_Values.Look(ref spellForms, "featherSpellForms");
        Scribe_Values.Look(ref lastSwitchCount, "featherLastSwitch", -1000);
        Scribe_Values.Look(ref nextQuietRecovery, "rhythmQuietRecovery");
        Scribe_Values.Look(ref lastDamage, "rhythmLastDamage", -300);
        if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            readyAt ??= new(); activeUntil ??= new(); struckEnemies ??= new();
            nextExpiry = activeUntil.Values.DefaultIfEmpty(int.MaxValue).Min();
        }
    }
}
