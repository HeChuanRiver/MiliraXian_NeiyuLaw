using System;
using System.Collections.Generic;
using MiliraXian.Characters.Neiyu.Cultivation;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Neiyu;

internal sealed partial class NeiyuReactions
{
    private (NeiyuReaction face, int tick, string result) lastDecision, lastPreview;
    private (NeiyuReaction face, int tick) lastShown;

    internal void RecordDecision(NeiyuReaction face, string result)
    {
        if (!Prefs.DevMode) return;
        lastDecision = (face, Now, result);
    }

    private void PreviewResult(string result) => lastPreview = (current, Now, result);

    internal static Command_Action DebugCommand(Pawn pawn) => new()
    {
        defaultLabel = "DEV：表情气泡",
        defaultDesc = "查看霓羽最近的表情和被拦下的原因，或单独预览一张。预览不会触发事件，也不会消耗冷却。",
        icon = NeiyuReactionTextures.Faces[(int)NeiyuReaction.Wink],
        action = () =>
        {
            if (CultivationService.State(pawn) is { } state) state.Reactions.OpenMenu();
            else Messages.Message("霓羽缺少「修行之路」，无法记录表情。", pawn, MessageTypeDefOf.RejectInput, false);
        }
    };

    private void OpenMenu()
    {
        var options = new List<FloatMenuOption>
        {
            new("查看最近触发与显示记录", () => Find.WindowStack.Add(new Dialog_MessageBox(Report())))
        };
        foreach (var face in Enum.GetValues<NeiyuReaction>())
        {
            if (face == NeiyuReaction.None) continue;
            options.Add(new FloatMenuOption($"{(int)face:00}  {NameOf(face)}", () => Preview(face),
                NeiyuReactionTextures.Faces[(int)face], Color.white));
        }
        Find.WindowStack.Add(new FloatMenu(options));
    }

    private void Preview(NeiyuReaction face)
    {
        if (!Prefs.DevMode || !DebugSettings.ShowDevGizmos || !Pawn.Spawned || Pawn.Dead || Pawn.Map != Find.CurrentMap) return;
        if (displayMap != null && !preview)
        {
            Messages.Message("霓羽正在回应游戏事件。等气泡消失后再预览。", Pawn, MessageTypeDefOf.RejectInput, false);
            return;
        }
        StartBubble(face, 0, true);
        PreviewResult("等待地图绘制");
    }

    private string Report()
    {
        static string Describe((NeiyuReaction face, int tick, string result) entry) =>
            entry.face == NeiyuReaction.None ? "暂无" : $"{NameOf(entry.face)}　{entry.result}（{Now - entry.tick} 刻前）";
        string shown = lastShown.face == NeiyuReaction.None ? "暂无" : $"{NameOf(lastShown.face)}（{Now - lastShown.tick} 刻前）";
        string daily = StateBlock(NeiyuReaction.Smile, Scene.Normal) ?? "可响应日常事件";
        string waiting = pending.Face == NeiyuReaction.None ? "无" : NameOf(pending.Face);
        return $"{Pawn.LabelShortCap}　表情气泡\n\n最近判定　{Describe(lastDecision)}\n最近实际绘制　{shown}\n单图预览　{Describe(lastPreview)}"
            + $"\n等待显示　{waiting}\n\n当前状态　{daily}\n日常间隔剩余 {Math.Max(0, dailyUntil - Now)} 刻，战斗间隔剩余 {Math.Max(0, combatUntil - Now)} 刻。"
            + "\n只记录本次游戏中开启开发者模式后的判定。预览不计入正常触发。";
    }

    private static string NameOf(NeiyuReaction face) => face switch
    {
        NeiyuReaction.Bored => "无聊",
        NeiyuReaction.Yawn => "打哈欠",
        NeiyuReaction.Asleep => "睡香了",
        NeiyuReaction.Drowsy => "刚睡醒",
        NeiyuReaction.Craving => "嘴馋",
        NeiyuReaction.Delicious => "吃美了",
        NeiyuReaction.Disgust => "难吃",
        NeiyuReaction.Curious => "好奇",
        NeiyuReaction.Insight => "想到了",
        NeiyuReaction.Smile => "微笑",
        NeiyuReaction.Laugh => "大笑",
        NeiyuReaction.Wink => "调皮",
        NeiyuReaction.Blush => "害羞",
        NeiyuReaction.HeartEyes => "心动",
        NeiyuReaction.Kiss => "飞吻",
        NeiyuReaction.Pleading => "求求了",
        NeiyuReaction.Nuzzle => "贴贴",
        NeiyuReaction.HappyTears => "喜极而泣",
        NeiyuReaction.Doubt => "怀疑",
        NeiyuReaction.Awkward => "尴尬",
        NeiyuReaction.Innocent => "装无辜",
        NeiyuReaction.Giggle => "憋笑",
        NeiyuReaction.Pout => "鼓气",
        NeiyuReaction.Angry => "发火",
        NeiyuReaction.StunnedSilent => "傻眼",
        NeiyuReaction.HurtFeelings => "委屈",
        NeiyuReaction.Sob => "大哭",
        NeiyuReaction.Alert => "警觉",
        NeiyuReaction.Focus => "认真了",
        NeiyuReaction.Shield => "护盾挡住",
        NeiyuReaction.Dodge => "险险躲过",
        NeiyuReaction.Dizzy => "晕了",
        NeiyuReaction.Exhausted => "累坏了",
        NeiyuReaction.Startled => "吓一跳",
        NeiyuReaction.Relief => "松口气",
        NeiyuReaction.Victory => "赢了",
        NeiyuReaction.Ouch => "受击",
        _ => "无"
    };
}
