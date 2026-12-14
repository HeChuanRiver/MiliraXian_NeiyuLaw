using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Zhaoli;

internal static class ZhaoliText
{
    internal static readonly Color Violet = new Color32(201, 169, 237, 255);
    internal static readonly Color Plum = new Color32(227, 166, 189, 255);
    internal const string Narrative = "#D5CCEA";

    internal static string Echo(TaggedString text) => $"<color={Narrative}><i>{text.RawText}</i></color>";
}
