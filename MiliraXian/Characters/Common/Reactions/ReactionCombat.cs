using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Common.Combat;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using static MiliraXian.Characters.Common.Reactions.ReactionFace;

namespace MiliraXian.Characters.Common.Reactions;

// 暂停时也能连续切换征召，架势系统拦下的命令不计数。
[HarmonyPatch(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted), MethodType.Setter)]
internal static class Patch_ReactionDraft
{
    private static void Postfix(Pawn_DraftController __instance)
    {
        if (__instance.pawn is { Spawned: true } pawn)
            PawnReactions.For(pawn)?.DraftChanged();
    }
}

// 原版自然落雷也会产生一次火焰爆炸。此处取实际爆点，霓羽自己的雷电画面不会触发。
[HarmonyPatch(typeof(Pawn), nameof(Pawn.Notify_Explosion))]
internal static class Patch_ReactionNearbyExplosion
{
    private static void Postfix(Pawn __instance, Explosion explosion)
    {
        if (__instance.Spawned && __instance.Faction == Faction.OfPlayer && PawnReactions.For(__instance) is { } reactions && explosion.instigator != __instance
            && explosion.damAmount > 0 && __instance.Position.DistanceToSquared(explosion.Position) <= 49
            && GenSight.LineOfSight(__instance.Position, explosion.Position, __instance.Map))
            reactions.WatchExplosion(explosion);
    }
}

[HarmonyPatch(typeof(Pawn), nameof(Pawn.Notify_BulletImpactNearby))]
internal static class Patch_ReactionNearbyBullet
{
    private static void Postfix(Pawn __instance, BulletImpactData impactData)
    {
        if (!Patch_CombatBlockProjectile.BlockedByShield && impactData.hitThing == null
            && impactData.bullet?.intendedTarget.Thing == __instance)
            PawnReactions.For(__instance)?.NearMiss(impactData.bullet.Launcher);
    }
}

internal abstract partial class PawnReactions
{
    // 原版爆炸先通知附近角色，再逐格结算。只在结束后响应未伤及自己的爆炸。
    private List<Explosion> nearbyExplosions;

    internal void WatchExplosion(Explosion explosion) => (nearbyExplosions ??= new()).Add(explosion);

    internal void ExplosionHit(DamageInfo damage)
    {
        if (nearbyExplosions == null) return;
        for (int i = nearbyExplosions.Count - 1; i >= 0; i--)
        {
            Explosion explosion = nearbyExplosions[i];
            if (explosion.damType == damage.Def && explosion.instigator == damage.Instigator)
                nearbyExplosions.RemoveAt(i);
        }
    }

    private void ReviewExplosions()
    {
        if (nearbyExplosions is not { Count: > 0 }) return;
        bool missed = false;
        for (int i = nearbyExplosions.Count - 1; i >= 0; i--)
        {
            if (nearbyExplosions[i].Spawned) continue;
            nearbyExplosions.RemoveAt(i);
            missed = true;
        }
        if (missed) Offer(Startled);
    }

    protected struct ThreeChanges
    {
        private int? first, second;
        public bool Record(int now, int window)
        {
            if (first.HasValue && now - first.Value <= window)
            {
                this = default;
                return true;
            }
            first = second;
            second = now;
            return false;
        }
    }

    private ThreeChanges draftChanges;
    protected ThreeChanges workChanges;
    protected bool PeacefulOrders => !InDanger && !close && !targeted && battleSince == 0;
    protected int battleSince;
    private int standSince, lastContact, nextDanger, lastDraft, lastUndrafted, nextVictory, safeUntil;
    private bool drafted, close, targeted, raid, participated;
    protected bool Fighting => InCombat || Now < engagedUntil;
    protected virtual bool Enemy(Pawn other) => other.HostileTo(Pawn);
    protected virtual void OnDamageDealt(Pawn target) { }
    protected virtual void OnHit(Thing attacker) { }
    protected virtual void CheckWarmup(Stance_Warmup warmup, bool initial) { }
    protected virtual bool CanCelebrate => true;
    protected virtual bool EveryoneSafe() => true;
    protected virtual bool WonBattle => raid && participated;
    protected virtual ReactionFace NearbyThreat => Startled;
    protected virtual int DraftWindow => 450;
    internal virtual void Swing(Pawn target, bool missed) { }

    internal static void MeleeMiss(Pawn attacker, Pawn target)
    {
        if (target == null || attacker == null) return;
        For(target)?.NearMiss(attacker);
        For(attacker)?.Swing(target, true);
    }

    // 已有伤害结算入口同时提供了最终伤害和受害者，不必再给 TakeDamage 加一套补丁。
    internal static void DamageResolved(Pawn victim, DamageInfo damage, float amount)
    {
        if (damage.Instigator is Pawn { Spawned: true } attacker && attacker != victim &&
            attacker.Faction == Faction.OfPlayer && For(attacker) is { } reactions)
            reactions.HitResolved(victim, damage);
        if (!victim.Spawned || victim.Downed || damage.Instigator == null
            || !damage.Instigator.HostileTo(Faction.OfPlayer) || !DirectHit(victim, damage)) return;
        Patch_ReactionWitness.Witnesses(victim, victim.Map, false, damage.Instigator, amount);
    }

    protected virtual void HitResolved(Pawn victim, DamageInfo damage) { }

