using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SvitloTray;

public sealed class SlotDto
{
    public int Start { get; set; }
    public int End { get; set; }
    public string Type { get; set; } = "";
}

public sealed class DayDto
{
    public List<SlotDto> Slots { get; set; } = new();
    public DateTimeOffset Date { get; set; }
    public string Status { get; set; } = "";
}

public sealed class GroupDto
{
    public DayDto? Today { get; set; }
    public DayDto? Tomorrow { get; set; }
    public DateTimeOffset? UpdatedOn { get; set; }
}

public sealed class IdValue
{
    public int Id { get; set; }
    public string Value { get; set; } = "";
    public override string ToString() => Value;
}

public sealed class GroupLookup
{
    public int Group { get; set; }
    public int Subgroup { get; set; }
}

/// <summary>Клієнт публічного API Yasno (ДТЕК Київські електромережі: regionId 25, dsoId 902).</summary>
public sealed class YasnoClient
{
    const string Base = "https://app.yasno.ua/api/blackout-service/public/shutdowns";
    const int RegionId = 25;
    const int DsoId = 902;

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    readonly HttpClient _http;

    public YasnoClient()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("SvitloTray/1.0");
    }

    static string CachePath => Path.Combine(AppSettings.Dir, "schedule-cache.json");

    public async Task<Dictionary<string, GroupDto>> GetScheduleAsync(CancellationToken ct = default)
    {
        var json = await _http.GetStringAsync($"{Base}/regions/{RegionId}/dsos/{DsoId}/planned-outages", ct);
        var data = JsonSerializer.Deserialize<Dictionary<string, GroupDto>>(json, Json) ?? new();
        try { Directory.CreateDirectory(AppSettings.Dir); File.WriteAllText(CachePath, json); } catch { }
        return data;
    }

    public static Dictionary<string, GroupDto>? LoadCache()
    {
        try
        {
            if (!File.Exists(CachePath)) return null;
            return JsonSerializer.Deserialize<Dictionary<string, GroupDto>>(File.ReadAllText(CachePath), Json);
        }
        catch { return null; }
    }

    public async Task<List<IdValue>> SearchStreetsAsync(string query, CancellationToken ct)
    {
        var q = Uri.EscapeDataString(query);
        var json = await _http.GetStringAsync($"{Base}/addresses/v2/streets?regionId={RegionId}&query={q}&dsoId={DsoId}", ct);
        return JsonSerializer.Deserialize<List<IdValue>>(json, Json) ?? new();
    }

    public async Task<List<IdValue>> SearchHousesAsync(int streetId, string query, CancellationToken ct)
    {
        var q = Uri.EscapeDataString(query);
        var json = await _http.GetStringAsync($"{Base}/addresses/v2/houses?regionId={RegionId}&streetId={streetId}&query={q}&dsoId={DsoId}", ct);
        return JsonSerializer.Deserialize<List<IdValue>>(json, Json) ?? new();
    }

    public async Task<string?> GetGroupAsync(int streetId, int houseId, CancellationToken ct)
    {
        var json = await _http.GetStringAsync($"{Base}/addresses/v2/group?regionId={RegionId}&streetId={streetId}&houseId={houseId}&dsoId={DsoId}", ct);
        var g = JsonSerializer.Deserialize<GroupLookup>(json, Json);
        return g == null || g.Group == 0 ? null : $"{g.Group}.{g.Subgroup}";
    }

    public static IEnumerable<string> SortGroups(IEnumerable<string> keys) =>
        keys.OrderBy(k => double.TryParse(k.Split('.')[0], out var a) ? a : 999)
            .ThenBy(k => k.Contains('.') && int.TryParse(k.Split('.')[1], out var b) ? b : 0);
}
