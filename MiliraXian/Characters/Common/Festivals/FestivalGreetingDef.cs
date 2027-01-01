using System;
using System.Collections.Generic;
using Verse;

namespace MiliraXian.Characters.Common.Festivals;

public enum FestivalDateRule
{
    Undefined,
    Gregorian,
    Lunar,
    LunarNewYearsEve,
    Qingming
}

public sealed class FestivalGreetingDef : Def
{
    public FestivalDateRule dateRule;
    public int month;
    public int day;

    [MustTranslate] public string title;
    [MustTranslate] public string body;

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (string error in base.ConfigErrors()) yield return error;

        if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
            yield return "Festival greetings require label, title and body.";

        switch (dateRule)
        {
            case FestivalDateRule.Gregorian:
                // 允许仅在闰年出现的 2 月 29 日。
                if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(2000, month))
                    yield return "Invalid Gregorian month or day.";
                break;
            case FestivalDateRule.Lunar:
                if (month is < 1 or > 12 || day is < 1 or > 30)
                    yield return "Invalid lunar month or day.";
                break;
            case FestivalDateRule.LunarNewYearsEve:
            case FestivalDateRule.Qingming:
                if (month != 0 || day != 0)
                    yield return $"{dateRule} does not use month or day.";
                break;
            default:
                yield return "Missing or unknown festival dateRule.";
                break;
        }
    }
}
