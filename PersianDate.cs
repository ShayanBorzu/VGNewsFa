using System.Globalization;

namespace VGNewsFa;

/// <summary>Formats a date in the Iranian (Jalali / Solar Hijri) calendar, using Tehran time.</summary>
public static class PersianDate
{
    static readonly string[] Months =
    {
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    };

    static readonly TimeZoneInfo Tehran = FindTehran();

    static TimeZoneInfo FindTehran()
    {
        foreach (var id in new[] { "Asia/Tehran", "Iran Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch { /* try the next id */ }
        }
        // Iran has had no daylight saving time since 2022, so a fixed +03:30 is correct for current dates
        return TimeZoneInfo.CreateCustomTimeZone("IRST", TimeSpan.FromHours(3.5), "Iran", "Iran");
    }

    public static string Format(DateTimeOffset moment)
    {
        var local = TimeZoneInfo.ConvertTime(moment, Tehran).DateTime;
        var pc = new PersianCalendar();
        var year = pc.GetYear(local);
        var month = pc.GetMonth(local);
        var day = pc.GetDayOfMonth(local);
        return ToPersianDigits($"{day} {Months[month - 1]} {year}");
    }

    static string ToPersianDigits(string s)
    {
        var chars = s.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            if (chars[i] is >= '0' and <= '9')
                chars[i] = (char)('۰' + (chars[i] - '0'));
        return new string(chars);
    }
}
