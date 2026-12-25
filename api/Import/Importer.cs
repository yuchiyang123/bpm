using System.Text.Json.Nodes;
using Bpm.Api.Cases;
using Bpm.Api.Company;
using Bpm.Api.Data;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Import;

public sealed record ImportField(string Key, string Name, bool Required, string[] Aliases, string Example);
/// <param name="Columns">系統欄位 → 檔案的欄位名稱。</param>
/// <param name="Custom">對不到、但要留下來當自訂欄位的檔案欄位。只有員工可以。</param>
public sealed record MappingBody(Dictionary<string, string> Columns, List<string>? Custom);
public sealed record ImportError(int Row, string? Column, string Message);
public sealed record ImportPreview(int Row, string Action, List<string> Cells);
public sealed record ImportResult(List<string> Headers, int HeaderRow, List<ImportField> Fields, MappingBody Mapping, bool Remembered,
    int Total, int Added, int Updated, int Same, int ErrorCount, List<ImportError> Errors, List<string> PreviewColumns, List<ImportPreview> Preview, bool Committed);

/// <summary>公司資料匯入：對應欄位 → 清洗 → 檢查 → 預覽 → 匯入。有任何錯誤就整批都不寫。</summary>
public sealed class Importer(BpmDb db, CaseService cases, ICurrentUser me, TimeProvider clock)
{
    private static readonly string[] EmployeeNames = ["員工編號", "工號", "員編", "員工代號", "員工工號", "編號", "empid", "employeeid", "empno", "staffid"];

    public static readonly Dictionary<string, (string Name, List<ImportField> Fields)> Kinds = new()
    {
        ["employees"] = ("員工", [
            new("id", "員工編號", true, EmployeeNames, "A001"),
            new("name", "姓名", true, ["員工姓名", "中文姓名", "名字", "name", "fullname"], "王小明"),
            new("department", "部門", false, ["單位", "所屬部門", "部門名稱", "所屬單位", "department", "dept"], "業務部"),
            new("title", "職稱", false, ["職務", "職位", "職務名稱", "title", "position"], "專員"),
            new("manager", "直屬主管", false, ["主管", "主管編號", "主管工號", "主管姓名", "直屬主管編號", "直屬主管工號", "直屬主管姓名", "上級主管", "manager", "managerid"], "A000"),
            new("delegate", "簽核代理人", false, ["代理人", "代理人編號", "代理人工號", "職務代理人", "delegate"], ""),
            new("hireDate", "到職日", false, ["到職日期", "入職日", "入職日期", "報到日", "報到日期", "hiredate", "startdate"], "113/3/1"),
            new("email", "Email", false, ["電子郵件", "信箱", "公司信箱", "電子信箱", "mail"], "ming@example.com"),
            new("userId", "登入帳號", false, ["帳號", "使用者帳號", "ad帳號", "account", "userid", "username"], ""),
            new("shift", "固定班別", false, ["班別", "預設班別", "shift"], ""),
            new("status", "在職狀態", false, ["狀態", "是否在職", "在職", "任職狀態", "status"], "在職"),
        ]),
        ["calendar"] = ("假日", [
            new("date", "日期", true, ["西元日期", "date"], "2027-01-01"),
            new("off", "是否放假", true, ["放假", "是否休假", "isholiday"], "2"),
            new("name", "名稱", false, ["備註", "說明", "假日名稱", "description"], "開國紀念日"),
        ]),
        ["roster"] = ("班表", [
            new("employee", "員工編號", true, [.. EmployeeNames, "員工", "姓名"], "A001"),
            new("date", "日期", true, ["班表日期", "上班日期", "date"], "2027-01-04"),
            new("shift", "班別", true, ["班次", "班別代號", "shift"], "N"),
        ]),
        ["grants"] = ("假別額度", [
            new("employee", "員工編號", true, [.. EmployeeNames, "員工", "姓名"], "A001"),
            new("type", "假別", true, ["假別名稱", "休假類別", "leavetype"], "特休"),
            new("days", "天數", true, ["額度", "可休天數", "剩餘天數", "days"], "7"),
            new("from", "生效日", false, ["開始日", "起始日", "起算日"], "2027-01-01"),
            new("to", "到期日", false, ["截止日", "結束日", "有效期限"], "2027-12-31"),
            new("note", "備註", false, ["說明", "note"], ""),
        ]),
    };

