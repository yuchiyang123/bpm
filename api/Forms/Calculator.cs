using System.Globalization;
using System.Text.Json.Nodes;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Flow;

namespace Bpm.Api.Forms;

/// <param name="Note">算不出來的原因，或要給填表人看的說明。</param>
public sealed record CalcResult(JsonNode? Value, string? Note = null, List<DayPart>? Parts = null);

/// <summary>計算欄位。只在後端算：畫面上看到的和送出時存的是同一套結果。</summary>
public static class Calculator
{
    public static bool IsCalculated(FormComponent c) => c.Props is { SumFrom.Length: > 0 } or { Calc: not null };

    public static CalcResult Evaluate(FormComponent c, IReadOnlyDictionary<string, FormComponent> fields, JsonObject data, CompanyData? company)
    {
        if (c.Props?.SumFrom is { Length: > 0 } from) return new(JsonValue.Create(TableModule.Sum(data, from)));
        var calc = c.Props!.Calc!;
        return calc.Kind switch
        {
            CalcKind.Formula => Formula_(c, calc, data),
            CalcKind.When => new(Convert(c, When(calc, fields, data))),
            CalcKind.Duration => Measure(c, calc, data, company),
            CalcKind.Lookup => company is null ? new(null) : Lookup(c, calc, data, company),
            CalcKind.Balance => company is null ? new(null) : Balance(c, calc, data, company),
            _ => new(null),
        };
    }

    private static CalcResult Formula_(FormComponent c, FormCalc calc, JsonObject data)
    {
        try { return new(Round(c, Formula.Parse(calc.Expr).Evaluate(k => k.Contains('.') ? TableModule.Sum(data, k) : Values.Decimal(data[k])))); }
        catch (FormatException e) { return new(null, e.Message); }
    }

    private static string? When(FormCalc calc, IReadOnlyDictionary<string, FormComponent> fields, JsonObject data)
    {
        string Get(string key) => fields.TryGetValue(key, out var f) ? ComponentTypes.Of(f).FlowText(f, data[key]) : "";
        return calc.Cases?.FirstOrDefault(x => Conditions.Evaluate(x.When, Get))?.Value ?? calc.Else;
    }

