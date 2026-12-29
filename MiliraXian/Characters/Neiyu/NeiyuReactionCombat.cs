using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Common.Combat;
using MiliraXian.Characters.Neiyu.Cultivation;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using static MiliraXian.Characters.Neiyu.NeiyuReaction;

namespace MiliraXian.Characters.Neiyu;

// 暂停时也能连续切换征召，架势系统拦下的命令不计数。
[HarmonyPatch(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted), MethodType.Setter)]
internal static class Patch_NeiyuDraft
{
    private static void Postfix(Pawn_DraftController __instance)
    {
        if (__instance.pawn is { Spawned: true } pawn)
            CultivationService.State(pawn)?.Reactions.DraftChanged();
    }
}

// 原版自然落雷也会产生一次火焰爆炸。此处取实际爆点，霓羽自己的雷电画面不会触发。
[HarmonyPatch(typeof(Pawn), nameof(Pawn.Notify_Explosion))]
internal static class Patch_NeiyuNearbyExplosion
{
    private static void Postfix(Pawn __instance, Explosion explosion)
    {
        if (NeiyuEquipmentUtility.IsNeiyu(__instance) && __instance.Spawned && explosion.instigator != __instance
            && explosion.damAmount > 0 && __instance.Position.DistanceToSquared(explosion.Position) <= 49
            && GenSight.LineOfSight(__instance.Position, explosion.Position, __instance.Map))
            CultivationService.State(__instance)?.Reactions.Offer(Startled);
    }
}

[HarmonyPatch(typeof(Pawn), nameof(Pawn.Notify_BulletImpactNearby))]
internal static class Patch_NeiyuNearbyBullet
{
    private static void Postfix(Pawn __instance, BulletImpactData impactData)
    {
        if (impactData.hitThing == null && impactData.bullet?.intendedTarget.Thing == __instance)
            CultivationService.State(__instance)?.Reactions.NearMiss(impactData.bullet.Launcher);
    }
}

internal sealed partial class NeiyuReactions
{
    private int battleSince, standSince, lastContact, nextDanger, lastDraft, changes, lastBurst, castCount;
    private int lastBlow, blows, strongUntil, lastUndrafted, nextVictory, safeUntil;
    private bool drafted, close, targeted, raid, participated;
    private Pawn executionTarget;
    private readonly Dictionary<int, int> reflected = new();
    private int lastStorm = -1, firstThunder;
    internal void ThunderHit(int cast, Pawn target)
    {
        if (lastStorm != cast)
        {
            lastStorm = cast;
            firstThunder = target.thingIDNumber;
        }
        else if (firstThunder > 0 && firstThunder != target.thingIDNumber)
        {
            firstThunder = 0;
            Offer(Wink, wait: 180);
        }
    }
    private bool Fighting => owner.InCombat || Now < engagedUntil;

    internal void JoinBattle()
    {
        safeUntil = 0;
        if (battleSince == 0) battleSince = Now;
        lastContact = Now;
    }

    internal void NearMiss(Thing attacker)
    {
        if (attacker == null || !attacker.HostileTo(Pawn)) return;
        JoinBattle();
        Offer(Dodge);
    }

    internal void Blocked(bool heavy)
    {
        JoinBattle();
        if (heavy || Now - lastBlow >= 600) Offer(Shield, wait: 100);
        else Offer(Shield);
        Blows();
    }

    private void Blows()
    {
        blows = Now - lastBlow > 180 ? 1 : blows + 1;
        lastBlow = Now;
        if (blows < 4) return;
        blows = 0;
        Offer(Angry, wait: 240);
    }

    internal void HitBy(Thing attacker)
    {
        Offer(Ouch);
        if (attacker?.HostileTo(Pawn) == true)
        {
            JoinBattle();
            Blows();
        }
        else if (attacker?.Faction == Faction.OfPlayer && Pawn.MentalStateDef != MentalStateDefOf.SocialFighting)
            Offer(HurtFeelings, attacker.thingIDNumber, wait: 360);
    }

    internal void Reflected(Projectile shot, bool perfect)
    {
        reflected[shot.thingIDNumber] = Now + 900;
        if (!perfect) Offer(Wink, wait: 130);
    }