    private sealed class Row(int number, Dictionary<string, string> cells)
    {
        public int Number => number;
        public string this[string key] => cells.GetValueOrDefault(key, "");
        public bool Has(string key) => this[key].Length > 0;
    }

    private readonly List<ImportError> _errors = [];
    private readonly List<ImportPreview> _preview = [];
    private HashSet<string> _mapped = [];
    private int _added, _updated, _same;

    private void Fail(Row r, string? column, string message) => _errors.Add(new(r.Number, column, message));

    public async Task<ImportResult> RunAsync(string kind, string fileName, byte[] bytes, MappingBody? given, bool commit, CancellationToken ct)
    {
        if (!Kinds.TryGetValue(kind, out var def)) throw AppException.NotFound("這種匯入");
        var sheet = SheetReader.Read(fileName, bytes);
        if (sheet.Count < 2) throw AppException.Invalid("檔案裡沒有資料。第一列要是欄位名稱。");

        // 檔案上面常有公司名稱、製表日期：前 10 列裡對得到最多欄位的那一列才是欄位名稱
        int Known(string[] row) => def.Fields.Count(f => row.Any(h => Matches(f, h)));
        var at = Enumerable.Range(0, Math.Min(10, sheet.Count)).OrderByDescending(i => Known(sheet[i])).ThenByDescending(i => Known(sheet[i]) > 0 ? 0 : sheet[i].Count(c => c.Length > 0)).ThenBy(i => i).First();
        var headers = Headers(sheet[at]);
        var saved = given is null ? await db.ImportMappings.AsNoTracking().Where(m => m.Kind == kind).Select(m => m.Json).FirstOrDefaultAsync(ct) : null;
        var mapping = Complete(def.Fields, headers, given, saved is null ? null : Json.Read<MappingBody>(saved), kind == "employees");

        _mapped = [.. mapping.Columns.Keys];
        var index = headers.Select((h, i) => (h, i)).ToDictionary(x => x.h, x => x.i);
        var rows = sheet.Select((cells, i) => (cells, i)).Skip(at + 1).Where(x => x.cells.Any(c => !string.IsNullOrWhiteSpace(c)))
            .Select(x => new Row(x.i + 1, mapping.Columns.ToDictionary(m => m.Key, m => Cell(x.cells, index[m.Value]))
                .Concat(mapping.Custom!.Select(h => KeyValuePair.Create($"custom:{h}", Cell(x.cells, index[h])))).ToDictionary())).ToList();

        var missing = def.Fields.Where(f => f.Required && !mapping.Columns.ContainsKey(f.Key)).ToList();
        foreach (var f in missing) _errors.Add(new(at + 1, f.Name, $"還沒對應「{f.Name}」。"));

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (missing.Count == 0)
        {
            foreach (var r in rows) foreach (var f in def.Fields.Where(f => f.Required && !r.Has(f.Key))) Fail(r, f.Name, "空白");
            var usable = rows.Where(r => def.Fields.All(f => !f.Required || r.Has(f.Key))).ToList();
            await (kind switch { "employees" => EmployeesAsync(usable, mapping.Custom!, ct), "calendar" => CalendarAsync(usable, ct), "roster" => RosterAsync(usable, ct), _ => GrantsAsync(usable, ct) });
        }

        if (commit)
        {
            if (_errors.Count > 0) throw AppException.Invalid($"還有 {_errors.Count} 個錯誤，整批都沒有匯入。");
            var m = await db.ImportMappings.FindAsync([kind], ct);
            if (m is null) db.Add(m = new() { Kind = kind });
            m.Json = Json.Write(mapping);
            await db.SaveChangesAsync(ct);
            if (kind == "employees") await cases.ReassignAsync(ct);
            await tx.CommitAsync(ct);
        }
        return new(headers, at + 1, def.Fields, mapping, saved is not null, rows.Count, _added, _updated, _same, _errors.Count, [.. _errors.OrderBy(e => e.Row).Take(200)],
            [.. def.Fields.Where(f => mapping.Columns.ContainsKey(f.Key)).Select(f => f.Name)], _preview, commit);
    }

