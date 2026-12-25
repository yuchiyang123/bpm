using System.Text;
using System.Text.Json;
using Bpm.Api.Company;
using Bpm.Api.Files;
using Bpm.Api.Identity;

namespace Bpm.Api.Import;

public static class ImportEndpoints
{
    public static void MapImport(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/import").AddEndpointFilter(async (ctx, next) =>
        {
            var services = ctx.HttpContext.RequestServices;
            if (!services.GetRequiredService<ICurrentUser>().IsHr()) throw AppException.Forbidden(L.T("只有人資可以匯入公司資料。"));
            services.GetRequiredService<Features>().Require(Features.Import);
            return await next(ctx);
        });

        // 同一個檔案送幾次都可以：commit 是 false 只檢查和預覽，true 才寫入
        g.MapPost("/{kind}", async (string kind, bool? commit, IFormFile file, HttpRequest req, Importer importer, StorageOptions o, CancellationToken ct) =>
        {
            if (file.Length == 0) throw AppException.Invalid(L.T("檔案是空的。"));
            if (file.Length > o.MaxFileMb * 1024L * 1024) throw AppException.Invalid(L.T($"檔案不能超過 {o.MaxFileMb} MB。"));
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            MappingBody? mapping = null;
            if (req.Form["mapping"].ToString() is { Length: > 0 } text)
                try { mapping = Json.Read<MappingBody>(text) ?? throw new JsonException(); } catch (JsonException) { throw AppException.Invalid(L.T("欄位對應的格式不對。")); }
            return await importer.RunAsync(kind, file.FileName, buffer.ToArray(), mapping, commit == true, ct);
        }).DisableAntiforgery();

        g.MapGet("/{kind}/template", (string kind) =>
        {
            if (!Importer.Kinds.TryGetValue(kind, out var def)) throw AppException.NotFound(L.T("這種匯入"));
            var csv = $"{string.Join(',', def.Fields.Select(f => L.T(f.Name)))}\r\n{string.Join(',', def.Fields.Select(f => f.Example))}\r\n";
            // 加 BOM，Excel 打開才不會亂碼
            return Results.File([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(csv)], "text/csv", L.T($"{def.Name}匯入範本.csv"));
        });
    }
}
