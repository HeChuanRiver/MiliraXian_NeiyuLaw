using System.Collections.Generic;
using MiliraXian.Characters.Common;
using MiliraXian.Characters.Common.Vfx;
using MiliraXian.Characters.Common.Vfx.BladeBody;
using MiliraXian.Characters.Common.Vfx.Emitter;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MiliraXian.Characters.Mingyuan;

public sealed class JobDriver_MingyuanTimeBurn : JobDriver_CastAbility, IBladePoseSource
{
    private enum Stage
    {
        Charging, Dashing,
        MultiSlashing, // 旧版进行中的任务仍按原有名字和序号读档。
        FinisherPreparation, Finisher, Rewinding, Completed, Interrupted
    }
    private Stage stage;
    private int sceneStart = -1, seed;
    private bool landed, returned, cut, finished, singleFinisher;
    private Map castMap;
    private Pawn victim;
    private ThingWithComps weapon;
    private IntVec3 origin = IntVec3.Invalid, landing = IntVec3.Invalid, center = IntVec3.Invalid, returnCell = IntVec3.Invalid;
    private Rot4 originalFacing;
    private float aim, damageFactor;
    private VfxEmitterHandle visual;
    private int snapshot;

    internal CompProperties_AbilityMingyuanTimeBurn Props => job.ability.CompOfType<CompAbilityEffect_MingyuanTimeBurn>().Props;
    private int Now => Find.TickManager.TicksGame;
    private int Elapsed => Now - sceneStart;
    private float Frame => Mathf.Max(0f, VisualClock.TicksSince(sceneStart));

    public override void Notify_Starting()
    {
        base.Notify_Starting();
        singleFinisher = true;
        castMap = pawn.Map;
        origin = returnCell = pawn.Position;
        victim = job.targetA.Pawn;
        center = victim?.Position ?? origin;
        weapon = pawn.equipment?.Primary;
        originalFacing = pawn.Rotation;
        seed = Rand.Range(1, 1000000);
        sceneStart = Now;
        damageFactor = MingyuanUtility.GetSelfBurnSkillDamageFactor(pawn) * MingyuanUtility.GetOverburnDamageFactor(pawn);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        AddFinishAction(_ => Finish());
        Toil sequence = ToilMaker.MakeToil("MingyuanTimeBurn");
        sequence.defaultCompleteMode = ToilCompleteMode.Never;
        sequence.handlingFacing = true;
        sequence.initAction = () =>
        {
            pawn.pather.StopDead();
            if (stage != Stage.Charging) return;
            if (!job.verbToUse.TryStartCastOn(job.targetA, job.targetB, canHitNonTargetPawns: false))
                EndJobWith(JobCondition.Incompletable);
        };
        sequence.tickAction = TickSequence;
        yield return sequence;
    }

    public override string GetReport() => stage switch
    {
        Stage.Charging => "持剑蓄势。",
        Stage.Dashing => "突进至敌人身前。",
        Stage.FinisherPreparation or Stage.Finisher => "斩断时间沙漏。",
        Stage.Rewinding => "回溯至施法前的位置。",
        _ => "燃烧时间。"
    };

    internal void Release(Pawn target)
    {
        if (stage != Stage.Charging || !MingyuanTimeBurnUtility.TryLanding(pawn, origin, target.Position, out landing)) return;
        singleFinisher = true;
        victim = target;
        center = target.Position;
        sceneStart = Now - Props.chargeTicks;
        aim = (center - origin).AngleFlat;
        stage = Stage.Dashing;
        // The attack center becomes independent of the selected pawn after arrival.
        job.targetA = new LocalTargetInfo(center);
        Props.effectSoundDef?.PlayOneShot(new TargetInfo(origin, castMap));
    }

