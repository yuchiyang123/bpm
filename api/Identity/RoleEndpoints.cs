using Bpm.Api.Data;
using Bpm.Api.Flow;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Identity;

/// <param name="Add">員工編號。</param>
/// <param name="Remove">登入帳號。</param>
public sealed record RolePeopleBody(List<string>? Add, List<string>? Remove);

public static class RoleEndpoints
{
    /// <summary>設定誰有哪些角色。人資不行，不然可以把自己變成流程管理員。</summary>
    public static void MapRoles(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/role-members").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetRequiredService<ICurrentUser>().IsDesigner() ? await next(ctx) : throw AppException.Forbidden(L.T("只有流程管理員可以設定角色。")));

        g.MapGet("/", async (BpmDb db, RoleBook book, RoleDirectory roles, CancellationToken ct) =>
        {
            var people = (await book.PeopleAsync(ct)).ToLookup(p => p.RoleId);
            var waiting = await db.CaseNodes.Where(n => n.State == NodeState.Waiting && n.AssigneeId == null && n.RoleId != null && (n.Case.Status == CaseStatus.Running || n.Case.Status == CaseStatus.Stuck))
                .GroupBy(n => n.RoleId!).Select(x => new { x.Key, Count = x.Select(n => n.CaseId).Distinct().Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
            return new
            {
                Roles = roles.All.Select(r => new { r.Id, Name = L.T(r.Name), Waiting = waiting.GetValueOrDefault(r.Id), People = people[r.Id].Select(p => new { p.UserId, p.Name, p.EmployeeId, p.Department, p.Active, p.Fixed }) }),
                Changes = (await db.RoleChanges.AsNoTracking().OrderByDescending(c => c.Id).Take(50).ToListAsync(ct)).Select(c => new { c.Id, c.At, c.ByName, c.Name, c.UserId, Role = roles.NameOf(c.RoleId), c.Added }),
            };
        });

        // 只送要加和要移除的人，兩個人同時改同一個角色才不會互相蓋掉
        g.MapPut("/{roleId}", async (string roleId, RolePeopleBody body, BpmDb db, RoleBook book, RoleDirectory roles, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            if (!roles.Ids.Contains(roleId)) throw AppException.NotFound(L.T("這個角色"));
            var (add, remove) = ((body.Add ?? []).Distinct().ToList(), (body.Remove ?? []).Distinct().ToList());
            if (add.Count + remove.Count > 500) throw AppException.Invalid(L.T("一次最多改 500 人。"));
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var now = clock.GetUtcNow().UtcDateTime;
            var had = await db.RoleGrants.Where(x => x.RoleId == roleId).ToDictionaryAsync(x => x.UserId, ct);
            var staff = await db.Employees.AsNoTracking().Where(e => add.Contains(e.Id) && e.Active && e.UserId != "").ToListAsync(ct);
            if (staff.Count != add.Count) throw AppException.Invalid(L.T("要加的人不在員工名單裡，或已經離職。"));
            foreach (var e in staff.Where(e => !had.ContainsKey(e.UserId))) book.Set(roleId, e.UserId, e.Name, true, me, now);
            var names = await db.Employees.Where(e => remove.Contains(e.UserId)).ToDictionaryAsync(e => e.UserId, e => e.Name, ct);
            foreach (var u in remove.Where(had.ContainsKey)) book.Set(roleId, u, names.GetValueOrDefault(u) ?? had[u].Name, false, me, now);
            await db.SaveChangesAsync(ct);
            if (roleId == CurrentUserExtensions.Designer && !(await book.LoadAsync(ct)).ContainsKey(roleId)) throw AppException.Invalid(L.T("至少要留一位流程管理員。"));
            await tx.CommitAsync(ct);
            return Results.NoContent();
        });
    }
}
