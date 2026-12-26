using System.Text.Json;
using Bpm.Api;
using Bpm.Api.Cases;
using Bpm.Api.Company;
using Bpm.Api.Data;
using Bpm.Api.Files;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Bpm.Api.Import;
using Bpm.Api.Mail;
using Bpm.Api.Seed;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

var storage = config.GetSection("Storage").Get<StorageOptions>() ?? new();
storage.Root = Path.GetFullPath(storage.Root, builder.Environment.ContentRootPath);
Directory.CreateDirectory(storage.Root);
builder.Services.AddSingleton(storage);
var maxBody = (storage.MaxFileMb + 1) * 1024L * 1024;
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = maxBody);
builder.WebHost.UseSockets(o => o.Backlog = 4096); // 早上九點一起打開時，連線先排隊，不要直接拒絕
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxBody);

builder.Services.AddSingleton<WriteQueue>();
builder.Services.AddSingleton(s => new Connections(Path.Combine(storage.Root, "bpm.db"), s.GetRequiredService<WriteQueue>()));
builder.Services.AddScoped<Connections.Lease>();
builder.Services.AddDbContext<BpmDb>((s, o) => o.UseSqlite(s.GetRequiredService<Connections.Lease>().Connection).AddInterceptors(s.GetRequiredService<WriteQueue>()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RoleDirectory>();
builder.Services.AddScoped<RoleBook>();
builder.Services.AddSingleton<Features>();
builder.Services.AddScoped<CaseService>();
builder.Services.AddScoped<Importer>();
builder.Services.AddMail(config);
builder.Services.AddHostedService<Leavers>();
builder.Services.AddSingleton(s => new PresenceBoard(s.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, s.GetRequiredService<ILogger<PresenceBoard>>()));
builder.Services.AddHostedService(s => s.GetRequiredService<PresenceBoard>());
builder.Services.AddHttpClient<FlowSource>(c =>
{
    c.BaseAddress = new Uri(config["FlowApi:BaseUrl"]!);
    c.Timeout = TimeSpan.FromSeconds(8);
});
builder.Services.ConfigureHttpJsonOptions(o => Json.Configure(o.SerializerOptions));
builder.Services.AddProblemDetails();

// 登入方式只在這裡決定。接 Mini-SSO 時加一個 case，註冊自己的 ICurrentUser。
var authMode = config["Auth:Mode"];
switch (authMode)
{
    case DevSwitch.Mode: builder.Services.AddDevSwitch(); break;
    default: builder.Services.AddScoped<ICurrentUser, NobodyCurrentUser>(); break;
}
builder.Services.TryAddScoped<IRoleMembers>(s => s.GetRequiredService<RoleBook>());

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<BpmDb>();
    await db.Database.MigrateAsync();
    await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
    await db.Database.ExecuteSqlRawAsync("PRAGMA optimize=0x10002;"); // 更新資料分布的統計，SQLite 才挑得到對的索引
    var demo = config.GetValue("Seed:Demo", false);
    await CompanySeed.EnsureAsync(db, demo, TimeProvider.System);
    if (authMode == DevSwitch.Mode) await DevSwitch.SeedRolesAsync(db);
    if (demo) await DemoForm.EnsureAsync(db, scope.ServiceProvider.GetRequiredService<RoleDirectory>(), scope.ServiceProvider.GetRequiredService<Features>());
}
if (authMode == DevSwitch.Mode) app.Logger.LogWarning("角色切換已啟用：任何人都能選擇身分，只能用來測試。");

await using (var scope = app.Services.CreateAsyncScope()) await Translate.LoadAsync(scope.ServiceProvider.GetRequiredService<BpmDb>());

app.Use(async (ctx, next) =>
{
    L.Lang = ctx.Request.Headers["X-Lang"].ToString();
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers.XFrameOptions = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "same-origin";
    try { await next(ctx); }
    catch (Exception e) when (e is AppException or BadHttpRequestException or DbUpdateException && !ctx.Response.HasStarted)
    {
        var (status, message, errors) = e is AppException a ? (a.Status, a.Message, a.Errors)
            : e is BadHttpRequestException b ? (b.StatusCode, e.InnerException is JsonException ? L.T("內容格式不對。") : L.T("請求格式不對。"), null)
            : (409, L.T("剛好有人同時在改同一筆資料，請重新整理再試一次。"), null);
        if (e is DbUpdateException) app.Logger.LogError(e, "存檔失敗");
        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(new { message, errors }, Json.Options);
    }
});

app.UseDefaultFiles(new DefaultFilesOptions { RedirectToAppendTrailingSlash = false });
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c =>
    {
        // _nuxt 底下的檔名帶雜湊，可以永久快取；其他每次確認
        var path = c.Context.Request.Path.Value ?? "";
        c.Context.Response.Headers.CacheControl = path.StartsWith("/_nuxt/") || path.StartsWith("/fonts/") || path.StartsWith("/_fonts/")
            ? "public, max-age=31536000, immutable" : "no-cache";
    },
});

app.MapGet("/healthz", async (BpmDb db) => await db.Database.CanConnectAsync() ? Results.Ok("ok") : Results.StatusCode(503));

var api = app.MapGroup("").AddEndpointFilter(async (ctx, next) =>
{
    var me = ctx.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
    if (!me.IsAuthenticated) throw new AppException(401, L.T("請先登入。"));
    ctx.HttpContext.RequestServices.GetRequiredService<PresenceBoard>().Touch(me.Id);
    return await next(ctx);
});
api.MapForms();
api.MapOwnFlows();
api.MapCases();
api.MapCalc();
api.MapCompany();
api.MapImport();
api.MapFiles();
api.MapWords();
api.MapMail();
api.MapRoles();
api.MapGet("/api/roles", (RoleDirectory roles) => Approvers.All.Select(a => new { a.Id, Name = L.T(a.Name) }).Concat(roles.All.Select(r => new { r.Id, Name = L.T(r.Name) })));

// 不用登入就能問：目前是誰、要不要顯示角色切換
app.MapGet("/api/me", (ICurrentUser me, Features features) => new { me.IsAuthenticated, me.Id, me.Name, me.Roles, IsDesigner = me.IsDesigner(), IsHr = me.IsHr(), Features = features.On, DevSwitch = authMode == DevSwitch.Mode });
if (authMode == DevSwitch.Mode) app.MapDevSwitch();

app.MapFallback("/api/{**rest}", () => Results.Json(new { message = L.T("沒有這個 API") }, statusCode: 404));
app.MapFallbackToFile("index.html", new StaticFileOptions { OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache" });

app.Run();

public partial class Program;