    private static string Cell(string[] row, int i) => i < row.Length ? Cleaner.Text(row[i]) : "";
    private static bool Matches(ImportField f, string header) => Cleaner.Header(header) is { Length: > 0 } h && f.Aliases.Append(f.Name).Any(a => Cleaner.Header(a) == h);

    private static List<string> Headers(string[] row)
    {
        var used = new HashSet<string>();
        return [.. row.Select((h, i) =>
        {
            var name = Cleaner.Text(h) is { Length: > 0 } t ? t : $"第 {i + 1} 欄";
            var unique = name;
            for (var n = 2; !used.Add(unique); n++) unique = $"{name} ({n})";
            return unique;
        })];
    }

    private static MappingBody Complete(List<ImportField> fields, List<string> headers, MappingBody? given, MappingBody? saved, bool custom)
    {
        var known = headers.ToHashSet();
        var use = given ?? saved;
        var columns = (use?.Columns ?? []).Where(m => known.Contains(m.Value) && fields.Any(f => f.Key == m.Key)).ToDictionary();
        if (given is null)
            foreach (var f in fields.Where(f => !columns.ContainsKey(f.Key)))
                if (headers.FirstOrDefault(h => Matches(f, h) && !columns.ContainsValue(h)) is { } hit) columns[f.Key] = hit;
        var extra = !custom ? [] : (use?.Custom ?? []).Where(h => known.Contains(h) && !columns.ContainsValue(h)).Distinct().ToList();
        return new(columns, extra);
    }

    private void Count(Row r, bool isNew, bool changed, params string[] cells)
    {
        if (isNew) _added++; else if (changed) _updated++; else _same++;
        if (_preview.Count < 50) _preview.Add(new(r.Number, isNew ? "add" : changed ? "update" : "same", [.. cells]));
    }

    /// <summary>同一個檔案裡重複的那幾列。</summary>
    private void NoRepeats(IEnumerable<Row> rows, Func<Row, string> key, string column)
    {
        foreach (var g in rows.GroupBy(key).Where(g => g.Count() > 1))
            foreach (var r in g.Skip(1)) Fail(r, column, $"和第 {g.First().Number} 列重複");
    }

