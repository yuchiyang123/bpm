using System.Text.Json.Nodes;
using Bpm.Api.Cases;
using Bpm.Api.Data;
using Bpm.Api.Components;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Files;

public sealed class StorageOptions
{
    public string Root { get; set; } = "../data";
    public int MaxFileMb { get; set; } = 10;
    /// <summary>所有附件加起來的上限，避免把伺服器硬碟塞滿。</summary>
    public int TotalMb { get; set; } = 1024;
    public string[] Extensions { get; set; } = ["pdf", "png", "jpg", "jpeg", "webp", "gif", "txt", "csv", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "odt", "ods", "zip"];
    public string FilesPath => Path.Combine(Root, "files");
}

public static class FileEndpoints
{
    public static void MapFiles(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/files/limits", (StorageOptions o) => new { o.MaxFileMb, o.Extensions });

        app.MapPost("/api/files", async (IFormFile file, BpmDb db, StorageOptions o, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var name = Path.GetFileName(file.FileName.Replace('\\', '/'));
            name = string.Concat(name.Where(ch => !char.IsControl(ch)));
            var ext = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
            if (!o.Extensions.Contains(ext)) throw AppException.Invalid(L.T($"不接受 .{ext} 檔案。可以上傳：{string.Join(L.T("、"), o.Extensions)}"));
            if (file.Length == 0) throw AppException.Invalid(L.T("檔案是空的。"));
            if (file.Length > o.MaxFileMb * 1024L * 1024) throw AppException.Invalid(L.T($"檔案不能超過 {o.MaxFileMb} MB。"));
            if (!await MatchesTypeAsync(file, ext, ct)) throw AppException.Invalid(L.T($"「{name}」的內容和副檔名不符。"));
            if (await db.Files.SumAsync(f => f.Size, ct) + file.Length > o.TotalMb * 1024L * 1024) throw new AppException(507, L.T("附件空間已滿，請聯絡管理員。"));

            // 磁碟上的檔名用自己產生的 id，不用使用者給的名字
            var stored = new StoredFile { Id = Guid.NewGuid(), Name = name.Length > 200 ? name[..150] + "." + ext : name, Size = file.Length, UploaderId = me.Id, UploadedAt = clock.GetUtcNow().UtcDateTime };
            Directory.CreateDirectory(o.FilesPath);
            await using (var target = File.Create(Path.Combine(o.FilesPath, stored.Id.ToString("N")))) await file.CopyToAsync(target, ct);
            db.Files.Add(stored);
            await db.SaveChangesAsync(ct);
            return new FileRef(stored.Id, stored.Name, stored.Size);
        }).DisableAntiforgery();

        app.MapGet("/api/files/{id:guid}", async (Guid id, BpmDb db, StorageOptions o, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var file = await db.Files.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);
            var allowed = file is not null && file.UploaderId == me.Id;
            if (file?.CaseId is { } caseId)
            {
                var access = await Access.LoadAsync(db, me, clock, ct);
                var c = await access.Visible(db.Cases.AsNoTracking().Include(x => x.FormVersion).Include(x => x.Nodes).ThenInclude(n => n.Signers)).FirstOrDefaultAsync(x => x.Id == caseId, ct);
                allowed = c is not null && (allowed || Redaction.For(Json.Read<FormSchema>(c.FormVersion.SchemaJson), c, access).CanSeeFile(Json.Read<JsonObject>(c.DataJson), id)
                    || await db.CaseEvents.AnyAsync(e => e.CaseId == caseId && e.FilesJson != null && e.FilesJson.Contains(id.ToString()), ct));
            }
            var path = Path.Combine(Path.GetFullPath(o.FilesPath), id.ToString("N"));
            if (!allowed || !File.Exists(path)) throw AppException.NotFound(L.T("這個檔案"));
            // 給檔名就會是 Content-Disposition: attachment，瀏覽器不會直接打開
            return Results.File(path, "application/octet-stream", file!.Name);
        });
    }

    /// <summary>有固定開頭的格式要對得上，避免把別的東西改副檔名傳上來。</summary>
    private static async Task<bool> MatchesTypeAsync(IFormFile file, string ext, CancellationToken ct)
    {
        byte[][] magics = ext switch
        {
            "pdf" => ["%PDF"u8.ToArray()],
            "png" => [[0x89, 0x50, 0x4E, 0x47]],
            "jpg" or "jpeg" => [[0xFF, 0xD8, 0xFF]],
            "gif" => ["GIF8"u8.ToArray()],
            "webp" => ["RIFF"u8.ToArray()],
            "docx" or "xlsx" or "pptx" or "odt" or "ods" or "zip" => [[0x50, 0x4B]],
            "doc" or "xls" or "ppt" => [[0xD0, 0xCF, 0x11, 0xE0]],
            _ => [],
        };
        if (magics.Length == 0) return true;
        var head = new byte[8];
        await using var s = file.OpenReadStream();
        var n = await s.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        return magics.Any(m => n >= m.Length && head.AsSpan(0, m.Length).SequenceEqual(m));
    }
}
