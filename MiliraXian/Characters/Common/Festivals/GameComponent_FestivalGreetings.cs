using System;
using System.Collections.Generic;
using Verse;

namespace MiliraXian.Characters.Common.Festivals;

public sealed class GameComponent_FestivalGreetings : GameComponent
{
    private HashSet<string> shown = new();
    private readonly Queue<(FestivalGreetingDef Def, string Key)> pending = new();
    private DateTime checkedDate;
    private long nextCheckMs;

    public GameComponent_FestivalGreetings(Game game) { }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref shown, "mxFestivalGreetingsShown", LookMode.Value);
        shown ??= new();
    }

    public override void GameComponentUpdate()
    {
        // 暂停时仍有帧更新。用单调时钟限频，系统时间调整后也能重新判断日期。
        long now = Environment.TickCount64;
        if (now < nextCheckMs || Current.ProgramState != ProgramState.Playing) return;

        DateTime today = FestivalDate.BeijingToday;
        if (today != checkedDate)
        {
            checkedDate = today;
            pending.Clear();
            var date = new FestivalDate(today);
            foreach (var def in DefDatabase<FestivalGreetingDef>.AllDefsListForReading)
            {
                if (!date.Matches(def)) continue;
                string key = FormattableString.Invariant($"{def.defName}/{today.Year}");
                if (!shown.Contains(key)) pending.Enqueue((def, key));
            }
        }

        nextCheckMs = now + (pending.Count == 0 ? 15000 : 1000);
        if (pending.Count == 0 || LongEventHandler.AnyEventNowOrWaiting ||
            MapGenerator.mapBeingGenerated != null || ScreenFader.IsFading()) return;

        WindowStack stack = Find.WindowStack;
        if (stack == null || stack.NonImmediateDialogWindowOpen || stack.AnyWindowAbsorbingAllInput) return;

        // 加入窗口栈不代表玩家已看到内容。首帧绘制前被移除的窗口仍可重试。
        stack.Add(new Dialog_FestivalGreeting(pending.Peek().Def, today, RecordShown));
    }

    private void RecordShown()
    {
        shown.Add(pending.Dequeue().Key);
    }
}
