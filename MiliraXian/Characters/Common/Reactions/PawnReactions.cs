using System.Collections.Generic;
using MiliraXian.Characters.Neiyu;
using MiliraXian.Characters.Zhaoli;
using UnityEngine;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using static MiliraXian.Characters.Common.Reactions.ReactionFace;

namespace MiliraXian.Characters.Common.Reactions;

// 编号与单图文件名一致，也用于保存每个角色的显示间隔。
internal enum ReactionFace
{
    None,
    Bored = 1,
    Yawn = 2,
    Asleep = 3,
    Drowsy = 4,
    Craving = 5,
    Delicious = 6,
    Disgust = 7,
    Curious = 8,
    Insight = 9,
    Smile = 10,
    Laugh = 11,
    Wink = 12,
    Blush = 13,
    HeartEyes = 14,
    Kiss = 15,
    Pleading = 16,
    Nuzzle = 17,
    HappyTears = 18,
    Doubt = 19,
    Awkward = 20,
    Innocent = 21,
    Giggle = 22,
    Pout = 23,
    Angry = 24,
    StunnedSilent = 25,
    HurtFeelings = 26,
    Sob = 27,
    Alert = 28,
    Focus = 29,
    Shield = 30,
    Dodge = 31,
    Dizzy = 32,
    Exhausted = 33,
    Startled = 34,
    Relief = 35,
    Victory = 36,
    Ouch = 37,
}

internal abstract partial class PawnReactions
{
    // 只从人物已有的状态读取。普通角色和没有相应状态的旧档不会因此新建组件。
    internal static PawnReactions For(Pawn pawn) =>
        (PawnReactions)NeiyuReactions.Get(pawn) ?? ZhaoliReactions.Get(pawn);

    protected abstract Pawn Pawn { get; }
    protected abstract Texture2D[] Faces { get; }
    protected virtual bool InCombat => false;
    protected abstract bool Dormant { get; }
    protected virtual bool SelfLocked => false;
    protected virtual bool HoldCelebration => false;
    protected static int Now => Find.TickManager?.TicksGame ?? 0;
    private int Day => GenLocalDate.Year(Pawn) * GenDate.DaysPerYear + GenLocalDate.DayOfYear(Pawn);
    private int dailyUntil, combatUntil, quietUntil;
    protected ReactionFace lastDaily;
    private Dictionary<ReactionFace, int> readyAt = new();
    private int localDay = -1, nuzzles;
    protected HashSet<int> familiar = new();
    private HashSet<ThingDef> tried = new();
    private HashSet<int> missing = new();
    private HashSet<long> today = new();
    private Dictionary<int, int> doubtUntil = new();

    internal void ExposeData(string prefix)
    {
        Scribe_Collections.Look(ref familiar, prefix + "KnownFaces", LookMode.Value);
        Scribe_Collections.Look(ref tried, prefix + "TriedActivities", LookMode.Def);
        Scribe_Collections.Look(ref missing, prefix + "MissingFriends", LookMode.Value);
        Scribe_Values.Look(ref dailyUntil, prefix + "DailyUntil");
        Scribe_Values.Look(ref combatUntil, prefix + "BattleUntil");
        Scribe_Values.Look(ref quietUntil, prefix + "QuietUntil");
        Scribe_Values.Look(ref lastDaily, prefix + "LastDaily");
        Scribe_Values.Look(ref lastDailyJob, prefix + "LastDailyJob", -1);
        Scribe_Values.Look(ref napJob, prefix + "NapJob", -1);
        Scribe_Values.Look(ref asleepAt, prefix + "AsleepAt", -1);
        Scribe_Values.Look(ref sleepShown, prefix + "SleepShown");
        Scribe_Values.Look(ref boredAt, prefix + "BoredAt");
        Scribe_Values.Look(ref hungryAt, prefix + "HungryAt");
        Scribe_Values.Look(ref localDay, prefix + "ReactionDay", -1);
        Scribe_Values.Look(ref nuzzles, prefix + "Nuzzles");
        Scribe_Collections.Look(ref today, prefix + "ShownToday", LookMode.Value);
        Scribe_Collections.Look(ref readyAt, prefix + "ReactionReady", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref doubtUntil, prefix + "DoubtUntil", LookMode.Value, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            today ??= new();
            readyAt ??= new();
            doubtUntil ??= new();
            familiar ??= new();
            tried ??= new();
            missing ??= new();
        }
    }

