using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Bpm.Api.Forms;

namespace Bpm.Api.Components;

public partial class TextModule : ComponentModule
{
    public override string Type => "text";
    public override bool Mappable => true;

    public override string? Check(FormComponent c, JsonNode v)
    {
        var (s, r) = (v.ToString(), c.Rules ?? new());
        if (r.MinLength is { } min && s.Length < min) return L.T($"至少 {min} 個字");
        if (r.MaxLength is { } max && s.Length > max) return L.T($"最多 {max} 個字");
        return r.Format switch
        {
            "email" => Email().IsMatch(s) ? null : L.T("Email 格式不對"),
            "phone" => Phone().IsMatch(s) ? null : L.T("電話格式不對"),
            "url" => Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? null : L.T("網址格式不對"),
            "taxId" => TaxId().IsMatch(s) ? null : L.T("統一編號是 8 位數字"),
            "custom" when r.Pattern is { Length: > 0 } p => Matches(p, s) ? null : r.PatternMessage is { Length: > 0 } m ? m : L.T("格式不對"),
            _ => null,
        };
    }

    public override IEnumerable<(string, string)> CheckSetup(FormComponent c, string name)
    {
        if (c.Rules is { Format: "custom", Pattern: { Length: > 0 } p } && !IsRegex(p)) yield return ("bad-pattern", L.T($"「{name}」的格式規則不是正確的正規表示式。"));
    }

    private static bool Matches(string pattern, string s)
    {
        try { return Regex.IsMatch(s, $"^(?:{pattern})$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
        catch (Exception e) when (e is RegexMatchTimeoutException or ArgumentException) { return false; }
    }

    private static bool IsRegex(string p)
    {
        try { _ = new Regex(p); return true; } catch (ArgumentException) { return false; }
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")] private static partial Regex Email();
    [GeneratedRegex(@"^[+0-9][0-9\-() #]{5,19}$")] private static partial Regex Phone();
    [GeneratedRegex(@"^[0-9]{8}$")] private static partial Regex TaxId();
}

public sealed class TextareaModule : TextModule
{
    public override string Type => "textarea";
}
