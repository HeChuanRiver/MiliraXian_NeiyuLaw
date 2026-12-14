using HarmonyLib;
using MiliraXian.Characters.Common;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Zhaoli;

// 原版任务页将正文与任务部件的补充说明合为一个标签，无法单独为故事句指定字体。
[HarmonyPatch(typeof(MainTabWindow_Quests), "DoDescription")]
internal static class ZhaoliQuestText
{
    private static readonly StoryTextLayout Layout = new(ZhaoliText.Narrative);

    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(Quest ___selected, Rect innerRect, ref float curY)
    {
        QuestScriptDef root = ___selected?.root;
        if (root == null || (root != MXZL_ZhaoliDefOf.MXZL_ZhaoliMurmurQuest
            && root != MXZL_ZhaoliDefOf.MXZL_ZhaoliReturnQuest)) return true;

        // 保留作者为期限设置的颜色。含有原版动态标记的文本仍交给游戏解析。
        string text = ___selected.description.RawText;
        if (text.NullOrEmpty() || !text.Contains("<i>") || text.Contains("(*")) return true;

        // 带有额外段落时保留原版整段绘制，避免遗漏其他模组追加的进度信息。
        foreach (QuestPart part in ___selected.PartsListForReading)
        {
            if (part is QuestPartActivable { State: not QuestPartState.Enabled }) continue;
            if (!part.DescriptionPart.NullOrEmpty()) return true;
        }

        float y = curY + 17f; // 与原版任务正文的段前间距相同。
        if (!Layout.TryDraw(text, innerRect, ref y)) return true;
        curY = y;
        return false;
    }
}