    internal void Damaged(Pawn target)
    {
        if (target == Pawn || Pawn.MentalStateDef == MentalStateDefOf.SocialFighting) return;
        bool returned = Patch_CombatBlockProjectile.Current is { } shot && reflected.Remove(shot.thingIDNumber);
        if (target.Faction == Faction.OfPlayer)
        {
            if (!target.Dead)
                Offer(Awkward, use: Scene.Battle, wait: 120);
            return;
        }
        if (!target.HostileTo(Pawn)) return;
        JoinBattle();
        participated = true;
        if (target.GetLord()?.LordJob is LordJob_AssaultColony) raid = true;
        if (returned) Offer(Giggle, use: Scene.Battle, wait: 300);
        if (target.kindDef.combatPower >= 250f && (target.Dead || target.Downed)) Offer(Victory, wait: 240);
    }

    internal void Cast()
    {
        if (lastBurst == 0 || Now - lastBurst > 1200) { castCount = 0; lastBurst = Now; }
        if (++castCount >= 3)
        {
            castCount = 0;
            Offer(Exhausted, wait: 240);
        }
    }

    internal void DraftChanged()
    {
        if (!initialized || Current.ProgramState != ProgramState.Playing) return;
        int now = Now;
        if (drafted != Pawn.Drafted)
        {
            drafted = Pawn.Drafted;
            standSince = 0;
            changes = now - lastDraft <= 450 ? changes + 1 : 1;
            lastDraft = now;
            if (changes >= 3 && !Fighting)
            {
                changes = 0;
                Offer(Doubt, use: Scene.Standby, followUp: true);
            }
            if (!drafted && battleSince > 0) lastUndrafted = now;
            nextDanger = 0;
        }
    }

    private void BattleTick(bool initial)
    {
        int now = Now;
        if (initial) drafted = Pawn.Drafted;
        var warmup = Pawn.stances?.curStance as Stance_Warmup;
        if (executionTarget != null)
        {
            if (executionTarget.Dead) Offer(StunnedSilent, use: Scene.Battle, wait: 180);
            if (executionTarget.Dead || warmup?.startedTick != lastAimTick) executionTarget = null;
        }
        if (warmup != null && warmup.startedTick != lastAimTick)
        {
            lastAimTick = warmup.startedTick;
            string spell = (warmup.verb as Verb_CastAbility)?.ability?.def.defName;
            if (spell == "MX_Neiyu_Sword_ExecuteHead") executionTarget = warmup.focusTarg.Pawn;
            if (!initial && spell is ("MX_Neiyu_Sword_Skyfall" or "MX_Neiyu_Sword_ExecuteHead")) Offer(Focus);
            if (!initial && warmup.focusTarg.Pawn is { Spawned: true, Dead: false, Downed: false } enemy && owner.ValidEnemy(enemy))
            {
                if (enemy.kindDef.combatPower >= 250f && now >= strongUntil)
                {
                    strongUntil = now + 1200;
                    Offer(Focus);
                }
                Engage();
            }
        }
    }

    internal void ExecutionFinished(bool cut)
    {
        executionTarget = null;
        if (cut) Offer(Victory, wait: 210);
    }

    private void ReviewBattle(bool initial)
    {
        int now = Now;
        foreach (int id in reflected.Keys)
            if (reflected[id] < now) reflected.Remove(id);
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
            if (adjacent && !close) Offer(Startled);
            else if (aimed && !targeted || nearby && drafted && now - lastDraft < 100) Offer(NeiyuReaction.Alert);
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
        if (raid && participated && !GenHostility.AnyHostileActiveThreatToPlayer(Pawn.Map) && now >= nextVictory)
        {
            nextVictory = now + 2500;
            Offer(Victory, wait: 180);
        }
        else if (lastContact - battleSince >= 5000) Offer(Exhausted);
        else if (!drafted && lastUndrafted >= battleSince) Offer(Relief);
        else if (drafted) safeUntil = now + 2500;
        battleSince = 0;
        raid = participated = false;
    }
}
