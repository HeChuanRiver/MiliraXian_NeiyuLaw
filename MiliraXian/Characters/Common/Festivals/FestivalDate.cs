using System;
using System.Globalization;

namespace MiliraXian.Characters.Common.Festivals;

internal readonly struct FestivalDate
{
    internal static DateTime BeijingToday => DateTime.UtcNow.AddHours(8).Date;

    private readonly DateTime date;
    private readonly int lunarMonth;
    private readonly int lunarDay;
    private readonly bool isNewYearsEve;

    internal FestivalDate(DateTime date)
    {
        this.date = date;
        var calendar = new ChineseLunisolarCalendar();
        DateTime first = calendar.MinSupportedDateTime;
        DateTime last = calendar.MaxSupportedDateTime.Date;

        // 除夕只看次日是否正月初一，腊月大小月都适用。
        if (date >= first.AddDays(-1) && date < last)
        {
            DateTime tomorrow = date.AddDays(1);
            isNewYearsEve = calendar.GetDayOfYear(tomorrow) == 1;
        }

        if (date < first || date > last) return;
        int month = calendar.GetMonth(date);
        int leap = calendar.GetLeapMonth(calendar.GetYear(date));
        // .NET 将闰月单独编号。跳过闰月，后续月份还原为通常的农历月号。
        if (month == leap) return;
        lunarMonth = leap > 0 && month > leap ? month - 1 : month;
        lunarDay = calendar.GetDayOfMonth(date);
    }

    internal bool Matches(FestivalGreetingDef def) => def.dateRule switch
    {
        FestivalDateRule.Gregorian => def.month == date.Month && def.day == date.Day,
        FestivalDateRule.Lunar => lunarMonth != 0 && def.month == lunarMonth && def.day == lunarDay,
        FestivalDateRule.LunarNewYearsEve => isNewYearsEve,
        FestivalDateRule.Qingming => date.Month == 4 && date.Day == QingmingDay(date.Year),
        _ => false
    };

    // UTC+8 交节日按中央气象局《清明節日期的變動》分段，1901–1911 补自香港天文台公农历对照表。
    // 2100 是平年。表外不外推四年周期。
    private static int QingmingDay(int year) => year switch
    {
        < 1901 or > 2100 => 0,
        <= 1911 => year % 4 >= 2 ? 6 : 5,
        <= 1943 => year % 4 == 3 ? 6 : 5,
        <= 1975 => 5,
        <= 2007 => year % 4 == 0 ? 4 : 5,
        <= 2039 => year % 4 <= 1 ? 4 : 5,
        <= 2071 => year % 4 <= 2 ? 4 : 5,
        <= 2099 => 4,
        _ => 5
    };
}
