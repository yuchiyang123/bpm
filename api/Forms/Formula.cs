using System.Globalization;

namespace Bpm.Api.Forms;

/// <summary>
/// 計算欄位的算式：+ - * / 括號、欄位代號、SUM(表格.欄位)、MIN、MAX、ROUND(值, 位數)、ABS、CEIL、FLOOR。
/// 有欄位還沒填、除以零、數字太大時，結果是空白。
/// </summary>
public sealed class Formula
{
    private delegate decimal? Node(Func<string, decimal?> get);

    private static readonly Dictionary<string, (int Min, int Max)> Functions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SUM"] = (1, 1), ["MIN"] = (1, 20), ["MAX"] = (1, 20), ["ROUND"] = (1, 2), ["ABS"] = (1, 1), ["CEIL"] = (1, 1), ["FLOOR"] = (1, 1),
    };

    private readonly string _s;
    private readonly Node _root;
    private int _i;
    private int _depth;

    /// <summary>用到的欄位；SUM 的是「表格.欄位」。</summary>
    public HashSet<string> Fields { get; } = [];

    private Formula(string s)
    {
        _s = s;
        _root = Sum();
        if (Peek() != '\0') throw new FormatException(L.T($"看不懂「{_s[_i..]}」"));
    }

    public static Formula Parse(string? s) =>
        string.IsNullOrWhiteSpace(s) ? throw new FormatException(L.T("算式是空的")) : s.Length > 500 ? throw new FormatException(L.T("算式太長")) : new(s);

    public decimal? Evaluate(Func<string, decimal?> get)
    {
        try { return _root(get); } catch (Exception e) when (e is OverflowException or DivideByZeroException) { return null; }
    }

    private char Peek()
    {
        while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
        return _i < _s.Length ? _s[_i] switch { '（' => '(', '）' => ')', '，' => ',', '×' => '*', '÷' => '/', '＋' => '+', '－' or '−' => '-', var c => c } : '\0';
    }

    private bool Take(char c)
    {
        if (Peek() != c) return false;
        _i++;
        return true;
    }

    private Node Sum()
    {
        if (++_depth > 40) throw new FormatException(L.T("括號太多層"));
        var left = Product();
        while (Peek() is '+' or '-')
        {
            var plus = Peek() == '+';
            _i++;
            var (a, b) = (left, Product());
            left = g => a(g) is { } x && b(g) is { } y ? plus ? x + y : x - y : null;
        }
        _depth--;
        return left;
    }

    private Node Product()
    {
        var left = Unary();
        while (Peek() is '*' or '/')
        {
            var times = Peek() == '*';
            _i++;
            var (a, b) = (left, Unary());
            left = g => a(g) is { } x && b(g) is { } y ? times ? x * y : x / y : null;
        }
        return left;
    }

    private Node Unary()
    {
        var negative = false;
        while (Take('-')) negative = !negative;
        var a = Atom();
        return negative ? g => -a(g) : a;
    }

    private Node Atom()
    {
        if (Take('('))
        {
            var inner = Sum();
            return Take(')') ? inner : throw new FormatException(L.T("少了右括號"));
        }
        var c = Peek();
        var start = _i;
        if (char.IsAsciiDigit(c) || c == '.')
        {
            while (_i < _s.Length && (char.IsAsciiDigit(_s[_i]) || _s[_i] == '.')) _i++;
            return decimal.TryParse(_s[start.._i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? _ => n : throw new FormatException(L.T($"「{_s[start.._i]}」不是數字"));
        }
        if (!char.IsLetter(c) && c != '_') throw new FormatException(c == '\0' ? L.T("算式還沒寫完") : L.T($"看不懂「{c}」"));
        while (_i < _s.Length && (char.IsLetterOrDigit(_s[_i]) || _s[_i] is '_' or '.')) _i++;
        var name = _s[start.._i];
        if (Peek() == '(' && Functions.TryGetValue(name, out var count)) return Call(name.ToUpperInvariant(), count.Min, count.Max);
        if (name.Contains('.')) throw new FormatException(L.T($"表格欄位要用 SUM({name})"));
        Fields.Add(name);
        return g => g(name);
    }

    private Node Call(string name, int min, int max)
    {
        Take('(');
        if (name == "SUM")
        {
            Peek();
            var end = _s.IndexOfAny([')', '）'], _i);
            if (end < 0) throw new FormatException(L.T("少了右括號"));
            var column = _s[_i..end].Trim();
            _i = end + 1;
            if (column.Count(x => x == '.') != 1) throw new FormatException(L.T("SUM 裡面要寫「表格.欄位」"));
            Fields.Add(column);
            return g => g(column);
        }
        var args = new List<Node>();
        do args.Add(Sum()); while (Take(','));
        if (!Take(')')) throw new FormatException(L.T("少了右括號"));
        if (args.Count < min || args.Count > max) throw new FormatException(L.T($"{name} 的參數數量不對"));
        return g =>
        {
            var v = args.Select(a => a(g)).ToList();
            if (v.Any(x => x is null)) return null;
            return name switch
            {
                "MIN" => v.Min(), "MAX" => v.Max(), "ABS" => Math.Abs(v[0]!.Value), "CEIL" => Math.Ceiling(v[0]!.Value), "FLOOR" => Math.Floor(v[0]!.Value),
                _ => Math.Round(v[0]!.Value, (int)Math.Clamp(v.ElementAtOrDefault(1) ?? 0, 0, 12), MidpointRounding.AwayFromZero),
            };
        };
    }
}
