using System.Globalization;
using static BetterLyrics.Core.Helpers.RegionalHoliday;

namespace BetterLyrics.Core.Helpers;

public enum RegionalHoliday
{
    None,
    LunarNewYear,
    MidAutumn,
    Christmas,
    Easter,
    Thanksgiving,
    NationalDay,
    Tanabata,
    Songkran,
}

public static class RegionalHolidayHelper
{
    private readonly record struct HolidayRule(RegionalHoliday Holiday, Func<int, DateTime> Resolve);

    private static readonly ChineseLunisolarCalendar ChineseCalendar = new();

    private static readonly Dictionary<string, HolidayRule[]> RegionRules = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CN"] = [Lunar(LunarNewYear, 1, 1), Lunar(MidAutumn, 8, 15), Fixed(NationalDay, 10, 1)],
        ["HK"] = [Lunar(LunarNewYear, 1, 1), Lunar(MidAutumn, 8, 15), Fixed(NationalDay, 10, 1)],
        ["MO"] = [Lunar(LunarNewYear, 1, 1), Lunar(MidAutumn, 8, 15), Fixed(NationalDay, 10, 1)],
        ["TW"] = [Lunar(LunarNewYear, 1, 1), Lunar(MidAutumn, 8, 15), Fixed(NationalDay, 10, 10)],
        ["KR"] = [Lunar(LunarNewYear, 1, 1), Lunar(MidAutumn, 8, 15), Fixed(Christmas, 12, 25)],
        ["VN"] = [Lunar(LunarNewYear, 1, 1), Lunar(MidAutumn, 8, 15), Fixed(NationalDay, 9, 2)],
        ["JP"] = [Fixed(Tanabata, 7, 7), Fixed(Christmas, 12, 25)],
        ["TH"] = [Fixed(Songkran, 4, 13)],
        ["US"] = [NthWeekday(Thanksgiving, 11, DayOfWeek.Thursday, 4), Fixed(NationalDay, 7, 4), Fixed(Christmas, 12, 25)],
        ["CA"] = [NthWeekday(Thanksgiving, 10, DayOfWeek.Monday, 2), Fixed(NationalDay, 7, 1), Fixed(Christmas, 12, 25)],
        ["GB"] = [EasterSunday(), Fixed(Christmas, 12, 25)],
        ["DE"] = [EasterSunday(), Fixed(NationalDay, 10, 3), Fixed(Christmas, 12, 25)],
        ["FR"] = [EasterSunday(), Fixed(NationalDay, 7, 14), Fixed(Christmas, 12, 25)],
        ["ES"] = [EasterSunday(), Fixed(NationalDay, 10, 12), Fixed(Christmas, 12, 25)],
        ["IT"] = [EasterSunday(), Fixed(NationalDay, 6, 2), Fixed(Christmas, 12, 25)],
        ["PT"] = [EasterSunday(), Fixed(NationalDay, 6, 10), Fixed(Christmas, 12, 25)],
        ["BR"] = [EasterSunday(), Fixed(NationalDay, 9, 7), Fixed(Christmas, 12, 25)],
        ["RU"] = [Fixed(Christmas, 1, 7), Fixed(NationalDay, 5, 9), Fixed(NationalDay, 6, 12)],
        ["TR"] = [Fixed(NationalDay, 10, 29)],
        ["IN"] = [Fixed(NationalDay, 1, 26), Fixed(NationalDay, 8, 15)],
        ["ID"] = [Fixed(NationalDay, 8, 17), Fixed(Christmas, 12, 25)],
        ["MY"] = [Fixed(NationalDay, 8, 31)],
        ["SA"] = [Fixed(NationalDay, 9, 23)],
        ["AE"] = [Fixed(NationalDay, 12, 2)],
    };

    public static RegionalHoliday GetHoliday(string? regionCode, DateTime date)
    {
        if (string.IsNullOrWhiteSpace(regionCode))
        {
            return RegionalHoliday.None;
        }

        if (!RegionRules.TryGetValue(regionCode.Trim(), out var rules))
        {
            return RegionalHoliday.None;
        }

        var day = date.Date;
        foreach (var rule in rules)
        {
            if (rule.Resolve(day.Year).Date == day)
            {
                return rule.Holiday;
            }
        }
        return RegionalHoliday.None;
    }

    private static HolidayRule Fixed(RegionalHoliday holiday, int month, int day) =>
        new(holiday, year => new DateTime(year, month, day));

    private static HolidayRule NthWeekday(RegionalHoliday holiday, int month, DayOfWeek weekday, int nth) =>
        new(holiday, year =>
        {
            var first = new DateTime(year, month, 1);
            var offset = ((int)weekday - (int)first.DayOfWeek + 7) % 7;
            return new DateTime(year, month, 1 + offset + (nth - 1) * 7);
        });

    private static HolidayRule Lunar(RegionalHoliday holiday, int lunarMonth, int lunarDay) =>
        new(holiday, year => GetLunarDate(year, lunarMonth, lunarDay));

    private static HolidayRule EasterSunday() =>
        new(Easter, GetEasterSunday);

    private static DateTime GetLunarDate(int year, int lunarMonth, int lunarDay)
    {
        var leapMonth = ChineseCalendar.GetLeapMonth(year);
        var monthIndex = leapMonth > 0 && lunarMonth >= leapMonth ? lunarMonth + 1 : lunarMonth;
        return ChineseCalendar.ToDateTime(year, monthIndex, lunarDay, 0, 0, 0, 0);
    }

    private static DateTime GetEasterSunday(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        var day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateTime(year, month, day);
    }
}
