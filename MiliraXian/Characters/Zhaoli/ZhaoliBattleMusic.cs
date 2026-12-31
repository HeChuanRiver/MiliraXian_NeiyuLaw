using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraXian.Characters.Zhaoli
{
    public partial class HediffComp_ZhaoliRaidState
    {
        // 主动挑战给已入图的昭离添加状态。剧情袭击、替身复生和读档则带着状态入图。
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            if (Pawn.Spawned) TrackBattleMusic();
        }

        public override void Notify_Spawned()
        {
            base.Notify_Spawned();
            TrackBattleMusic();
        }

        private void TrackBattleMusic()
        {
            Current.Game.GetComponent<GameComponent_ZhaoliScenario>().TrackRaidForMusic(this);
        }

        public override void CompPostPostRemoved()
        {
            Current.Game.GetComponent<GameComponent_ZhaoliScenario>().ForgetRaidForMusic(this);
            base.CompPostPostRemoved();
        }
    }

    public partial class GameComponent_ZhaoliScenario
    {
        private readonly List<HediffComp_ZhaoliRaidState> musicRaids = new();
        private SongDef phaseSong;
        private HediffComp_ZhaoliRaidState phaseRaid;
        private HediffComp_ZhaoliRaidState requestedRaid;
        private SongDef requestedPhase, requestedSong;
        internal SongDef RaidSong => requestedSong == null ? phaseSong : null;

        internal void NotifySongRequested(SongDef song)
        {
            if (phaseRaid == null) return;
            requestedRaid = phaseRaid;
            requestedPhase = phaseSong;
            requestedSong = song;
        }

        internal void TrackRaidForMusic(HediffComp_ZhaoliRaidState raid)
        {
            if (!musicRaids.Contains(raid)) musicRaids.Add(raid);
        }

        internal void ForgetRaidForMusic(HediffComp_ZhaoliRaidState raid) => musicRaids.Remove(raid);

        public override void GameComponentUpdate()
        {
            if ((musicRaids.Count == 0 && phaseSong == null && requestedSong == null) || Current.ProgramState != ProgramState.Playing) return;

            MusicManagerPlay manager = Find.MusicManagerPlay;
            Map map = manager.disabled || WorldRendererUtility.WorldSelected ? null : Find.CurrentMap;
            SongDef song = null;
            HediffComp_ZhaoliRaidState selected = null;
            for (int i = musicRaids.Count - 1; i >= 0; i--)
            {
                HediffComp_ZhaoliRaidState raid = musicRaids[i];
                if (raid.Pawn.Dead || raid.BattleMap == null)
                {
                    musicRaids.RemoveAt(i);
                    continue;
                }
                if (map == null || !raid.IsFightingOn(map)) continue;

                // 同图有多场挑战时，优先播放已进入三、四阶段的曲目。
                if (selected == null || (selected.SubstituteDeathsUsed < 2 && raid.SubstituteDeathsUsed >= 2))
                    selected = raid;
            }

            if (selected != null)
                song = selected.SubstituteDeathsUsed >= 2 ? MXZL_ZhaoliDefOf.MXZL_LiDuan : MXZL_ZhaoliDefOf.MXZL_XuanSi;
            if (song != null && song.clip == null)
            {
                Log.ErrorOnce($"[昭离配乐] 找不到《{song.label}》的音频 {song.clipPath}。", song.GetHashCode());
                song = null;
            }

            phaseRaid = selected;
            // 暂时查看世界地图不结束点播。回到原战斗时，仍由第三阶段或曲终接回自动选曲。
            if (requestedSong != null && manager.IsPlaying && manager.CurrentSong == requestedSong
                && musicRaids.Contains(requestedRaid) && requestedRaid.BattleMap is { } home && requestedRaid.IsFightingOn(home)
                && (song == null || (selected == requestedRaid && song == requestedPhase)))
            {
                phaseSong = song;
                return;
            }
            if (song == phaseSong && requestedSong == null) return;

            phaseSong = song;
            requestedSong = requestedPhase = null;
            requestedRaid = null;
            // 玩家已经点了目标曲目时，保留当前进度，下一轮再由战斗序列接管。
            if (song != null && manager.MusicSequenceWorker == null && manager.IsPlaying && manager.CurrentSong == song)
            {
                NotifySongRequested(song);
                return;
            }

            if (Prefs.DevMode)
                Log.Message($"[昭离配乐] 目标曲目 {song?.defName ?? "无"}，当前曲目 {manager.CurrentSong?.defName ?? "无"}，播放状态 {manager.State}。");
            if (song == null)
            {
                // 原版在淡出期间不检查序列条件。离图或战斗结束时也要撤销排队中的战斗曲。
                if (manager.MusicSequenceWorker is ZhaoliBattleSequence)
                {
                    if (manager.disabled) manager.Stop();
                    else manager.ForceFadeoutAndSilenceFor(1f);
                }
            }
            else if (manager.MusicSequenceWorker is not ZhaoliBattleSequence)
            {
                manager.CheckTransitions();
            }
        }
    }

    // 1.7 的 MusicUpdate 每帧将点播曲恢复到普通播放状态，导致淡出无法完成。
    // 仅在原版已选中昭离序列并开始淡出旧曲时，解除上一首的点播标记。
    [HarmonyPatch(typeof(MusicManagerPlay), "StartSequence")]
    internal static class Patch_MusicManagerPlay_ZhaoliSequence
    {
        private static void Postfix(MusicManagerPlay __instance, ref bool ___songWasForced)
        {
            if (!___songWasForced || __instance.MusicSequenceWorker is not ZhaoliBattleSequence
                || __instance.State != MusicManagerPlay.MusicManagerState.Fadeout) return;

            ___songWasForced = false;
            if (Prefs.DevMode) Log.Message("[昭离配乐] 已解除旧曲点播状态，开始淡出。");
        }
    }

    // 原版点歌和 Music Manager 的点播、历史回放都使用 forced。
    [HarmonyPatch(typeof(MusicManagerPlay), "PlaySong")]
    internal static class Patch_MusicManagerPlay_ZhaoliSong
    {
        private static bool IsBattleSong(SongDef song) => song != null
            && (song == MXZL_ZhaoliDefOf.MXZL_XuanSi || song == MXZL_ZhaoliDefOf.MXZL_LiDuan);

        [HarmonyPriority(Priority.First)]
        private static bool Prefix(MusicManagerPlay __instance, SongDef song, bool forced)
        {
            if (forced)
            {
                // 先退出旧序列，防止它在下一帧切回战斗曲，或在战斗结束时停止点播。
                if (__instance.MusicSequenceWorker is ZhaoliBattleSequence) __instance.Stop();
                return true;
            }

            // 原版没有候选曲时会从整个曲库抽取，绕过 playOnMap。
            if (!IsBattleSong(song)) return true;
            if (__instance.MusicSequenceWorker is ZhaoliBattleSequence sequence && sequence.SelectSong() == song)
                return true;
            __instance.ScheduleNewSong();
            return false;
        }

        private static void Postfix(SongDef song, bool forced, bool __runOriginal)
        {
            if (!__runOriginal) return;
            if (forced) Current.Game?.GetComponent<GameComponent_ZhaoliScenario>()?.NotifySongRequested(song);
            if (Prefs.DevMode && IsBattleSong(song))
                Log.Message($"[昭离配乐] 已开始播放《{song.label}》。");
        }
    }

    public sealed class ZhaoliBattleTransition : MusicTransition
    {
        public override bool IsTransitionSatisfied() =>
            Current.Game.GetComponent<GameComponent_ZhaoliScenario>().RaidSong != null;
    }

    public sealed class ZhaoliBattleSequence : MusicSequenceWorker
    {
        private readonly GameComponent_ZhaoliScenario scenario = Current.Game.GetComponent<GameComponent_ZhaoliScenario>();

        public override bool ShouldEnd() => scenario.RaidSong == null;

        public override bool ShouldTransition() =>
            scenario.RaidSong != null && scenario.RaidSong != musicManager.CurrentSong;

        public override SongDef SelectSong() => scenario.RaidSong;
    }
}
