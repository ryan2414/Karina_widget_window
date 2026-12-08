using System;

namespace Karina;

internal sealed record Preferences
{
    public TimeOnly Weekdays { get; init; } = new(17, 18);
    public TimeOnly Saturday { get; init; } = new(11, 30);
    public bool AlwaysOnTop { get; init; } = true;
    public bool AutomaticDisplay { get; init; } = true;
}

internal static class Schedule
{
    internal static string MessageAt(DateTime now, Preferences preferences)
    {
        if (now.DayOfWeek == DayOfWeek.Sunday)
            return "오늘은 쉬는 날!";

        var end = now.DayOfWeek == DayOfWeek.Saturday ? preferences.Saturday : preferences.Weekdays;
        var remaining = end.ToTimeSpan() - now.TimeOfDay;
        if (remaining <= TimeSpan.Zero)
            return "오늘도 고생했어!";

        if (remaining < TimeSpan.FromMinutes(1))
            return $"퇴근까지 {(int)Math.Ceiling(remaining.TotalSeconds)}초";

        var minutes = (int)remaining.TotalMinutes;
        return minutes >= 60 ? $"퇴근까지 {minutes / 60}시간 {minutes % 60}분" : $"퇴근까지 {minutes}분";
    }
}
