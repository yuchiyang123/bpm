using System.Text.Json.Nodes;
using Bpm.Api.Forms;

namespace Bpm.Api.Components;

public sealed class DateModule : ComponentModule
{
    public override string Type => "date";
    public override bool Mappable => true;
    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source) => Values.Date(v) is { } d ? JsonValue.Create(d) : null;
    public override string? Check(FormComponent c, JsonNode v) => Values.CheckDate(c.Rules, v.ToString());
}

public sealed class TimeModule : ComponentModule
{
    public override string Type => "time";
    public override bool Mappable => true;
    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source) => Values.Time(v) is { } t ? JsonValue.Create(t) : null;
}

public sealed class DateRangeModule : ComponentModule
{
    public override string Type => "daterange";

    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source)
    {
        if (v is null) return null;
        if (v is not JsonObject range) throw new FormatException(L.T("格式不對"));
        var (start, end) = (Values.Date(range["start"]), Values.Date(range["end"]));
        return start is null && end is null ? null : new JsonObject { ["start"] = start, ["end"] = end };
    }

    public override string? Check(FormComponent c, JsonNode v) => CheckRange(c, v);

    internal static string? CheckRange(FormComponent c, JsonNode v)
    {
        var (start, end) = (v["start"]?.ToString(), v["end"]?.ToString());
        if (start is null || end is null) return L.T("起訖日期都要填");
        return string.CompareOrdinal(start, end) > 0 ? L.T("結束日期不能早於開始日期") : Values.CheckDate(c.Rules, start) ?? Values.CheckDate(c.Rules, end);
    }
}

/// <summary>起訖日期，可以再指定幾點到幾點。沒指定時間就是整個班。</summary>
public sealed class PeriodModule : ComponentModule
{
    public override string Type => "period";
    public override string? Feature => Company.Features.Calendar;

    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source)
    {
        if (v is null) return null;
        if (v is not JsonObject p) throw new FormatException(L.T("格式不對"));
        var (start, end) = (Values.Date(p["start"]), Values.Date(p["end"]));
        return start is null && end is null ? null
            : new JsonObject { ["start"] = start, ["startTime"] = Values.Time(p["startTime"]), ["end"] = end, ["endTime"] = Values.Time(p["endTime"]) };
    }

    public override string? Check(FormComponent c, JsonNode v)
    {
        if (DateRangeModule.CheckRange(c, v) is { } m) return m;
        var (from, to) = (v["startTime"]?.ToString(), v["endTime"]?.ToString());
        return v["start"]!.ToString() == v["end"]!.ToString() && from is not null && to is not null && string.CompareOrdinal(from, to) >= 0 ? L.T("結束時間要晚於開始時間") : null;
    }
}
