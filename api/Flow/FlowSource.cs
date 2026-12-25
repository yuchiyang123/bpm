using System.Net;
using System.Text.Json;
using Bpm.Api.Data;
using Bpm.Api.Seed;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Flow;

public sealed record FlowListVersion(int VersionId, string FlowVersion, bool IsActive, DateTime UpdateDate);
public sealed record FlowListItem(int Id, string FlowName, string? Description, List<FlowListVersion> FlowVersionList);
public sealed record FlowList(List<FlowListItem> Items, DateTime FetchedAt, bool Stale);

/// <summary>透過主站公開的唯讀 API 拿流程圖，存進資料庫快取。主站不通時用上次拿到的。</summary>
public sealed class FlowSource(HttpClient http, BpmDb db, TimeProvider clock, ILogger<FlowSource> log)
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(5);

    private sealed record ListPage(List<FlowListItem> Items);

    public async Task<FlowList> ListAsync(bool refresh, CancellationToken ct)
    {
        var (json, at, stale) = await GetAsync("list", "Flow/list?pageIndex=1&pageSize=100", refresh, ct);
        return new([.. BuiltInFlows.List, .. Json.Read<ListPage>(json).Items], at, stale);
    }

    public async Task<FlowSnapshot> GetAsync(int versionId, bool refresh, CancellationToken ct)
    {
        if (BuiltInFlows.Find(versionId) is { } builtIn) return builtIn;
        var (json, _, _) = await GetAsync($"v{versionId}", $"Flow/{versionId}", refresh, ct);
        var flow = Json.Read<FlowSnapshot>(json);
        string? name = null;
        try { name = (await ListAsync(false, ct)).Items.FirstOrDefault(f => f.Id == flow.FlowId)?.FlowName; }
        catch (AppException) { /* 沒有名稱不影響使用 */ }
        return flow with { FlowName = name ?? flow.FlowName ?? $"流程 {versionId}" };
    }

    private async Task<(string Json, DateTime At, bool Stale)> GetAsync(string key, string path, bool refresh, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var cached = await db.FlowCache.FirstOrDefaultAsync(c => c.Key == key, ct);
        if (cached is not null && !refresh && now - cached.FetchedAt < Fresh) return (cached.Json, cached.FetchedAt, false);

        try
        {
            using var res = await http.GetAsync(path, ct);
            if (res.StatusCode == HttpStatusCode.NotFound && cached is null) throw AppException.NotFound("這個流程版本");
            res.EnsureSuccessStatusCode();
            var json = await res.Content.ReadAsStringAsync(ct);
            using (var doc = JsonDocument.Parse(json)) // 確認是看得懂的內容才蓋掉快取
                if (!doc.RootElement.TryGetProperty(key == "list" ? "items" : "nodes", out _)) throw new JsonException("回應格式不對");
            if (cached is null) db.FlowCache.Add(cached = new() { Key = key });
            (cached.Json, cached.FetchedAt) = (json, now);
            await db.SaveChangesAsync(ct);
            return (json, now, false);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("讀取流程 {Key} 失敗：{Message}", key, e.Message);
            return cached is not null ? (cached.Json, cached.FetchedAt, true) : throw new AppException(502, "目前連不到主站的流程，請稍後再試。");
        }
    }
}