    private void TickSequence()
    {
        if (finished) return;
        if (!singleFinisher)
        {
            if (stage != Stage.Charging)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }
            singleFinisher = true;
        }
        if (pawn is not { Spawned: true, Dead: false, Downed: false } || pawn.Map != castMap
            || MingyuanPowerBalance.Sealed || pawn.stances.stunner.Stunned
            || pawn.equipment?.Primary != weapon || !MingyuanTimeBurnUtility.HasSword(pawn)
            || pawn.Position != (returned ? returnCell : landed ? landing : origin))
        {
            EndJobWith(JobCondition.Incompletable);
            return;
        }
        pawn.pather.StopDead();
        if (stage == Stage.Charging)
        {
            if (!MingyuanTimeBurnUtility.IsTarget(victim, pawn, castMap)
                || pawn.stances.curStance is not Stance_Warmup warmup || warmup.verb != job.verbToUse)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }
            sceneStart = Now - (Props.chargeTicks - warmup.ticksLeft);
            center = victim.Position;
            aim = (center - origin).AngleFlat;
        }
        else
        {
            int tick = Elapsed;
            if (!landed)
            {
                // Track ordinary movement during the dash, then freeze the area on arrival.
                if (MingyuanTimeBurnUtility.IsTarget(victim, pawn, castMap)
                    && origin.InHorDistOf(victim.Position, job.verbToUse.EffectiveRange)
                    && MingyuanTimeBurnUtility.TryLanding(pawn, origin, victim.Position, out IntVec3 next))
                {
                    center = victim.Position;
                    landing = next;
                }
                if (!MingyuanTimeBurnUtility.LegalCell(pawn, landing, castMap)
                    || !GenSight.LineOfSight(origin, landing, castMap, skipFirstCell: true, validator: c => c.Standable(castMap)))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                if (tick >= Props.PrepareAt)
                {
                    MoveTo(landing);
                    landed = true;
                    aim = (center - landing).AngleFlat;
                }
            }
            if (landed && !cut && tick >= Props.CutAt)
            {
                cut = true;
                Props.finisherSoundDef?.PlayOneShot(new TargetInfo(center, castMap));
                HitFinisher();
                if (finished || ended) return;
            }
            stage = tick < Props.PrepareAt ? Stage.Dashing
                : tick < Props.FinisherAt ? Stage.FinisherPreparation : tick < Props.RewindAt ? Stage.Finisher : Stage.Rewinding;
            if (tick >= Props.RewindAt && !returned)
            {
                if (tick == Props.RewindAt || !MingyuanTimeBurnUtility.LegalCell(pawn, returnCell, castMap))
                    returnCell = FindReturnCell();
                if (tick >= Props.RewindAt + Props.rewindTicks / 2)
                {
                    if (returnCell.IsValid) { MoveTo(returnCell); returned = true; }
                }
            }
            if (tick >= Props.EndAt)
            {
                stage = Stage.Completed;
                EndJobWith(JobCondition.Succeeded);
                return;
            }
        }
        pawn.Rotation = stage == Stage.Rewinding && Frame >= Props.RewindAt + Props.rewindTicks * .65f
            ? originalFacing : Rot4.FromAngleFlat(aim);
        PushVisual();
    }

    private void HitFinisher()
    {
        List<Pawn> candidates = CombatTargetSnapshot.Rent(System.Array.Empty<Pawn>());
        try
        {
            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(center, castMap, Props.radius, true))
                if (thing is Pawn target && MingyuanTimeBurnUtility.IsTarget(target, pawn, castMap)) candidates.Add(target);
            foreach (Pawn target in candidates)
            {
                if (ended || pawn.Dead || !pawn.Spawned) break;
                if (!MingyuanTimeBurnUtility.IsTarget(target, pawn, castMap)
                    || !target.Position.InHorDistOf(center, Props.radius)
                    || !GenSight.LineOfSight(center, target.Position, castMap, skipFirstCell: true)) continue;
                DamageInfo hit = new(DamageDefOf.Cut, Props.directDamage * damageFactor, Props.armorPenetration, aim, pawn,
                    weapon: weapon.def, intendedTarget: victim);
                DamageWorker.DamageResult result = MingyuanUtility.ApplyDamageWithoutLifeBurn(target, hit);
                if (result is not { deflected: false, totalDamageDealt: > 0f } || !MingyuanTimeBurnUtility.CanAge(target)) continue;
                Current.Game.GetComponent<GameComponent_MingyuanTimeBurn>().Register(target, pawn, playStartMote: false);
                target.health.hediffSet.GetFirstHediffOfDef(MingyuanUtility.TimeBurnFrozenDef)
                    ?.TryGetComp<HediffComp_MingyuanTimeBurnVisual>()?.Cut(Now, seed, target.Position == center);
                if (pawn.Dead || ended) break;
            }
        }
        finally { CombatTargetSnapshot.Return(candidates); }
    }

    private IntVec3 FindReturnCell()
    {
        if (MingyuanTimeBurnUtility.LegalCell(pawn, origin, castMap)) return origin;
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(origin, 12f, true))
            if (MingyuanTimeBurnUtility.LegalCell(pawn, cell, castMap)) return cell;
        IntVec3 best = IntVec3.Invalid;
        int distance = int.MaxValue;
        foreach (IntVec3 cell in castMap.AllCells)
        {
            int d = cell.DistanceToSquared(origin);
            if (d >= distance || !MingyuanTimeBurnUtility.LegalCell(pawn, cell, castMap)) continue;
            best = cell;
            distance = d;
        }
        return best;
    }

    private void MoveTo(IntVec3 cell)
    {
        pawn.Position = cell;
        pawn.Notify_Teleported(endCurrentJob: false);
    }

    public override Vector3 ForcedBodyOffset
    {
        get
        {
            if (finished || !origin.IsValid) return Vector3.zero;
            if (stage == Stage.Dashing)
            {
                Vector3 draw = MingyuanTimeBurnGeometry.DashPosition(Props, origin.ToVector3Shifted(),
                    landing.ToVector3Shifted(), Frame, aim);
                return (draw - pawn.Position.ToVector3Shifted()).Yto0();
            }
            if (stage == Stage.Rewinding)
            {
                float progress = MingyuanTimeBurnGeometry.RewindProgress((Frame - Props.RewindAt) / Props.rewindTicks);
                Vector3 draw = Vector3.Lerp(landing.ToVector3Shifted(), returnCell.ToVector3Shifted(), progress);
                return (draw - pawn.Position.ToVector3Shifted()).Yto0();
            }
            return MingyuanTimeBurnGeometry.BodyOffset(Props, Frame, aim);
        }
    }

    public bool TryGetBladePose(out BladePose pose)
    {
        pose = default;
        if (finished || weapon == null || !origin.IsValid) return false;
        pose = MingyuanTimeBurnGeometry.BladePose(Props, Frame, aim);
        if (visual.Host?.TryGetEmitter(visual, out MingyuanTimeBurnEmitter emitter) == true)
            emitter.PushBlade(pawn.DrawPos, pose);
        return true;
    }

    private void PushVisual()
    {
        var host = castMap.GetComponent<MapComponent_VfxEmitterHost>();
        if (visual.Host != host || !host.TryGetEmitter(visual, out MingyuanTimeBurnEmitter emitter))
        {
            visual.Host?.Destroy(visual);
            visual = host.Spawn(Props.vfx.scene, VfxAnchor.Follow(pawn));
            if (!host.TryGetEmitter(visual, out emitter)) return;
            snapshot = 0;
        }
        host.Maintain(visual);
        if (snapshot == 0 && castMap == Find.CurrentMap && !pawn.IsHiddenFromPlayer()
            && Find.CameraDriver.CurrentViewRect.ExpandedBy(3).Contains(pawn.Position))
        {
            snapshot = GameComponent_MxVfxCaptures.Request(pawn, pawn.Rotation);
            int returningSnapshot = snapshot > 0 ? GameComponent_MxVfxCaptures.Request(pawn, originalFacing) : 0;
            emitter.TakeSnapshots(snapshot, returningSnapshot);
        }
        emitter.Push(Props, sceneStart, seed, origin.ToVector3Shifted(),
            (landing.IsValid ? landing : origin).ToVector3Shifted(), center.ToVector3Shifted(),
            (returnCell.IsValid ? returnCell : origin).ToVector3Shifted(), aim,
            stage == Stage.Charging ? Mathf.Clamp(Elapsed, 0, Props.chargeTicks) : -1);
    }

    private void Finish()
    {
        if (finished) return;
        finished = true;
        if (stage != Stage.Completed) stage = Stage.Interrupted;
        if (pawn.Spawned && !pawn.Dead && pawn.Map == castMap)
        {
            if (landed && !returned)
            {
                IntVec3 cell = FindReturnCell();
                if (cell.IsValid) MoveTo(cell);
            }
            pawn.Rotation = originalFacing;
            if (pawn.stances.curStance is Stance_Warmup warmup && warmup.verb == job.verbToUse)
                pawn.stances.CancelBusyStanceSoft();
        }
        visual.Host?.Destroy(visual);
        visual = default;
        snapshot = 0;
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref stage, "timeBurnStage");
        Scribe_Values.Look(ref sceneStart, "timeBurnStart", -1);
        Scribe_Values.Look(ref seed, "timeBurnSeed");
        Scribe_Values.Look(ref singleFinisher, "timeBurnSingleFinisher");
        Scribe_Values.Look(ref landed, "timeBurnLanded");
        Scribe_Values.Look(ref returned, "timeBurnReturned");
        Scribe_Values.Look(ref cut, "timeBurnCut");
        Scribe_Values.Look(ref origin, "timeBurnOrigin", IntVec3.Invalid);
        Scribe_Values.Look(ref landing, "timeBurnLanding", IntVec3.Invalid);
        Scribe_Values.Look(ref center, "timeBurnCenter", IntVec3.Invalid);
        Scribe_Values.Look(ref returnCell, "timeBurnReturn", IntVec3.Invalid);
        Scribe_Values.Look(ref originalFacing, "timeBurnFacing");
        Scribe_Values.Look(ref aim, "timeBurnAim");
        Scribe_Values.Look(ref damageFactor, "timeBurnDamageFactor", 1f);
        Scribe_References.Look(ref castMap, "timeBurnMap");
        Scribe_References.Look(ref victim, "timeBurnVictim");
        Scribe_References.Look(ref weapon, "timeBurnWeapon");
        base.ExposeData();
        if (Scribe.mode == LoadSaveMode.PostLoadInit && (singleFinisher || stage == Stage.Charging))
            LongEventHandler.ExecuteWhenFinished(() => { if (pawn?.jobs?.curDriver == this && pawn.Spawned) PushVisual(); });
    }
}