    private async Task EmployeesAsync(List<Row> rows, List<string> custom, CancellationToken ct)
    {
        var all = await db.Employees.ToDictionaryAsync(e => e.Id, ct);
        var shifts = await db.Shifts.AsNoTracking().ToListAsync(ct);
        NoRepeats(rows, r => r["id"], "員工編號");
        var touched = new List<(Row Row, Employee E, bool New)>();
        foreach (var r in rows.DistinctBy(r => r["id"]))
        {
            if (r["id"].Length > 50) { Fail(r, "員工編號", "太長"); continue; }
            var isNew = !all.TryGetValue(r["id"], out var e);
            if (isNew) { all[r["id"]] = e = new() { Id = r["id"], UserId = r["id"] }; db.Add(e); }
            // 沒填的格子不動原本的值，避免少一欄就把資料清掉
            void Set(string key, string name, int max, Action<string> set) { if (r[key].Length > max) Fail(r, name, $"最多 {max} 個字"); else if (r.Has(key)) set(r[key]); }
            Set("name", "姓名", 100, v => e!.Name = v);
            Set("department", "部門", 100, v => e!.Department = v);
            Set("title", "職稱", 100, v => e!.Title = v);
            Set("email", "Email", 200, v => e!.Email = v);
            Set("userId", "登入帳號", 100, v => e!.UserId = v);
            if (r.Has("hireDate")) { if (Cleaner.Date(r["hireDate"]) is { } d) e!.HireDate = d; else Fail(r, "到職日", $"看不懂日期「{r["hireDate"]}」"); }
            if (r.Has("shift")) { if (Find(shifts, r["shift"]) is { } s) e!.ShiftId = s.Id; else Fail(r, "固定班別", $"沒有「{r["shift"]}」這個班別"); }
            if (r.Has("status")) { if (IsActive(r["status"]) is { } on) e!.Active = on; else Fail(r, "在職狀態", $"看不懂「{r["status"]}」，請填在職或離職"); }
            if (custom.Count > 0)
            {
                var extra = Json.Read<JsonObject>(e!.CustomJson);
                foreach (var h in custom.Where(h => r.Has($"custom:{h}"))) extra[h] = r[$"custom:{h}"];
                e.CustomJson = Json.Write(extra);
            }
            touched.Add((r, e!, isNew));
        }

        // 主管和代理人可能在後面的列才出現，所以等全部讀完再找
        var names = all.Values.Where(e => e.Active).ToLookup(e => e.Name);
        string? Who(Row r, string key, string column, string self)
        {
            var v = r[key];
            // 常見寫法：A001、王小明、A001 王小明、王小明(A001)
            var id = all.ContainsKey(v) ? v : v.Split([' ', '(', ')', '-', '/'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(all.ContainsKey);
            if (id is null)
            {
                var same = names[v].ToList();
                if (same.Count > 1) { Fail(r, column, $"有 {same.Count} 位「{v}」，請改填員工編號"); return null; }
                if (same.Count == 0) { Fail(r, column, $"找不到「{v}」"); return null; }
                id = same[0].Id;
            }
            if (id != self) return id;
            if (key == "manager") return null; // 最高主管常把自己填成主管
            Fail(r, column, "不能是自己");
            return null;
        }
        foreach (var (r, e, _) in touched)
        {
            if (r.Has("manager")) e.ManagerId = Who(r, "manager", "直屬主管", e.Id);
            if (r.Has("delegate")) e.DelegateId = Who(r, "delegate", "簽核代理人", e.Id);
        }
        var byId = touched.ToDictionary(t => t.E.Id, t => t.Row);
        foreach (var g in all.Values.GroupBy(e => e.UserId).Where(g => g.Count() > 1))
            if (g.Select(e => byId.GetValueOrDefault(e.Id)).OfType<Row>().LastOrDefault() is { } r) Fail(r, "登入帳號", $"「{g.Key}」有 {g.Count()} 個人使用");
        try { CompanyEndpoints.CheckLoops(all.Values.Where(e => e.ManagerId is not null).ToDictionary(e => e.Id, e => e.ManagerId!)); }
        catch (AppException x) { _errors.Add(new(0, "直屬主管", x.Message)); }

        foreach (var (r, e, isNew) in touched)
            Count(r, isNew, db.Entry(e).Properties.Any(p => p.IsModified),
                [.. Kinds["employees"].Fields.Where(f => _mapped.Contains(f.Key)).Select(f => f.Key switch
                {
                    "id" => e.Id, "name" => e.Name, "department" => e.Department, "title" => e.Title, "email" => e.Email, "userId" => e.UserId,
                    "manager" => e.ManagerId is { } m ? all[m].Name : "", "delegate" => e.DelegateId is { } d ? all[d].Name : "",
                    "hireDate" => e.HireDate?.ToString("yyyy-MM-dd") ?? "", "shift" => e.ShiftId ?? "", _ => e.Active ? "在職" : "離職",
                })]);
    }

    private async Task CalendarAsync(List<Row> rows, CancellationToken ct)
    {
        var off = CompanyData.OffDays(await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new());
        var days = await db.Calendar.ToDictionaryAsync(d => d.Date, ct);
        NoRepeats(rows, r => Cleaner.Date(r["date"])?.ToString() ?? $"#{r.Number}", "日期");
        foreach (var r in rows)
        {
            if (Cleaner.Date(r["date"]) is not { } date) { Fail(r, "日期", $"看不懂日期「{r["date"]}」"); continue; }
            // 人事行政總處的檔案：0 上班、2 放假
            bool? holiday = r["off"].ToLowerInvariant() switch { "2" or "1" or "是" or "y" or "yes" or "true" or "放假" or "休" or "v" => true, "0" or "否" or "n" or "no" or "false" or "上班" or "補班" => false, _ => null };
            if (holiday is not { } isOff) { Fail(r, "是否放假", $"看不懂「{r["off"]}」，請填是或否"); continue; }
            var existing = days.GetValueOrDefault(date);
            // 和每週固定休假一樣、又沒有名稱的日子不用另外記
            var plain = isOff == off.Contains(date.DayOfWeek) && !r.Has("name");
            if (plain)
            {
                if (existing is not null) { db.Remove(existing); Count(r, false, true, Shown(("date", date.ToString("yyyy-MM-dd")), ("off", isOff ? "放假" : "上班"), ("name", ""))); }
                else _same++;
                continue;
            }
            var isNew = existing is null;
            if (existing is null) { days[date] = existing = new() { Date = date }; db.Add(existing); }
            (existing.IsWorkday, existing.Name) = (!isOff, r["name"].Length > 100 ? r["name"][..100] : r["name"]);
            Count(r, isNew, db.Entry(existing).Properties.Any(p => p.IsModified), Shown(("date", date.ToString("yyyy-MM-dd")), ("off", isOff ? "放假" : "上班"), ("name", existing.Name)));
        }
    }

    private async Task RosterAsync(List<Row> rows, CancellationToken ct)
    {
        var shifts = await db.Shifts.AsNoTracking().ToListAsync(ct);
        var people = await PeopleAsync(ct);
        var dates = rows.Select(r => Cleaner.Date(r["date"])).OfType<DateOnly>().ToList();
        var (from, to) = dates.Count == 0 ? (default, default) : (dates.Min(), dates.Max());
        var roster = await db.Roster.Where(x => x.Date >= from && x.Date <= to).ToDictionaryAsync(x => (x.EmployeeId, x.Date), ct);
        var seen = new Dictionary<(string, DateOnly), int>();
        foreach (var r in rows)
        {
            var who = Person(people, r);
            if (Cleaner.Date(r["date"]) is not { } date) { Fail(r, "日期", $"看不懂日期「{r["date"]}」"); continue; }
            var rest = r["shift"].ToLowerInvariant() is "休" or "排休" or "休假" or "例" or "例假" or "off" or "x";
            var shift = rest ? null : Find(shifts, r["shift"]);
            if (!rest && shift is null) { Fail(r, "班別", $"沒有「{r["shift"]}」這個班別"); continue; }
            if (who is null) continue;
            if (!seen.TryAdd((who.Id, date), r.Number)) { Fail(r, "日期", $"和第 {seen[(who.Id, date)]} 列重複"); continue; }
            var isNew = !roster.TryGetValue((who.Id, date), out var x);
            if (isNew) db.Add(x = new() { EmployeeId = who.Id, Date = date });
            x!.ShiftId = shift?.Id;
            Count(r, isNew, db.Entry(x).Properties.Any(p => p.IsModified), Shown(("employee", who.Name), ("date", date.ToString("yyyy-MM-dd")), ("shift", shift?.Name ?? "排休")));
        }
    }

    private async Task GrantsAsync(List<Row> rows, CancellationToken ct)
    {
        const string mark = "匯入";
        var setting = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();
        var shifts = await db.Shifts.AsNoTracking().ToListAsync(ct);
        var types = await db.LeaveTypes.AsNoTracking().ToListAsync(ct);
        var people = await PeopleAsync(ct);
        var year = CompanyData.LocalNow(clock, setting).Year;
        var grants = (await db.LeaveGrants.Where(g => g.Note.StartsWith(mark)).ToListAsync(ct)).GroupBy(g => (g.EmployeeId, g.LeaveTypeId, g.ValidFrom, g.ValidTo)).ToDictionary(g => g.Key, g => g.First());
        var seen = new Dictionary<(string, string, DateOnly, DateOnly), int>();
        foreach (var r in rows)
        {
            var who = Person(people, r);
            var type = types.FirstOrDefault(t => t.Id == r["type"] || t.Name == r["type"]) ?? types.FirstOrDefault(t => t.Name.StartsWith(r["type"].TrimEnd('假')));
            if (type is null) Fail(r, "假別", $"沒有「{r["type"]}」這個假別");
            else if (!type.UsesQuota) { Fail(r, "假別", $"「{type.Name}」不限額度，不用匯入"); type = null; }
            var days = Cleaner.Number(r["days"]);
            if (days is null or < 0 or > 366) { Fail(r, "天數", $"「{r["days"]}」不是合理的天數"); days = null; }
            var from = r.Has("from") ? Cleaner.Date(r["from"]) : new DateOnly(year, 1, 1);
            var to = r.Has("to") ? Cleaner.Date(r["to"]) : new DateOnly((from ?? new(year, 1, 1)).Year, 12, 31);
            if (from is null) Fail(r, "生效日", $"看不懂日期「{r["from"]}」");
            if (to is null) Fail(r, "到期日", $"看不懂日期「{r["to"]}」");
            if (to < from) { Fail(r, "到期日", "早於生效日"); to = null; }
            if (who is null || type is null || days is null || from is null || to is null) continue;
            var key = (who.Id, type.Id, from.Value, to.Value);
            if (!seen.TryAdd(key, r.Number)) { Fail(r, "員工編號", $"和第 {seen[key]} 列重複"); continue; }
            var shift = shifts.FirstOrDefault(s => s.Id == who.ShiftId) ?? shifts.FirstOrDefault(s => s.Id == setting.DefaultShiftId);
            // 同一個人、同假別、同期間再匯入一次是更新，不會變成兩倍
            var isNew = !grants.TryGetValue(key, out var g);
            if (isNew) db.Add(g = new() { EmployeeId = who.Id, LeaveTypeId = type.Id, ValidFrom = from.Value, ValidTo = to.Value, CreatedAt = clock.GetUtcNow().UtcDateTime, CreatedBy = me.Name });
            g!.Minutes = (int)Math.Round(days.Value * (shift is null ? 480 : WorkSchedule.Minutes(shift)));
            var note = r.Has("note") ? $"{mark}：{r["note"]}" : mark;
            g.Note = note.Length > 200 ? note[..200] : note;
            Count(r, isNew, db.Entry(g).Properties.Any(p => p.IsModified),
                Shown(("employee", who.Name), ("type", type.Name), ("days", $"{days:0.##}"), ("from", from.Value.ToString("yyyy-MM-dd")), ("to", to.Value.ToString("yyyy-MM-dd")), ("note", r["note"])));
        }
    }

    private async Task<(Dictionary<string, Employee> ById, ILookup<string, Employee> ByName)> PeopleAsync(CancellationToken ct)
    {
        var all = await db.Employees.AsNoTracking().ToListAsync(ct);
        return (all.ToDictionary(e => e.Id), all.Where(e => e.Active).ToLookup(e => e.Name));
    }

    private Employee? Person((Dictionary<string, Employee> ById, ILookup<string, Employee> ByName) people, Row r)
    {
        if (people.ById.TryGetValue(r["employee"], out var e)) return e;
        var same = people.ByName[r["employee"]].ToList();
        if (same.Count == 1) return same[0];
        Fail(r, "員工編號", same.Count == 0 ? $"找不到「{r["employee"]}」，請先匯入員工" : $"有 {same.Count} 位「{r["employee"]}」，請改填員工編號");
        return null;
    }

    private string[] Shown(params (string Key, string Value)[] cells) => [.. cells.Where(c => _mapped.Contains(c.Key)).Select(c => c.Value)];

    private static Shift? Find(List<Shift> shifts, string s) => shifts.FirstOrDefault(x => string.Equals(x.Id, s, StringComparison.OrdinalIgnoreCase) || x.Name == s);

    private static bool? IsActive(string s) => s.ToLowerInvariant() switch
    {
        "在職" or "是" or "y" or "yes" or "1" or "true" or "active" or "正職" or "試用" or "試用期" or "留停" or "留職停薪" => true,
        "離職" or "否" or "n" or "no" or "0" or "false" or "inactive" or "已離職" or "退休" or "資遣" => false, _ => null,
    };
}
