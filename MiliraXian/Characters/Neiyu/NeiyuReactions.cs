using System.Collections.Generic;
using MiliraXian.Characters.Neiyu.Cultivation;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using static MiliraXian.Characters.Neiyu.NeiyuReaction;

namespace MiliraXian.Characters.Neiyu;

// 编号与单图文件名一致，也用于保存每位霓羽的显示间隔。
internal enum NeiyuReaction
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

internal sealed partial class NeiyuReactions(Hediff_NeiyuCultivation owner)
{
    private Pawn Pawn => owner.pawn;
    private static int Now => Hediff_NeiyuCultivation.Now;
    private int Day => GenLocalDate.Year(Pawn) * GenDate.DaysPerYear + GenLocalDate.DayOfYear(Pawn);
    private int dailyUntil, combatUntil, quietUntil;
    private NeiyuReaction lastDaily;
    private Dictionary<NeiyuReaction, int> readyAt = new();
    private int localDay = -1, nuzzles;
    private HashSet<int> familiar = new();
    private HashSet<ThingDef> tried = new();
    private HashSet<int> missing = new();
    private HashSet<long> today = new();
    private Dictionary<int, int> doubtUntil = new();

    internal void ExposeData()
    {
        Scribe_Collections.Look(ref familiar, "nyKnownFaces", LookMode.Value);
        Scribe_Collections.Look(ref tried, "nyTriedActivities", LookMode.Def);
        Scribe_Collections.Look(ref missing, "nyMissingFriends", LookMode.Value);
        Scribe_Values.Look(ref dailyUntil, "nyDailyUntil");
        Scribe_Values.Look(ref combatUntil, "nyBattleUntil");
        Scribe_Values.Look(ref quietUntil, "nyQuietUntil");
        Scribe_Values.Look(ref lastDaily, "nyLastDaily");
        Scribe_Values.Look(ref lastDailyJob, "nyLastDailyJob", -1);
        Scribe_Values.Look(ref napJob, "nyNapJob", -1);
        Scribe_Values.Look(ref asleepAt, "nyAsleepAt", -1);
        Scribe_Values.Look(ref sleepShown, "nySleepShown");
        Scribe_Values.Look(ref boredAt, "nyBoredAt");
        Scribe_Values.Look(ref hungryAt, "nyHungryAt");
        Scribe_Values.Look(ref localDay, "nyReactionDay", -1);
        Scribe_Values.Look(ref nuzzles, "nyNuzzles");
        Scribe_Collections.Look(ref today, "nyShownToday", LookMode.Value);
        Scribe_Collections.Look(ref readyAt, "nyReactionReady", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref doubtUntil, "nyDoubtUntil", LookMode.Value, LookMode.Value);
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
    internal enum Scene { Normal, Battle, Standby, Illness, Idle }
    private Scene scene;
    private static Group GroupFor(NeiyuReaction face, Scene use) => use switch
    {
        Scene.Idle => Group.Daily,
        Scene.Battle when Category(face) == Group.Daily => Group.Combat,
        _ => Category(face)
    };
    private static Group Category(NeiyuReaction face) => face switch
    {
        Dizzy or Ouch or Sob or Startled or Exhausted or Relief or Angry or HurtFeelings => Group.Urgent,
        Focus or Shield or Dodge or NeiyuReaction.Alert or Victory or Wink => Group.Combat,
        Insight or HeartEyes or HappyTears or Awkward or StunnedSilent => Group.Change,
        _ => Group.Daily
    };

    private static int Priority(NeiyuReaction face) => face switch
    {
        None => 0, Dizzy => 12, Ouch => 11, Sob => 10, Startled => 9, Exhausted => 8,
        Relief or Angry or HurtFeelings => 7, Focus => 6, Dodge => 5, Shield => 4,
        _ => (int)Category(face) + 1
    };

    private static int Interval(NeiyuReaction face) => face switch
    {
        Bored or Yawn => 7500, Craving or Disgust or Pout or Pleading => 2500,
        Asleep or Drowsy or Laugh or Giggle or Kiss or Blush or Nuzzle => 6000,
        Curious or Wink or Doubt or Awkward => 1800, NeiyuReaction.Alert or StunnedSilent or Victory => 600,
        Angry or Startled or Relief or Exhausted => 900, HeartEyes => 2500,
        Focus or Shield => 300, Dodge => 240, Ouch => 150, _ => 0
    };

    private static bool OnceADay(NeiyuReaction face) =>
        face is Smile or Innocent or Laugh or Blush or Kiss or Giggle;

    private static long DailyKey(NeiyuReaction face, int other) => ((long)other << 8) | (byte)face;

    private static bool BattleFace(NeiyuReaction face, Scene use) => use == Scene.Battle || GroupFor(face, use) == Group.Combat
        || face is Dizzy or Ouch or Exhausted or Startled;

    private bool InDanger => owner.InCombat || Now < engagedUntil || Pawn.CurJobDef == JobDefOf.Rescue
        || Pawn.CurJobDef == JobDefOf.TendPatient || Pawn.CurJobDef == JobDefOf.BeatFire;

    private string StateBlock(NeiyuReaction face, Scene use)
    {
        Pawn p = Pawn;
        if (!p.Spawned || p.Map != Find.CurrentMap || !WorldRendererUtility.DrawingMap) return "不在当前地图";
        if (p.Faction != Faction.OfPlayer) return "不属于玩家派系";
        if (p.Dead || p.Downed || !p.health.capacities.CanBeAwake || NeiyuSoulRecoveryUtility.IsRecovering(p))
            return "倒地、失去意识或残魂休眠";
        if (!p.Awake())
            return face == Asleep && !InDanger && !p.Drafted && IsSleepJob(p.CurJob)
                ? null : "正在睡觉";
        if (face == Asleep) return "小睡已结束";
        if (use == Scene.Idle && p.CurJobDef != NeiyuTraitDefOf.MX_Neiyu_IdleSleep) return "已取消小睡";
        if (use == Scene.Standby && face == Bored && !p.Drafted) return "已结束站岗";
        if (p.stances?.stunner?.Stunned == true) return face == Dizzy ? null : "正在眩晕";
        if (face == Dizzy && use != Scene.Illness) return "眩晕已结束";
        if (p.MentalStateDef == MentalStateDefOf.SocialFighting && face is not (Angry or Ouch)) return "正在社交斗殴";
        if (quietUntil > Now && face is Laugh or Wink or Kiss or Innocent or Giggle or StunnedSilent or Shield or Victory or Smile or Curious or Nuzzle)
            return "刚目睹友方伤亡";
        if (GroupFor(face, use) == Group.Daily || face is HeartEyes or HappyTears || use != Scene.Battle && face is (Awkward or Insight))
        {
            if (p.Drafted && face != Insight && use != Scene.Standby) return "已征召";
            if (InDanger || p.InMentalState) return "正在交战、救援或精神失控";
        }
        return null;
    }

    private string IntervalBlock(NeiyuReaction face, int other)
    {
        if (face == Doubt && other > 0)
        {
            if (Now < doubtUntil.GetValueOrDefault(other)) return "半天内已回应过此人的轻慢";
            foreach (int id in doubtUntil.Keys)
                if (doubtUntil[id] <= Now) doubtUntil.Remove(id);
        }
        if (face == HurtFeelings && other == 0) return null;
        if (Now < readyAt.GetValueOrDefault(face)) return "这张表情还在冷却";
        if (face != Nuzzle && !OnceADay(face)) return null;
        int day = Day;
        if (localDay != day)
        {
            today.Clear();
            nuzzles = 0;
            localDay = day;
        }
        return face == Nuzzle && nuzzles >= 2 || OnceADay(face) && today.Contains(DailyKey(face, other))
            ? "今天已达到显示次数" : null;
    }

    // 同一帧先选出最重要的结果，只有真正画到屏幕上才开始计时。
    private NeiyuReaction current;
    private int partner, interactionUntil, lastFrameTick;
    private float remaining;
    private bool displayed, preview;
    private Map displayMap;

    // 遇到短暂的显示冲突只保留一个结果。离图、过期或情境改变时丢弃。
    private readonly record struct Pending(NeiyuReaction Face, int Other, Scene Use, int Until, int Job, bool Follow);
    private Pending pending;
    private int retryAt;

    internal void Offer(NeiyuReaction face, int other = 0, bool followUp = false, int percent = 100,
        Scene use = Scene.Normal, int wait = 0, int job = -1)
    {
        if (Current.ProgramState != ProgramState.Playing) return;
        if (percent < 100 && !Rand.ChanceSeeded(percent / 100f, Gen.HashCombineInt(
                Gen.HashCombineInt(Pawn.thingIDNumber, Now), other)))
        {
            RecordDecision(face, "本次概率未命中");
            return;
        }
        Present(new Pending(face, other, use, Now + wait, job, followUp));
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
        var (face, other, use, until, _, follow) = item;
        string block = StateBlock(face, use);
        bool waitingForLanding = face == StunnedSilent && use == Scene.Battle && Pawn.stances?.stunner?.Stunned == true;
        if (waitingForLanding && Pawn.Spawned && Pawn.Map == Find.CurrentMap && !Pawn.Downed) block = null;
        block ??= IntervalBlock(face, other);
        if (block != null)
        {
            RecordDecision(face, block);
            return;
        }
        if (waitingForLanding) block = "等待天坠落地";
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

    private void StartBubble(NeiyuReaction face, int other, bool isPreview)
    {
        current = face;
        partner = other;
        displayed = false;
        preview = isPreview;
        remaining = isPreview ? 180 : BattleFace(face, scene) ? 72 : 120;
        lastFrameTick = Now;
        displayMap = Pawn.Map;
        displayMap.GetComponent<NeiyuCombatMapComponent>().ShowReaction(this);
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
            else if (activity != null) tried.Add(activity);
        }
        if (GroupFor(current, scene) == Group.Daily)
        {
            lastDaily = current;
            lastDailyJob = Pawn.CurJob?.loadID ?? -1;
            dailyUntil = Now + 300;
        }
        if (BattleFace(current, scene)) combatUntil = Now + 60;
        if (OnceADay(current)) today.Add(DailyKey(current, partner));
        if (current == Doubt && partner > 0) doubtUntil[partner] = Now + 30000;
        if (current == Nuzzle) nuzzles++;
        if (current == HurtFeelings && partner != 0) readyAt[current] = Now + 30000;
        if (Interval(current) > 0) readyAt[current] = Now + Interval(current);
    }
}