    private enum Group { Daily, Change, Combat, Urgent }
    internal enum Scene { Normal, Battle, Standby, Illness, Idle, Treatment }
    private Scene scene;
    private static Group GroupFor(ReactionFace face, Scene use) => use switch
    {
        Scene.Idle => Group.Daily,
        Scene.Treatment => Group.Change,
        Scene.Battle when Category(face) == Group.Daily => Group.Combat,
        _ => Category(face)
    };
    private static Group Category(ReactionFace face) => face switch
    {
        Dizzy or Ouch or Sob or Startled or Exhausted or Relief or Angry or HurtFeelings => Group.Urgent,
        Focus or Shield or Dodge or ReactionFace.Alert or Victory or Wink => Group.Combat,
        Insight or HeartEyes or HappyTears or Awkward or StunnedSilent => Group.Change,
        _ => Group.Daily
    };

    protected virtual int Priority(ReactionFace face) => face switch
    {
        None => 0, Dizzy => 12, Ouch => 11, Sob => 10, Startled => 9, Exhausted => 8,
        Relief or Angry or HurtFeelings => 7, Focus => 6, Dodge => 5, Shield => 4,
        _ => (int)Category(face) + 1
    };

    protected virtual int Interval(ReactionFace face) => face switch
    {
        Bored or Yawn => 7500, Craving or Disgust or Pout or Pleading => 2500,
        Asleep or Drowsy or Laugh or Giggle or Kiss or Blush or Nuzzle => 6000,
        Curious or Wink or Doubt or Awkward => 1800, ReactionFace.Alert or StunnedSilent or Victory => 600,
        Angry or Startled or Relief or Exhausted => 900, HeartEyes => 2500,
        Focus or Shield => 300, Dodge => 240, Ouch => 150, _ => 0
    };

    protected virtual bool OnceADay(ReactionFace face, int other) =>
        face is Smile or Innocent or Laugh or Blush or Kiss or Giggle;

    private static long DailyKey(ReactionFace face, int other) => ((long)other << 8) | (byte)face;

    private static bool BattleFace(ReactionFace face, Scene use) => use == Scene.Battle || GroupFor(face, use) == Group.Combat
        || face is Dizzy or Ouch or Exhausted or Startled;

    protected bool InDanger => Fighting || Pawn.CurJobDef == JobDefOf.Rescue
        || Pawn.CurJobDef == JobDefOf.TendPatient || Pawn.CurJobDef == JobDefOf.BeatFire;

    protected bool Stunned => Pawn.stances?.stunner?.Stunned == true && !SelfLocked;

    private string StateBlock(ReactionFace face, Scene use)
    {
        Pawn p = Pawn;
        if (!p.Spawned || p.Map != Find.CurrentMap || !WorldRendererUtility.DrawingMap) return "不在当前地图";
        if (p.Faction != Faction.OfPlayer) return "不属于玩家派系";
        if (p.Dead || p.Downed || !p.health.capacities.CanBeAwake || Dormant)
            return "倒地、失去意识或休眠";
        if (!p.Awake())
            return face == Asleep && !InDanger && !p.Drafted && IsSleepJob(p.CurJob)
                ? null : "正在睡觉";
        if (face == Victory && !CanCelebrate) return "战斗中有人伤亡或仍需救援";
        if (face == Asleep) return "小睡已结束";
        if (use == Scene.Idle && !IdleSleep(p.CurJobDef)) return "已取消小睡";
        if (use == Scene.Standby && face == Bored && !p.Drafted) return "已结束站岗";
        if (Stunned) return face == Dizzy ? null : "正在眩晕";
        if (face == Dizzy && use != Scene.Illness) return "眩晕已结束";
        if (p.MentalStateDef == MentalStateDefOf.SocialFighting && face is not (Angry or Ouch)) return "正在社交斗殴";
        if ((quietUntil > Now || HoldCelebration) && face is Laugh or Wink or Kiss or Innocent or Giggle or StunnedSilent or Shield or Victory or Smile or Curious or Nuzzle)
            return "刚目睹友方伤亡";
        if (use != Scene.Treatment && (GroupFor(face, use) == Group.Daily || face is HeartEyes or HappyTears || use != Scene.Battle && face is (Awkward or Insight)))
        {
            if (p.Drafted && face != Insight && use != Scene.Standby) return "已征召";
            if (InDanger || p.InMentalState) return "正在交战、救援或精神失控";
        }
        return null;
    }

    private string IntervalBlock(ReactionFace face, int other)
    {
        if (face == Doubt && other > 0)
        {
            if (Now < doubtUntil.GetValueOrDefault(other)) return "半天内已回应过此人的轻慢";
            foreach (int id in doubtUntil.Keys)
                if (doubtUntil[id] <= Now) doubtUntil.Remove(id);
        }
        if (face == HurtFeelings && other == 0) return null;
        if (Now < readyAt.GetValueOrDefault(face)) return "这张表情还在冷却";
        if (face != Nuzzle && !OnceADay(face, other)) return null;
        int day = Day;
        if (localDay != day)
        {
            today.Clear();
            nuzzles = 0;
            localDay = day;
        }
        return face == Nuzzle && nuzzles >= 2 || OnceADay(face, other) && today.Contains(DailyKey(face, other))
            ? "今天已达到显示次数" : null;
    }

