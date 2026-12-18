using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SvitloTray;

public enum PowerState { Unknown, On, Soon, Off, Possible }

public sealed record Outage(DateTime Start, DateTime End, bool Possible);

public sealed class StatusInfo
{
    public PowerState State { get; init; }
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public Outage? Next { get; init; }
}

public static class ScheduleLogic
{
    public static readonly CultureInfo Uk = new("uk-UA");

    public static bool IsOutage(string type) => !string.Equals(type, "NotPlanned", StringComparison.OrdinalIgnoreCase);
    public static bool IsPossible(string type) =>
        type.Contains("Possib", StringComparison.OrdinalIgnoreCase) || type.Contains("Probab", StringComparison.OrdinalIgnoreCase);

    public static (DayDto? today, DayDto? tomorrow) Align(GroupDto? g, DateTime now)
    {
        if (g == null) return (null, null);
        var days = new[] { g.Today, g.Tomorrow }.Where(d => d != null).Cast<DayDto>().ToList();
        return (days.FirstOrDefault(d => d.Date.DateTime.Date == now.Date),
                days.FirstOrDefault(d => d.Date.DateTime.Date == now.Date.AddDays(1)));
    }

    /// <summary>Злиті відключення з обох днів в абсолютному часі.</summary>
    public static List<Outage> Outages(params DayDto?[] days)
    {
        var list = new List<Outage>();
        foreach (var d in days)
        {
            if (d == null) continue;
            var day = d.Date.DateTime.Date;
            foreach (var s in d.Slots.Where(s => IsOutage(s.Type)).OrderBy(s => s.Start))
            {
                var o = new Outage(day.AddMinutes(s.Start), day.AddMinutes(s.End), IsPossible(s.Type));
                if (list.Count > 0 && list[^1].End == o.Start && list[^1].Possible == o.Possible)
                    list[^1] = list[^1] with { End = o.End };
                else
                    list.Add(o);
            }
        }
        return list;
    }

    public static List<(int start, int end, bool possible)> DayOutages(DayDto? d) =>
        Outages(d).Select(o => ((int)(o.Start - d!.Date.DateTime.Date).TotalMinutes,
                                (int)(o.End - d.Date.DateTime.Date).TotalMinutes, o.Possible)).ToList();

    public static string StatusMessage(DayDto? d) => d?.Status switch
    {
        null => "Немає даних",
        "WaitingForSchedule" => "Графік ще не опубліковано",
        "EmergencyShutdowns" => "Екстрені відключення — графік не діє",
        "ScheduleApplies" => d.Slots.Any(s => IsOutage(s.Type)) ? "" : "Відключень не заплановано",
        _ => d.Slots.Count == 0 ? "Графік не застосовується" : ""
    };

    public static StatusInfo Status(GroupDto? g, DateTime now, int soonMinutes = 30)
    {
        var (today, tomorrow) = Align(g, now);
        if (today == null)
            return new StatusInfo { State = PowerState.Unknown, Title = "Немає даних", Subtitle = "Графік на сьогодні недоступний" };

        if (today.Status == "EmergencyShutdowns")
            return new StatusInfo { State = PowerState.Possible, Title = "Екстрені відключення", Subtitle = "Планові графіки зараз не діють" };

        var outages = Outages(today, tomorrow);
        var cur = outages.FirstOrDefault(o => o.Start <= now && now < o.End);
        if (cur != null)
        {
            return new StatusInfo
            {
                State = cur.Possible ? PowerState.Possible : PowerState.Off,
                Title = cur.Possible ? "Можливе відключення" : "Світла немає",
                Subtitle = $"Увімкнуть {At(cur.End, now)} · через {Dur(cur.End - now)}",
                Next = cur
            };
        }

        var next = outages.FirstOrDefault(o => o.Start > now);
        if (next != null)
        {
            var left = next.Start - now;
            return new StatusInfo
            {
                State = left.TotalMinutes <= soonMinutes ? PowerState.Soon : PowerState.On,
                Title = "Світло є",
                Subtitle = $"{(next.Possible ? "Можливе відключення" : "Відключення")} {At(next.Start, now)} · через {Dur(left)}",
                Next = next
            };
        }

        string sub = tomorrow == null || tomorrow.Status == "WaitingForSchedule"
            ? "Сьогодні відключень більше немає"
            : "Відключень не заплановано";
        return new StatusInfo { State = PowerState.On, Title = "Світло є", Subtitle = sub };
    }

    static string At(DateTime t, DateTime now)
    {
        if (t.TimeOfDay == TimeSpan.Zero && t.Date == now.Date.AddDays(1)) return "о 24:00";
        return t.Date == now.Date ? $"о {t:HH:mm}" : $"завтра о {t:HH:mm}";
    }

    public static string Dur(TimeSpan d)
    {
        int mins = (int)Math.Ceiling(d.TotalMinutes);
        int h = mins / 60, m = mins % 60;
        if (h == 0) return $"{m} хв";
        return m == 0 ? $"{h} год" : $"{h} год {m} хв";
    }

    public static string Hm(int minutes) => minutes >= 1440 ? "24:00" : $"{minutes / 60:00}:{minutes % 60:00}";
}