    internal static bool DirectHit(Pawn pawn, DamageInfo damage)
    {
        if (!damage.Def.ExternalViolenceFor(pawn) || damage.Instigator == pawn) return false;
        var armor = damage.Def.armorCategory?.armorRatingStat;
        return armor == StatDefOf.ArmorRating_Sharp || armor == StatDefOf.ArmorRating_Blunt
            || damage.Tool != null || damage.Weapon != null || damage.Def.isExplosive
            || damage.Instigator is Verse.Pawn or Building or Projectile || Patch_CombatBlockProjectile.Current != null;
    }

    internal void JoinBattle()
    {
        safeUntil = 0;
        draftChanges = workChanges = default;
        if (battleSince == 0) battleSince = Now;
        lastContact = Now;
    }

    internal void NearMiss(Thing attacker)
    {
        if (attacker == null || !attacker.HostileTo(Pawn)) return;
        JoinBattle();
        Offer(Dodge);
    }

    internal void HitBy(Thing attacker)
    {
        Offer(Ouch);
        if (attacker?.HostileTo(Pawn) == true) JoinBattle();
        OnHit(attacker);
    }

    internal void Damaged(Pawn target)
    {
        if (target == Pawn || Pawn.MentalStateDef == MentalStateDefOf.SocialFighting) return;
        OnDamageDealt(target);
        if (!target.HostileTo(Pawn)) return;
        JoinBattle();
        participated = true;
        if (target.GetLord()?.LordJob is LordJob_AssaultColony) raid = true;
    }

    internal void DraftChanged()
    {
        if (!initialized || Current.ProgramState != ProgramState.Playing) return;
        int now = Now;
        if (drafted != Pawn.Drafted)
        {
            drafted = Pawn.Drafted;
            standSince = 0;
            lastDraft = now;
            if (!PeacefulOrders) draftChanges = default;
            else if (draftChanges.Record(now, DraftWindow))
            {
                Offer(Doubt, use: Scene.Standby, followUp: true);
            }
            if (!drafted && battleSince > 0) lastUndrafted = now;
            nextDanger = 0;
        }
    }

    protected virtual bool QuietAfterBattle => false;

    private void BattleTick(bool initial)
    {
        int now = Now;
        ReviewExplosions();
        if (initial) drafted = Pawn.Drafted;
        var warmup = Pawn.stances?.curStance as Stance_Warmup;
        CheckWarmup(warmup, initial);
        if (warmup == null || warmup.startedTick == lastAimTick) return;
        lastAimTick = warmup.startedTick;
        if (!initial && warmup.focusTarg.Pawn is { Spawned: true, Dead: false, Downed: false } enemy && Enemy(enemy))
            Engage();
    }

    private void ReviewBattle(bool initial)
    {
        int now = Now;
        if (now < nextDanger || Pawn.Downed || !Pawn.Awake() || Pawn.Map != Find.CurrentMap) return;
        nextDanger = now + (Pawn.Drafted || Fighting ? 75 : 240);
        bool adjacent = false, aimed = false, nearby = false;
        foreach (var attack in Pawn.Map.attackTargetsCache.TargetsHostileToFaction(Faction.OfPlayer))
        {
            if (attack.Thing is not { Spawned: true } hostile || hostile == Pawn) continue;
            int dist = hostile.Position.DistanceToSquared(Pawn.Position);
            bool aiming = attack.TargetCurrentlyAimingAt.Thing == Pawn &&
                (hostile is not Pawn shooter || shooter.stances.curStance is Stance_Warmup { verb: { IsMeleeAttack: false } });
            if (dist > 900 && !aiming || !GenHostility.IsActiveThreatToPlayer(attack)) continue;
            aimed |= aiming;
            if (dist > 900) continue;
            if (nearby && (dist > 6 || adjacent) && (raid || !Fighting)) continue;
            if (!GenSight.LineOfSight(Pawn.Position, hostile.Position, Pawn.Map)) continue;
            nearby = true;
            adjacent |= dist <= 6;
            if (hostile is Pawn p && p.GetLord()?.LordJob is LordJob_AssaultColony && Fighting) raid = true;
        }
        if (!initial)
        {
            if (adjacent && !close) Offer(NearbyThreat);
            else if (aimed && !targeted || nearby && drafted && now - lastDraft < 100) Offer(ReactionFace.Alert);
        }
        close = adjacent;
        targeted = aimed;
        if (drafted && !Fighting && !nearby && !aimed && Pawn.CurJobDef == JobDefOf.Wait_Combat)
        {
            if (standSince == 0) standSince = now;
            if (now - standSince >= 1800)
            {
                standSince = int.MaxValue;
                Offer(Bored, use: Scene.Standby);
            }
        }
        else standSince = 0;
        if (Fighting) { JoinBattle(); return; }
        if (nearby || aimed) { safeUntil = 0; return; }
        if (battleSince == 0)
        {
            if (!drafted && now <= safeUntil && safeUntil > 0)
            {
                safeUntil = 0;
                Offer(Relief);
            }
            return;
        }
        if (now - lastContact < 240) return;
        if (WonBattle && CanCelebrate && now >= nextVictory && !GenHostility.AnyHostileActiveThreatToPlayer(Pawn.Map) && EveryoneSafe())
        {
            nextVictory = now + 2500;
            Offer(Victory, wait: 180);
        }
        else if (QuietAfterBattle) safeUntil = 0;
        else if (lastContact - battleSince >= 5000) Offer(Exhausted);
        else if (!drafted && lastUndrafted >= battleSince) Offer(Relief);
        else if (drafted) safeUntil = now + 2500;
        battleSince = 0;
        raid = participated = false;
    }
}
