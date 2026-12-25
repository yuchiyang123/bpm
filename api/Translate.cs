using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Bpm.Api.Company;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api;

/// <summary>公司自己填的翻譯。整間公司共用，同一個詞在每張表單都一樣。</summary>
public sealed class Word
{
    [MaxLength(10)] public string Lang { get; set; } = "";
    [MaxLength(2000)] public string Text { get; set; } = "";
    [MaxLength(2000)] public string Value { get; set; } = "";
}

public sealed record WordRow(string Text, Dictionary<string, string> Own, Dictionary<string, string> BuiltIn);
public sealed record SaveWords(string Lang, Dictionary<string, string?> Words);

/// <summary>
/// 表單、流程的名稱換成看的人的語系。只換給人看的字；選項的值、欄位代號和條件用的值都不動。
/// 一定要在拿掉看不到的欄位之後才做，也不要把整份翻譯送到瀏覽器，不然會洩漏欄位名稱。
/// </summary>
public static class Translate
{
    private static bool Same => L.Lang == L.Source;

    public static FormSchema Form(FormSchema schema)
    {
        if (Same) return schema;
        foreach (var c in schema.All())
        {
            (c.Label, c.Help, c.Placeholder) = (L.T(c.Label), L.T(c.Help), L.T(c.Placeholder));
            c.Options = Options(c.Options);
            foreach (var col in c.Columns ?? []) (col.Label, col.Options) = (L.T(col.Label), Options(col.Options));
            if (c.Props is { } p) (p.Text, p.Unit) = (L.T(p.Text), L.T(p.Unit));
            if (c.Rules is { } r) r.PatternMessage = L.T(r.PatternMessage);
        }
        return schema;
    }

    private static List<FormOption>? Options(List<FormOption>? list) => list?.Select(o => o with { Label = L.T(o.Label.Length > 0 ? o.Label : o.Value) }).ToList();

    /// <summary>只給案件頁畫圖用；條件也換掉了，不能再拿來判斷。</summary>
    public static FlowSnapshot Flow(FlowSnapshot flow) => Same ? flow : flow with
    {
        FlowName = L.T(flow.FlowName),
        Nodes = [.. flow.Nodes.Select(n => n with { StageName = L.T(n.StageName), Rules = n.Rules?.Select(r => r with { Condition = Group(r.Condition), Action = r.Action is { } a ? a with { Message = L.T(a.Message) } : null }).ToList() })],
        Edges = [.. flow.Edges.Select(e => e with { Condition = Group(e.Condition) })],
    };

    private static ConditionGroup? Group(ConditionGroup? g) => g is null ? null
        : new(g.Operator, g.Leaves?.Select(l => l with { Field = L.T(l.Field), Value = L.T(l.Value) }).ToList(), g.Groups?.Select(x => Group(x)!).ToList());

    /// <summary>選過的假別存著當時的名稱。</summary>
    public static JsonObject Data(FormSchema schema, JsonObject data)
    {
        if (Same) return data;
        foreach (var c in schema.All().Where(c => c.Type == "leavetype"))
            if (data[c.Key] is JsonObject v && v["name"]?.ToString() is { } name) v["name"] = L.T(name);
        return data;
    }

    public static List<DayPart> Days(List<DayPart> parts) => Same ? parts : [.. parts.Select(p => p with { Name = L.T(p.Name) })];

    public static async Task LoadAsync(BpmDb db, CancellationToken ct = default) =>
        L.Words = (await db.Words.AsNoTracking().ToListAsync(ct)).GroupBy(w => w.Lang).ToDictionary(g => g.Key, g => g.ToDictionary(w => w.Text, w => w.Value));

    public static void MapWords(this IEndpointRouteBuilder app)
    {
        static void Only(ICurrentUser me) { if (!me.IsDesigner()) throw AppException.Forbidden(L.T("只有流程管理員可以改翻譯。")); }

        // 這張表單上會給人看到的字，照出現的順序
        app.MapGet("/api/forms/{id:int}/words", async (int id, BpmDb db, ICurrentUser me, RoleDirectory roles, CancellationToken ct) =>
        {
            Only(me);
            var form = await db.Forms.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct) ?? throw AppException.NotFound(L.T("這份表單"));
            var schema = Json.Read<FormSchema>(form.SchemaJson);
            var binding = Json.Read<FlowBinding>(form.BindingJson);
            var texts = new List<string?> { form.Name, form.Description, form.Category };
            foreach (var c in schema.All())
            {
                texts.AddRange([c.Label, c.Help, c.Placeholder, c.Props?.Text, c.Props?.Unit, c.Rules?.PatternMessage]);
                foreach (var o in (c.Options ?? []).Concat((c.Columns ?? []).SelectMany(x => x.Options ?? []))) texts.Add(o.Label.Length > 0 ? o.Label : o.Value);
                texts.AddRange((c.Columns ?? []).Select(x => x.Label));
            }
            if (form.FlowJson is { } json)
                foreach (var n in Json.Read<FlowSnapshot>(json).Nodes)
                {
                    texts.Add(n.StageName);
                    texts.AddRange((n.Rules ?? []).Select(r => r.Action?.Message));
                }
            texts.AddRange(binding.Stages.Values.Where(s => s.RoleId is { } r && !r.StartsWith('@')).Select(s => roles.RawName(s.RoleId!)));
            if (schema.All().Any(c => c.Type == "leavetype")) texts.AddRange(await db.LeaveTypes.AsNoTracking().Where(t => t.Enabled).OrderBy(t => t.Sort).Select(t => t.Name).ToListAsync(ct));
            Dictionary<string, string> By(Func<string, string?> find) => L.All.Select(l => (l, v: find(l))).Where(x => x.v is not null).ToDictionary(x => x.l, x => x.v!);
            return texts.OfType<string>().Where(t => t.Any(char.IsLetter)).Distinct()
                .Select(t => new WordRow(t, By(l => L.Words.GetValueOrDefault(l)?.GetValueOrDefault(t)), By(l => L.BuiltIn(l, t))));
        });

        app.MapPut("/api/words", async (SaveWords body, BpmDb db, ICurrentUser me, CancellationToken ct) =>
        {
            Only(me);
            if (body.Words is not { Count: <= 2000 } || !L.All.Contains(body.Lang)) throw AppException.Invalid(L.T("翻譯的內容不對。"));
            if (body.Words.Any(w => w.Key.Length is 0 or > 2000 || w.Value?.Length > 2000)) throw AppException.Invalid(L.T("翻譯的內容太長。"));
            var keys = body.Words.Keys.ToList();
            var now = await db.Words.Where(w => w.Lang == body.Lang && keys.Contains(w.Text)).ToDictionaryAsync(w => w.Text, ct);
            foreach (var (text, raw) in body.Words)
            {
                // 空白就是改回內建的翻譯或原文
                var value = raw?.Trim() ?? "";
                if (now.TryGetValue(text, out var w)) { if (value.Length == 0) db.Remove(w); else w.Value = value; }
                else if (value.Length > 0) db.Add(new Word { Lang = body.Lang, Text = text, Value = value });
            }
            await db.SaveChangesAsync(ct);
            await LoadAsync(db, ct);
            return Results.NoContent();
        });
    }
}