    public static Period? PeriodOf(JsonNode? v)
    {
        if (v is not JsonObject p || Day(p["start"]) is not { } start || Day(p["end"]) is not { } end) return null;
        static TimeOnly? Clock(JsonNode? n) => n is not null && TimeOnly.TryParseExact(n.ToString(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
        return new(start, Clock(p["startTime"]), end, Clock(p["endTime"]));
    }

    private static DateOnly? Day(JsonNode? n) => n is not null && DateOnly.TryParseExact(n.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is >= 1900 and <= 2200 ? d : null;

    private static CalcResult Measure(FormComponent c, FormCalc calc, JsonObject data, CompanyData? company)
    {
        if (calc.From is null || PeriodOf(data[calc.From]) is not { } p || p.End < p.Start) return new(null);
        if (calc.Measure == CalcMeasure.Days) return new(JsonValue.Create((decimal)(p.End.DayNumber - p.Start.DayNumber + 1)));
        if (company is null) return new(null);
        var type = calc.TypeKey is { } key ? company.TypeOf(data[key]?["id"]?.ToString()) : null;
        if (company.Schedule.Measure(p, type?.Unit, type?.CountHolidays ?? false) is not { } d) return new(null, L.T($"期間最多 {WorkSchedule.MaxDays} 天"));
        return new(Round(c, calc.Measure == CalcMeasure.Workhours ? d.Minutes / 60m : d.Days, 2), null, d.Parts);
    }

    private static CalcResult Lookup(FormComponent c, FormCalc calc, JsonObject data, CompanyData company)
    {
        var e = string.IsNullOrEmpty(calc.Of) ? company.Applicant : company.Person(data[calc.Of]?["id"]?.ToString());
        if (e is null) return new(null, string.IsNullOrEmpty(calc.Of) ? L.T("你還沒有員工資料，請人資先建立") : null);
        var text = calc.Field switch
        {
            "id" => e.Id, "name" => e.Name, "department" => e.Department, "title" => e.Title, "email" => e.Email,
            "manager" => string.IsNullOrEmpty(calc.Of) ? company.Managers.FirstOrDefault()?.Name : null,
            "hireDate" => e.HireDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            { } f when f.StartsWith("custom:") => Json.Read<JsonObject>(e.CustomJson)[f[7..]]?.ToString(),
            _ => null,
        };
        return new(Convert(c, text));
    }

    private static CalcResult Balance(FormComponent c, FormCalc calc, JsonObject data, CompanyData company)
    {
        if (company.TypeOf(calc.TypeKey is { } k ? data[k]?["id"]?.ToString() : null) is not { } type || company.Applicant is null) return new(null);
        var minutes = company.Balance(type, company.Today);
        return minutes is { } m ? new(Round(c, (decimal)m / company.Schedule.StandardMinutes, 2)) : new(null, L.T("這個假別不限額度"));
    }

    private static JsonNode? Round(FormComponent c, decimal? n, int fallback = 6) =>
        n is { } x ? JsonValue.Create(Math.Round(x, Math.Clamp(c.Props?.Decimals ?? (c.Type == "currency" ? 2 : fallback), 0, 12), MidpointRounding.AwayFromZero)) : null;

    private static JsonNode? Convert(FormComponent c, string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        return ComponentTypes.IsNumber(c.Type) ? Round(c, Values.Decimal(JsonValue.Create(s))) : JsonValue.Create(s);
    }

    /// <summary>一個計算欄位用到哪些欄位（表格欄位只取表格代號）。</summary>
    public static IEnumerable<string> Uses(FormComponent c)
    {
        if (c.Props?.SumFrom is { Length: > 0 } sum) return [sum.Split('.')[0]];
        if (c.Props?.Calc is not { } calc) return [];
        switch (calc.Kind)
        {
            case CalcKind.Formula:
                try { return Formula.Parse(calc.Expr).Fields.Select(f => f.Split('.')[0]); } catch (FormatException) { return []; }
            case CalcKind.When: return (calc.Cases ?? []).SelectMany(x => Conditions.Leaves(x.When)).Select(l => l.Field);
            default: return new[] { calc.From, calc.TypeKey, calc.Of }.OfType<string>().Where(x => x.Length > 0);
        }
    }

    public static IEnumerable<(string Code, string Message)> CheckSetup(FormComponent c, string name, IReadOnlyDictionary<string, FormComponent> fields)
    {
        bool Column(string path) => path.Split('.') is [var t, var col] && fields.TryGetValue(t, out var table) && (table.Columns ?? []).Any(x => x.Key == col && ComponentTypes.IsNumber(x.Type));
        if (c.Props?.SumFrom is { Length: > 0 } from && !Column(from)) yield return ("bad-sum", L.T($"「{name}」要加總的表格欄位「{from}」不存在。"));
        if (c.Props?.Calc is not { } calc) yield break;
        bool Is(string? key, params string[] types) => key is not null && fields.TryGetValue(key, out var f) && types.Contains(f.Type);
        var bad = "bad-calc";
        switch (calc.Kind)
        {
            case CalcKind.Duration:
                if (!Is(calc.From, "daterange", "period")) yield return (bad, L.T($"「{name}」還沒選要計算哪個期間。"));
                if (calc.TypeKey is { Length: > 0 } && !Is(calc.TypeKey, "leavetype")) yield return (bad, L.T($"「{name}」用到的假別欄位不存在。"));
                if (!ComponentTypes.IsNumber(c.Type)) yield return (bad, L.T($"「{name}」算出來是數字，請改用數字欄位。"));
                break;
            case CalcKind.Balance:
                if (!Is(calc.TypeKey, "leavetype")) yield return (bad, L.T($"「{name}」還沒選假別欄位。"));
                break;
            case CalcKind.Lookup:
                if (string.IsNullOrEmpty(calc.Field)) yield return (bad, L.T($"「{name}」還沒選要帶出什麼資料。"));
                if (!string.IsNullOrEmpty(calc.Of) && !Is(calc.Of, "employee")) yield return (bad, L.T($"「{name}」用到的員工欄位不存在。"));
                break;
            case CalcKind.When:
                if (calc.Cases is not { Count: > 0 }) yield return (bad, L.T($"「{name}」還沒設定條件。"));
                foreach (var f in Uses(c).Distinct().Where(f => !fields.ContainsKey(f))) yield return (bad, L.T($"「{name}」的計算條件用到不存在的欄位「{f}」。"));
                break;
            case CalcKind.Formula:
                string? problem = null;
                HashSet<string> used = [];
                try { used = Formula.Parse(calc.Expr).Fields; } catch (FormatException e) { problem = e.Message; }
                if (problem is not null) yield return (bad, L.T($"「{name}」的算式有問題：{problem}。"));
                foreach (var f in used)
                    if (f.Contains('.') ? !Column(f) : !fields.TryGetValue(f, out var x) || !(ComponentTypes.IsNumber(x.Type) || x.Type is "select" or "radio"))
                        yield return (bad, L.T($"「{name}」的算式用到「{f}」，但沒有這個數字欄位。"));
                break;
        }
    }

    /// <summary>互相等對方結果的計算欄位。</summary>
    public static IEnumerable<FormComponent> Cycles(IReadOnlyDictionary<string, FormComponent> fields)
    {
        bool Reaches(string from, string target, HashSet<string> seen) =>
            fields.TryGetValue(from, out var c) && Uses(c).Any(u => u == target || (seen.Add(u) && Reaches(u, target, seen)));
        return fields.Where(f => IsCalculated(f.Value) && Reaches(f.Key, f.Key, [])).Select(f => f.Value);
    }
}
