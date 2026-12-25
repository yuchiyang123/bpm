using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bpm.Api;

public static class Json
{
    public static readonly JsonSerializerOptions Options = Configure(new(JsonSerializerDefaults.Web));

    public static JsonSerializerOptions Configure(JsonSerializerOptions o)
    {
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        o.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        o.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping; // 中文直接存，資料庫才看得懂
        return o;
    }

    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)!;
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
}

/// <summary>可以直接告訴使用者的錯誤。</summary>
public sealed class AppException(int status, string message, IReadOnlyDictionary<string, string>? errors = null) : Exception(message)
{
    public int Status { get; } = status;
    public IReadOnlyDictionary<string, string>? Errors { get; } = errors;

    /// <summary>一定要有的內容沒送來。</summary>
    public static T Need<T>(T? value) where T : class => value ?? throw new AppException(400, L.T("內容格式不對。"));
    public static AppException NotFound(string what) => new(404, L.T($"找不到{what}"));
    public static AppException Forbidden(string message) => new(403, message);
    public static AppException Conflict(string message) => new(409, message);
    public static AppException Invalid(string message, IReadOnlyDictionary<string, string>? errors = null) => new(422, message, errors);
}
