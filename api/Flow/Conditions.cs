using System.Globalization;

namespace Bpm.Api.Flow;

/// <summary>
/// 條件判斷，規則和主站的 flowSimulator.ts 相同：
/// = 和 != 比字串；大小比較照 JavaScript 的 Number() 轉換（空白是 0，轉不成數字則一律不成立）。
/// </summary>
public static class Conditions
{
    public static bool Evaluate(ConditionGroup? group, Func<string, string> get)
        => Evaluate(group, get, static _ => true) ?? false;

    /// <summary>
    /// 三值判斷：欄位還沒有定案（isSettled 為 false）時回傳 null，代表「可能成立」。
    /// 匯合點用它判斷某條分支還有沒有機會走過來。
    /// </summary>
    public static bool? Evaluate(ConditionGroup? group, Func<string, string> get, Func<string, bool> isSettled)
    {
        if (group is null) return true;
        var results = (group.Leaves ?? [])
            .Select(l => isSettled(l.Field) ? EvaluateLeaf(l, get(l.Field)) : (bool?)null)
            .Concat((group.Groups ?? []).Select(g => Evaluate(g, get, isSettled)))
            .ToList();
        if (results.Count == 0) return true;

        var decisive = group.Operator != "AND"; // AND 遇到 false 就定案，OR 遇到 true 就定案
        if (results.Contains(decisive)) return decisive;
        return results.Contains(null) ? null : !decisive;
    }

    private static bool EvaluateLeaf(ConditionLeaf leaf, string actual) => leaf.Op switch
    {
        "=" => actual == leaf.Value,
        "!=" => actual != leaf.Value,
        ">" => ToNumber(actual) > ToNumber(leaf.Value),
        ">=" => ToNumber(actual) >= ToNumber(leaf.Value),
        "<" => ToNumber(actual) < ToNumber(leaf.Value),
        "<=" => ToNumber(actual) <= ToNumber(leaf.Value),
        _ => false,
    };

    public static double ToNumber(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return 0;
        if (s.Length > 2 && s[0] == '0' && s[1] is 'x' or 'X')
            return ulong.TryParse(s.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex) ? hex : double.NaN;
        return double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out var d) ? d : double.NaN;
    }

    public static IEnumerable<ConditionLeaf> Leaves(ConditionGroup? group) => group is null
        ? []
        : (group.Leaves ?? []).Concat((group.Groups ?? []).SelectMany(Leaves));

    public static bool IsNumericOp(string op) => op is ">" or ">=" or "<" or "<=";

    /// <summary>給人看的條件，例如「申請金額 ≥ 500000 且 幣別 ≠ TWD」。</summary>
    public static string Describe(ConditionGroup? group)
    {
        if (group is null) return L.T("無條件");
        var parts = (group.Leaves ?? []).Select(l => $"{l.Field} {Symbol(l.Op)} {Show(l.Value)}")
            .Concat((group.Groups ?? []).Select(g => (g.Leaves?.Count ?? 0) + (g.Groups?.Count ?? 0) > 1 ? $"（{Describe(g)}）" : Describe(g)))
            .ToList();
        return parts.Count == 0 ? L.T("無條件") : string.Join(group.Operator == "AND" ? L.T(" 且 ") : L.T(" 或 "), parts);
    }

    public static string Show(string value) => value.Length == 0 ? L.T("（空白）") : value;

    private static string Symbol(string op) => op switch { "!=" => "≠", ">=" => "≥", "<=" => "≤", _ => op };
}