    // 同一帧先选出最重要的结果，只有真正画到屏幕上才开始计时。
    private ReactionFace current;
    private int partner, interactionUntil, lastFrameTick;
    private float remaining;
    private bool displayed, preview;
    private Map displayMap;

    // 遇到短暂的显示冲突只保留一个结果。离图、过期或情境改变时丢弃。
    private readonly record struct Pending(ReactionFace Face, int Other, Scene Use, int Until, int Job, bool Follow, Pawn Patient);
    private Pending pending;
    private int retryAt;

    internal void Offer(ReactionFace face, int other = 0, bool followUp = false, int percent = 100,
        Scene use = Scene.Normal, int wait = 0, int job = -1, Pawn patient = null)
    {
        if (Current.ProgramState != ProgramState.Playing || !Pawn.Spawned || Pawn.Faction != Faction.OfPlayer) return;
        if (percent < 100 && !Rand.ChanceSeeded(percent / 100f, Gen.HashCombineInt(
                Gen.HashCombineInt(Pawn.thingIDNumber, Now), other)))
        {
            RecordDecision(face, "本次概率未命中");
            return;
        }
        Present(new Pending(face, other, use, Now + wait, job, followUp, patient));
    }

    private void Retry()
    {
        if (pending.Face == None || Now < retryAt) return;
        var next = pending;
        pending = default;
        if (Now > next.Until || next.Job >= 0 && Pawn.CurJob?.loadID != next.Job)
        {
            RecordDecision(next.Face, "等待过久或相关活动已结束");
            return;
        }
        Present(next);
    }

    private void Present(Pending item)
    {
        var (face, other, use, until, _, follow, patient) = item;
        if (patient != null && (patient.Dead || !patient.Spawned || patient.Map != Pawn.Map || Critical(patient)))
        {
            RecordDecision(face, "患者已离开或仍有生命危险");
            return;
        }
        string block = StateBlock(face, use);
        bool waitingForLanding = face == StunnedSilent && use == Scene.Battle && Stunned && Pawn.Spawned && Pawn.Map == Find.CurrentMap && !Pawn.Downed;
        if (waitingForLanding) block = null;
        block ??= IntervalBlock(face, other);
        if (block != null)
        {
            RecordDecision(face, block);
            return;
        }
        if (waitingForLanding) block = "等待动作结束";
        else if (!preview && displayMap == Pawn.Map && StateBlock(current, scene) == null
            && (Priority(current) > Priority(face) || Priority(current) == Priority(face)
                && (!follow || until > Now && (!displayed || remaining > 65f))))
            block = "保留已出现的同级或更重要表情";
        else if (!follow && GroupFor(face, use) == Group.Daily && Now < dailyUntil) block = "日常表情间隔";
        else if (!follow && GroupFor(face, use) == Group.Combat && Now < combatUntil) block = "战斗表情间隔";
        if (block != null)
        {
            if (until > Now && (pending.Face == None || Priority(face) >= Priority(pending.Face)))
            {
                pending = item;
                retryAt = Now + 10;
            }
            RecordDecision(face, block);
            return;
        }
        if (pending.Face == face || Priority(face) > Priority(pending.Face)) pending = default;
        if (preview && displayMap != null && !displayed) PreviewResult("已让位给实际事件");
        RecordDecision(face, "等待地图绘制");
        scene = use;
        StartBubble(face, other, false);
    }

    private void StartBubble(ReactionFace face, int other, bool isPreview)
    {
        current = face;
        partner = other;
        displayed = false;
        preview = isPreview;
        remaining = isPreview ? 180 : BattleFace(face, scene) ? 72 : 120;
        lastFrameTick = Now;
        displayMap = Pawn.Map;
        displayMap.GetComponent<MapComponent_ReactionBubbles>().ShowReaction(this);
    }

    private void BeginInterval()
    {
        displayed = true;
        if (preview) return;
        if (Prefs.DevMode) lastShown = (current, Now);
        RecordDecision(current, "已绘制");
        if (current == Curious)
        {
            if (partner > 0) familiar.Add(partner);
            else if (partner == 0 && activity != null) tried.Add(activity);
        }
        if (GroupFor(current, scene) == Group.Daily)
        {
            lastDaily = current;
            lastDailyJob = Pawn.CurJob?.loadID ?? -1;
            dailyUntil = Now + 300;
        }
        if (BattleFace(current, scene)) combatUntil = Now + 60;
        if (OnceADay(current, partner)) today.Add(DailyKey(current, partner));
        if (current == Doubt && partner > 0) doubtUntil[partner] = Now + 30000;
        if (current == Nuzzle) nuzzles++;
        if (current == HurtFeelings && partner != 0) readyAt[current] = Now + 30000;
        if (Interval(current) > 0) readyAt[current] = Now + Interval(current);
    }
}
