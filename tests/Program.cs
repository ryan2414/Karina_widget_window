using System;
using System.Text.Json;
using Karina;

var defaults = new Preferences();
Check(new(2026, 12, 11, 15, 54, 0), defaults, "퇴근까지 1시간 24분");
Check(new(2026, 12, 11, 17, 17, 0), defaults, "퇴근까지 1분");
Check(new(2026, 12, 11, 17, 17, 59), defaults, "퇴근까지 1초");
Check(new(2026, 12, 11, 17, 18, 0), defaults, "오늘도 고생했어!");
Check(new(2026, 12, 12, 11, 29, 59), defaults, "퇴근까지 1초");
Check(new(2026, 12, 12, 11, 30, 0), defaults, "오늘도 고생했어!");
Check(new(2026, 12, 13), defaults, "오늘은 쉬는 날!");
Check(new(2026, 12, 14), defaults, "퇴근까지 17시간 18분");

var custom = new Preferences
{
    Weekdays = new(16, 0),
    Saturday = new(10, 30),
    AlwaysOnTop = false,
    AutomaticDisplay = false
};
var restored = JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(custom));
if (restored != custom)
    throw new Exception("Preferences did not round-trip.");
if (JsonSerializer.Deserialize<Preferences>("{}")?.AutomaticDisplay != true)
    throw new Exception("Older settings should default to automatic display.");

Check(new(2026, 12, 12, 10, 30, 0), restored!, "오늘도 고생했어!");
Console.WriteLine("9 schedule cases and the preferences round-trip passed.");

static void Check(DateTime localTime, Preferences preferences, string expected)
{
    var actual = Schedule.MessageAt(localTime, preferences);
    if (actual != expected)
        throw new Exception($"At {localTime:yyyy-MM-dd HH:mm:ss}, expected '{expected}' but got '{actual}'.");
}
