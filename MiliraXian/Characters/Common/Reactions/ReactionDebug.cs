using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common.Reactions;

internal abstract partial class PawnReactions
{
    private (ReactionFace face, int tick, string result) lastDecision, lastPreview;
    private (ReactionFace face, int tick) lastShown;

    internal void RecordDecision(ReactionFace face, string result)
    {
        if (!Prefs.DevMode) return;
        lastDecision = (face, Now, result);
    }

    private void PreviewResult(string result) => lastPreview = (current, Now, result);

    internal Command_Action DebugCommand() => new()
    {
        defaultLabel = "DEV：表情气泡",
        defaultDesc = "查看角色最近的表情和被拦下的原因，或单独预览一张。预览不会触发事件，也不会消耗冷却。",
        icon = Faces[(int)ReactionFace.Wink],
        action = OpenMenu
    };

    private void OpenMenu()
    {
        var options = new List<FloatMenuOption>
        {
            new("查看最近触发与显示记录", () => Find.WindowStack.Add(new Dialog_MessageBox(Report())))
        };
        foreach (var face in Enum.GetValues<ReactionFace>())
        {
            if (face == ReactionFace.None) continue;
            options.Add(new FloatMenuOption($"{(int)face:00}  {NameOf(face)}", () => Preview(face),
                Faces[(int)face], Color.white));
        }
        Find.WindowStack.Add(new FloatMenu(options));
    }

    private void Preview(ReactionFace face)
    {
        if (!Prefs.DevMode || !DebugSettings.ShowDevGizmos || !Pawn.Spawned || Pawn.Dead || Pawn.Map != Find.CurrentMap) return;
        if (displayMap != null && !preview)
        {
            Messages.Message("角色正在回应游戏事件。等气泡消失后再预览。", Pawn, MessageTypeDefOf.RejectInput, false);
            return;
        }
        StartBubble(face, 0, true);
        PreviewResult("等待地图绘制");
    }

    private string Report()
    {
        static string Describe((ReactionFace face, int tick, string result) entry) =>
            entry.face == ReactionFace.None ? "暂无" : $"{NameOf(entry.face)}　{entry.result}（{Now - entry.tick} 刻前）";
        string shown = lastShown.face == ReactionFace.None ? "暂无" : $"{NameOf(lastShown.face)}（{Now - lastShown.tick} 刻前）";
        string daily = StateBlock(ReactionFace.Smile, Scene.Normal) ?? "可响应日常事件";
        string waiting = pending.Face == ReactionFace.None ? "无" : NameOf(pending.Face);
        return $"{Pawn.LabelShortCap}　表情气泡\n\n最近判定　{Describe(lastDecision)}\n最近实际绘制　{shown}\n单图预览　{Describe(lastPreview)}"
            + $"\n等待显示　{waiting}\n\n当前状态　{daily}\n日常间隔剩余 {Math.Max(0, dailyUntil - Now)} 刻，战斗间隔剩余 {Math.Max(0, combatUntil - Now)} 刻。"
            + "\n只记录本次游戏中开启开发者模式后的判定。预览不计入正常触发。";
    }

    private static string NameOf(ReactionFace face) => face switch
    {
        ReactionFace.Bored => "无聊",
        ReactionFace.Yawn => "打哈欠",
        ReactionFace.Asleep => "睡香了",
        ReactionFace.Drowsy => "刚睡醒",
        ReactionFace.Craving => "嘴馋",
        ReactionFace.Delicious => "吃美了",
        ReactionFace.Disgust => "难吃",
        ReactionFace.Curious => "好奇",
        ReactionFace.Insight => "想到了",
        ReactionFace.Smile => "微笑",
        ReactionFace.Laugh => "大笑",
        ReactionFace.Wink => "调皮",
        ReactionFace.Blush => "害羞",
        ReactionFace.HeartEyes => "心动",
        ReactionFace.Kiss => "飞吻",
        ReactionFace.Pleading => "求求了",
        ReactionFace.Nuzzle => "贴贴",
        ReactionFace.HappyTears => "喜极而泣",
        ReactionFace.Doubt => "怀疑",
        ReactionFace.Awkward => "尴尬",
        ReactionFace.Innocent => "装无辜",
        ReactionFace.Giggle => "憋笑",
        ReactionFace.Pout => "鼓气",
        ReactionFace.Angry => "发火",
        ReactionFace.StunnedSilent => "傻眼",
        ReactionFace.HurtFeelings => "委屈",
        ReactionFace.Sob => "大哭",
        ReactionFace.Alert => "警觉",
        ReactionFace.Focus => "认真了",
        ReactionFace.Shield => "护盾挡住",
        ReactionFace.Dodge => "险险躲过",
        ReactionFace.Dizzy => "晕了",
        ReactionFace.Exhausted => "累坏了",
        ReactionFace.Startled => "吓一跳",
        ReactionFace.Relief => "松口气",
        ReactionFace.Victory => "赢了",
        ReactionFace.Ouch => "受击",
        _ => "无"
    };
}
