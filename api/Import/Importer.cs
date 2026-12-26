using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Bpm.Api.Cases;
using Bpm.Api.Company;
using Bpm.Api.Data;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Import;

public sealed record ImportField(string Key, string Name, bool Required, string[] Aliases, string Example);
/// <param name="Columns">系統欄位 → 檔案的欄位名稱；null 是請系統自己猜。</param>
/// <param name="Custom">對不到、但要留下來當自訂欄位的檔案欄位。只有員工可以。</param>
/// <param name="Values">這家公司的代號 → 系統的值，例如 shift：{ "1": "D", "X": "off" }。</param>
/// <param name="Month">橫式班表是哪個月（yyyy-MM），檔案裡找不到時才要填。</param>
/// <param name="Hours">額度的數字是小時還是天；null 是看欄位名稱。</param>
/// <param name="SkipBad">有錯的列先略過，其他照樣匯入。</param>
/// <param name="BlankRefs">找不到的主管和代理人先留空。</param>
public sealed record MappingBody(Dictionary<string, string>? Columns, List<string>? Custom, Dictionary<string, Dictionary<string, string>>? Values = null,
    string? Sheet = null, DateOrder? DateOrder = null, string? Month = null, bool? Hours = null, bool SkipBad = false, bool BlankRefs = false);
/// <param name="Row">第一次出現在第幾列；0 是整份檔案的問題。</param>
/// <param name="Count">同樣的問題有幾列。</param>
public sealed record ImportError(int Row, string? Column, string Message, int Count = 1);
public sealed record ImportPreview(int Row, string Action, List<string> Cells);
public sealed record Choice(string Id, string Name);
/// <param name="To">已經對應到什麼；null 是還沒選。</param>
public sealed record UnknownValue(string Value, int Count, string? To);
/// <summary>看不懂的代號，請使用者對應一次，下次就記得。對應過的也列出來，選錯才改得回來。</summary>
public sealed record UnknownValues(string Field, string Name, List<UnknownValue> Values, List<Choice> Choices);
public sealed record ImportResult(List<string> Headers, int HeaderRow, List<ImportField> Fields, MappingBody Mapping, bool Remembered,
    int Total, int Added, int Updated, int Same, int Skipped, int ErrorCount, List<ImportError> Errors, List<UnknownValues> Unknown, List<string> Notes,
    List<string> Sheets, bool AskMonth, bool AskDateOrder, int MissingRefs, List<string> PreviewColumns, List<ImportPreview> Preview, bool Committed);

/// <summary>公司資料匯入：對應欄位 → 清洗 → 檢查 → 預覽 → 匯入。預設有任何錯誤就整批都不寫。</summary>
public sealed partial class Importer(BpmDb db, CaseService cases, ICurrentUser me, TimeProvider clock)
{
    private static readonly string[] EmployeeNames = ["員工編號", "工號", "員編", "員工代號", "員工工號", "編號", "員工號", "員工序號", "人員代號", "人員編號", "職工編號", "empid", "employeeid", "empno", "staffid", "employeenumber", "employeeno", "employeecode", "associateid", "empcode", "社員番号", "社員no", "社員id", "従業員番号", "工号", "员工编号", "员工工号", "员工号", "员工id", "사번", "사원번호", "직원번호", "personalnummer", "personalnr", "mitarbeiternummer", "matricule", "numerodeempleado", "idempleado", "legajo"];

    public static readonly Dictionary<string, (string Name, List<ImportField> Fields)> Kinds = new()
    {
        ["employees"] = ("員工", [
            new("id", "員工編號", true, EmployeeNames, "A001"),
            new("name", "姓名", true, ["員工姓名", "中文姓名", "名字", "name", "fullname", "employeename", "empname", "氏名", "社員名", "员工姓名", "이름", "성명", "사원명", "직원명", "nomcomplet", "nombrecompleto"], "王小明"),
            new("department", "部門", false, ["單位", "所屬部門", "部門名稱", "所屬單位", "部門別", "部門全名", "department", "dept", "departmentname", "homedepartment", "部署", "所属", "所属部署", "部署名", "部门", "所属部门", "部门名称", "부서", "부서명", "소속", "abteilung", "departement", "service", "departamento"], "業務部"),
            new("title", "職稱", false, ["職務", "職位", "職務名稱", "職稱名稱", "title", "position", "jobtitle", "jobrole", "designation", "役職", "役割", "职位", "岗位", "职务", "岗位名称", "직급", "직위", "직책", "stelle", "funktion", "poste", "fonction", "cargo", "puesto"], "專員"),
            new("manager", "直屬主管", false, ["主管", "主管編號", "主管工號", "主管姓名", "直屬主管編號", "直屬主管工號", "直屬主管姓名", "上級主管", "主管email", "manager", "managerid", "managername", "manageremail", "managernumber", "supervisor", "supervisorid", "reportsto", "supervisorname", "linemanager", "managerempid", "上長の社員番号", "上長", "上司", "直属leader", "直属上级", "直接上级", "上级", "汇报对象", "直属主管工号", "상사번호", "상사", "직속상사", "vorgesetzter", "managermatricule", "jefe", "jefedirecto"], "A000"),
            new("delegate", "簽核代理人", false, ["代理人", "代理人編號", "代理人工號", "職務代理人", "delegate"], ""),
            new("hireDate", "到職日", false, ["到職日期", "入職日", "入職日期", "報到日", "報到日期", "受僱日", "任職日", "入廠日", "hiredate", "startdate", "dateofjoining", "joiningdate", "joindate", "datehired", "dateofhire", "doj", "入社日", "入社年月日", "入职日期", "入职时间", "入职日", "입사일", "입사일자", "eintrittsdatum", "eintritt", "dateembauche", "datedembauche", "fechadeingreso", "fechaingreso", "fechadecontratacion"], "113/3/1"),
            new("email", "Email", false, ["電子郵件", "信箱", "公司信箱", "電子信箱", "mail", "workemail", "emailaddress", "emailid", "companyemail", "メールアドレス", "メール", "邮箱", "工作邮箱", "电子邮箱", "公司邮箱", "이메일", "emailprofessionnel", "correo", "correoelectronico"], "ming@example.com"),
            new("extension", "分機", false, ["分機號碼", "公司分機", "電話分機", "extension", "ext", "extno", "phoneextension", "内線", "内線番号", "分机", "分机号", "내선", "내선번호"], "1234"),
            new("userId", "登入帳號", false, ["帳號", "使用者帳號", "ad帳號", "account", "userid", "username", "login", "登录账号", "账号", "アカウント"], ""),
            new("shift", "固定班別", false, ["班別", "預設班別", "shift"], ""),
            new("status", "在職狀態", false, ["狀態", "是否在職", "在職", "任職狀態", "員工狀態", "人員狀態", "status", "employeestatus", "employmentstatus", "在籍状況", "在籍区分", "状态", "在职状态", "员工状态", "재직상태", "재직여부", "statut", "estado"], "在職"),
            new("endDate", "離職日", false, ["離職日期", "離職生效日", "enddate", "terminationdate", "leavingdate", "exitdate", "lastworkingday", "最後工作日", "退職日", "退社日", "离职日期", "离职时间", "퇴사일", "퇴직일", "austrittsdatum", "austritt", "datesortie", "datedesortie", "fechadebaja"], ""),
            new("seniorityDate", "年資起算日", false, ["年資計算日", "特休起算日", "年資起始日", "senioritydate"], ""),
            new("weeklyHours", "每週工時（部分工時才填）", false, ["每週工時", "週工時", "每周工时", "約定工時", "weeklyhours", "hoursperweek", "standardhours", "週所定労働時間", "소정근로시간", "wochenstunden", "wochenarbeitszeit"], ""),
            new("lastName", "姓", false, ["姓氏", "lastname", "surname", "familyname", "lname", "last", "nachname", "nom", "apellido", "apellidos", "sei"], ""),
            new("firstName", "名", false, ["firstname", "givenname", "fname", "first", "vorname", "prenom", "nombre", "nombres", "mei"], ""),
        ]),
        ["calendar"] = ("假日", [
            new("date", "日期", true, ["西元日期", "date"], "2027-01-01"),
            new("off", "是否放假", true, ["放假", "是否休假", "isholiday"], "2"),
            new("name", "名稱", false, ["備註", "說明", "假日名稱", "description"], "開國紀念日"),
        ]),
        ["roster"] = ("班表", [
            new("employee", "員工編號", true, [.. EmployeeNames, "員工", "姓名"], "A001"),
            new("date", "日期", true, ["班表日期", "上班日期", "date"], "2027-01-04"),
            new("shift", "班別", true, ["班次", "班別代號", "班別代碼", "班次代碼", "班次代號", "shift", "shiftcode"], "N"),
            new("state", "出勤狀態", false, ["狀態代碼", "出勤別", "日別"], ""),
        ]),
        ["grants"] = ("假別額度", [
            new("employee", "員工編號", true, [.. EmployeeNames, "員工", "姓名"], "A001"),
            new("type", "假別", true, ["假別名稱", "休假類別", "leavetype"], "特休"),
            new("days", "天數", true, ["額度", "可休天數", "剩餘天數", "特休天數", "給假天數", "days", "時數", "可休時數", "剩餘時數", "特休時數", "給假時數", "hours", "balance"], "7"),
            new("from", "生效日", false, ["開始日", "起始日", "起算日", "有效起日", "開始日期", "起始日期", "生效日期"], "2027-01-01"),
            new("to", "到期日", false, ["截止日", "結束日", "有效期限", "有效迄日", "結束日期", "截止日期", "到期日期"], "2027-12-31"),
            new("note", "備註", false, ["說明", "note"], ""),
        ]),
    };

    private const string Off = "off", Skip = "skip", Active = "active", Inactive = "inactive";
    private static readonly HashSet<string> Totals = ["合計", "總計", "小計", "total", "grandtotal"];

    /// <param name="key">檔案裡的第幾筆。橫式班表一列會拆成很多筆，所以和列號分開。</param>
    private sealed class Row(int key, int number, Dictionary<string, string> cells)
    {
        public int Key => key;
        public int Number => number;
        public string this[string key] => cells.GetValueOrDefault(key, "");
        public bool Has(string key) => this[key].Length > 0;
        public int Filled => cells.Count(c => c.Value.Length > 0);
        public Row With(string key, string value) => new(Key, Number, new(cells) { [key] = value });
    }

    private readonly List<(int Key, ImportError Error)> _errors = [];
    private readonly List<ImportPreview> _preview = [];
    private readonly List<string> _notes = [];
    private readonly Dictionary<(string Field, string Value), int> _unknown = [], _translated = [];
    private readonly Dictionary<string, List<Choice>> _choices = [];
    private HashSet<string> _mapped = [];
    private MappingBody _options = new(null, null);
    private int _added, _updated, _same, _missingRefs;

    private void Fail(Row r, string? column, string message) => _errors.Add((r.Key, new(r.Number, column, message)));
    private DateOnly? DateOf(string s) => Cleaner.Date(s, _options.DateOrder);

    /// <summary>這家公司自己的代號：先看使用者對應過的，沒有就記下來請使用者選。</summary>
    private string? Mapped(string field, string value)
    {
        if (_options.Values?.GetValueOrDefault(field)?.GetValueOrDefault(value) is not { Length: > 0 } to) return null;
        _translated[(field, value)] = _translated.GetValueOrDefault((field, value)) + 1;
        return to;
    }
    private void Unknown(Row r, string field, string column, string value)
    {
        _unknown[(field, value)] = _unknown.GetValueOrDefault((field, value)) + 1;
        Fail(r, column, L.T($"不認得「{value}」"));
    }

    public async Task<ImportResult> RunAsync(string kind, string fileName, byte[] bytes, MappingBody? given, bool commit, CancellationToken ct)
    {
        if (!Kinds.TryGetValue(kind, out var def)) throw AppException.NotFound(L.T("這種匯入"));
        var savedJson = await db.ImportMappings.AsNoTracking().Where(m => m.Kind == kind).Select(m => m.Json).FirstOrDefaultAsync(ct);
        var saved = savedJson is null ? null : Json.Read<MappingBody>(savedJson);
        var use = given ?? saved;
        DateOnly? month = use?.Month is { } text && DateOnly.TryParseExact($"{text}-01", "yyyy-MM-dd", out var parsed) ? parsed : null;

        // 多張工作表時，挑欄位對得到最多的那一張
        int Known(string[] row) => def.Fields.Count(f => row.Any(h => Matches(f, h)));
        var sheets = SheetReader.ReadAll(fileName, bytes, Known_(def.Fields)).Where(x => x.Rows.Count > 0).Select(x =>
        {
            var rows = x.Rows.Select((cells, i) => new SheetRow(i + 1, cells)).ToList();
            var grid = kind == "roster" ? RosterGrid.Read(rows, Path.GetFileNameWithoutExtension(fileName), x.Name, month, h => def.Fields.Any(f => Matches(f, h))) : null;
            // 檔案上面常有公司名稱、製表日期：前 10 列裡對得到最多欄位的那一列才是欄位名稱
            var at = grid is not null ? 0 : Enumerable.Range(0, Math.Min(10, rows.Count)).OrderByDescending(i => Known(rows[i].Cells))
                .ThenByDescending(i => Known(rows[i].Cells) > 0 ? 0 : rows[i].Cells.Count(c => c.Length > 0)).ThenBy(i => i).First();
            return (x.Name, Rows: grid?.Rows ?? rows, At: at, Grid: grid, Score: grid is not null ? 100 : Known(rows[at].Cells) * 2 + (rows.Count > at + 1 ? 1 : 0));
        }).ToList();
        if (sheets.Count == 0) throw AppException.Invalid(L.T("檔案裡沒有資料。第一列要是欄位名稱。"));
        var sheet = sheets.FirstOrDefault(x => x.Name == use?.Sheet) is { Rows: not null } chosen ? chosen : sheets.MaxBy(x => x.Score);
        if (sheet.Rows.Count < sheet.At + 2) throw AppException.Invalid(L.T("檔案裡沒有資料。第一列要是欄位名稱。"));

        var headers = Headers(sheet.Rows[sheet.At].Cells);
        _options = Complete(def.Fields, headers, given, saved, kind == "employees") with { Sheet = sheets.Count > 1 ? sheet.Name : null };
        var columns = _options.Columns!;
        // 德文、法文的檔案常是「Name、Vorname」：Name 只有姓
        if (given?.Columns is null && kind == "employees" && columns.ContainsKey("firstName") && !columns.ContainsKey("lastName") && columns.Remove("name", out var only)) columns["lastName"] = only;
        _mapped = [.. columns.Keys];
        if (sheet.Grid is { } g) _notes.Add(L.T($"看出是一人一列的班表{(g.Month is { } m0 ? L.T($"，第一天在 {m0.Year} 年 {m0.Month} 月") : "")}，已經拆成每人每天一筆。"));

        var index = headers.Select((h, i) => (h, i)).ToDictionary(x => x.h, x => x.i);
        var rows = sheet.Rows.Skip(sheet.At + 1).Where(x => x.Cells.Any(c => !string.IsNullOrWhiteSpace(c)))
            .Select((x, i) => new Row(i + 1, x.Number, columns.ToDictionary(m => m.Key, m => kind == "employees" ? Blank(Cell(x.Cells, index[m.Value])) : Cell(x.Cells, index[m.Value]))
                .Concat(_options.Custom!.Select(h => KeyValuePair.Create($"custom:{h}", Cell(x.Cells, index[h])))).ToDictionary())).ToList();
        rows = DropRemarks(def.Fields, rows);
        if (kind == "employees" && !_mapped.Contains("name") && (_mapped.Contains("lastName") || _mapped.Contains("firstName")))
        {
            rows = [.. rows.Select(r => r.With("name", FullName(r["lastName"], r["firstName"])))];
            _mapped.Add("name");
        }

        var dateKeys = def.Fields.Select(f => f.Key).Where(k => k is "date" or "from" or "to" || k.EndsWith("Date")).ToList();
        var askOrder = GuessDateOrder([.. rows.SelectMany(r => dateKeys.Select(k => Cleaner.YearLast(r[k]))).OfType<(int First, int Second, int Year)>()]);
        var askMonth = sheet.Grid?.NeedMonth == true;
        if (askMonth) _errors.Add((0, new(0, L.T("日期"), L.T("檔案裡沒有寫是哪一年哪一月，請選月份。"))));
        var missing = def.Fields.Where(f => f.Required && !_mapped.Contains(f.Key) && !(f.Key == "shift" && _mapped.Contains("state"))).ToList();
        foreach (var f in missing) _errors.Add((0, new(0, L.T(f.Name), L.T($"還沒對應「{f.Name}」。"))));
        var required = def.Fields.Where(f => f.Required && !(f.Key == "shift" && _mapped.Contains("state"))).ToList();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var skipped = new HashSet<int>();
        var shown = new List<ImportError>();
        var ready = _errors.Count == 0;
        // 略過有錯的列之後，可能又有別人的主管不見了，所以重跑到沒有新的錯
        while (ready)
        {
            var keep = rows.Where(r => !skipped.Contains(r.Key)).ToList();
            foreach (var r in keep) foreach (var f in required.Where(f => !r.Has(f.Key))) Fail(r, L.T(f.Name), L.T("空白"));
            var usable = keep.Where(r => required.All(f => r.Has(f.Key))).ToList();
            await (kind switch { "employees" => EmployeesAsync(usable, _options.Custom!, ct), "calendar" => CalendarAsync(usable, ct), "roster" => RosterAsync(usable, ct), _ => GrantsAsync(usable, ct) });
            var bad = _errors.Where(e => e.Key != 0).Select(e => e.Key).ToHashSet();
            if (!_options.SkipBad || bad.Count == 0) break;
            skipped.UnionWith(bad);
            shown.AddRange(_errors.Where(e => e.Key != 0).Select(e => e.Error));
            db.ChangeTracker.Clear();
            _errors.Clear(); _preview.Clear(); _translated.Clear();
            (_added, _updated, _same, _missingRefs) = (0, 0, 0, 0);
        }

        if (commit)
        {
            if (_errors.Count > 0) throw AppException.Invalid(L.T($"還有 {_errors.Count} 個錯誤，整批都沒有匯入。"));
            var m = await db.ImportMappings.FindAsync([kind], ct);
            if (m is null) db.Add(m = new() { Kind = kind });
            // 月份和要不要略過，每次都要重新決定
            m.Json = Json.Write(_options with { Month = null, DateOrder = null, SkipBad = false, BlankRefs = false });
            await db.SaveChangesAsync(ct);
            if (kind == "employees") await cases.ReassignAsync(ct);
            await tx.CommitAsync(ct);
        }
        if (_missingRefs > 0 && _options.BlankRefs) _notes.Add(L.T($"有 {_missingRefs} 個主管或代理人找不到，先留空。沒有主管的人送不出要主管簽的單。"));
        // 同樣的問題合成一條，幾百列的檔案才看得完
        var errors = shown.Concat(_errors.Select(e => e.Error)).GroupBy(e => (e.Column, e.Message)).Select(x => x.MinBy(e => e.Row)! with { Count = x.Count() }).OrderBy(e => e.Row).ToList();
        var unknown = _unknown.Concat(_translated.Where(t => !_unknown.ContainsKey(t.Key))).GroupBy(u => u.Key.Field).Select(x => new UnknownValues(x.Key, L.T(def.Fields.First(f => f.Key == x.Key).Name),
            [.. x.OrderByDescending(u => u.Value).Take(100).Select(u => new UnknownValue(u.Key.Value, u.Value, _options.Values?.GetValueOrDefault(x.Key)?.GetValueOrDefault(u.Key.Value)))], _choices.GetValueOrDefault(x.Key) ?? [])).ToList();
        return new(headers, sheet.Rows[sheet.At].Number, [.. def.Fields.Select(f => f with { Name = L.T(f.Name) })], _options, given is null && saved is not null, rows.Count, _added, _updated, _same, skipped.Count, _errors.Count, [.. errors.Take(200)],
            unknown, [.. _notes.Distinct()], [.. sheets.Where(_ => sheets.Count > 1).Select(x => x.Name)], askMonth, askOrder, _missingRefs,
            [.. def.Fields.Where(f => _mapped.Contains(f.Key) && f.Key is not ("lastName" or "firstName" or "state")).Select(f => L.T(f.Name))], _preview, commit);
    }

    /// <summary>表格下面的說明文字和合計列不是資料。</summary>
    private List<Row> DropRemarks(List<ImportField> fields, List<Row> rows)
    {
        var several = fields.Count(f => f.Required) > 1 && _mapped.Count > 1;
        var remarks = rows.Where(r => (several && r.Filled <= 1) || fields.Any(f => f.Required && Totals.Contains(Cleaner.Header(r[f.Key])))).ToList();
        if (remarks.Count == 0) return rows;
        _notes.Add(L.T($"有 {remarks.Count} 列看起來是說明或合計，沒有讀：第 {string.Join(L.T("、"), remarks.Take(8).Select(r => r.Number))} 列{(remarks.Count > 8 ? L.T("等") : "")}。"));
        return [.. rows.Except(remarks)];
    }

    /// <summary>03/04/2024 是三月還是四月：只要有一個數字超過 12 就分得出來，分不出來就問。</summary>
    private bool GuessDateOrder(List<(int First, int Second, int Year)> dates)
    {
        if (dates.Count == 0) return false;
        var (dayFirst, monthFirst) = (dates.Any(d => d.First > 12), dates.Any(d => d.Second > 12));
        if (_options.DateOrder is null && dayFirst != monthFirst)
        {
            _options = _options with { DateOrder = dayFirst ? DateOrder.DayFirst : DateOrder.MonthFirst };
            _notes.Add(L.T($"日期照「{(dayFirst ? L.T("日/月/年") : L.T("月/日/年"))}」讀。"));
        }
        else if (_options.DateOrder is null) _errors.Add((0, new(0, L.T("日期"), L.T($"「{dates[0].First}/{dates[0].Second}/{dates[0].Year}」分不出月和日，請選順序。"))));
        return true;
    }

    private static string FullName(string last, string first) =>
        last.Concat(first).Any(c => c >= '\u2E80') ? last + first : $"{first} {last}".Trim();

    /// <summary>「林 大明」和「林大明」是同一個名字；英文名字的空白要留著。</summary>
    private static string NameKey(string s) => s.Any(c => c >= '\u2E80') ? s.Replace(" ", "") : s.ToLowerInvariant();

    /// <summary>Excel 會把 0012 變成 12，有些系統會把 48 匯出成 48.0，比對時不管這些和大小寫。</summary>
    private static string IdKey(string s) => (s.EndsWith(".0") ? s[..^2] : s).TrimStart('0').ToLowerInvariant();

    /// <summary>用編號、Email 或姓名找人。</summary>
    private sealed class People(IReadOnlyCollection<Employee> all)
    {
        private readonly Dictionary<string, Employee> _ids = all.ToDictionary(e => e.Id);
        private readonly ILookup<string, Employee> _loose = all.ToLookup(e => IdKey(e.Id)), _names = all.ToLookup(e => NameKey(e.Name)),
            _mails = all.Where(e => e.Email.Length > 0).ToLookup(e => e.Email.ToLowerInvariant());

        public (Employee? Hit, int Same) Find(string v)
        {
            if (_ids.TryGetValue(v, out var e)) return (e, 1);
            if (v.Contains('@')) return Only(_mails[v.ToLowerInvariant()]);
            // 常見寫法：A001 王小明、王小明(A001)、許文柏 經理
            var parts = v.Split([' ', '(', ')', '-', '/'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.FirstOrDefault(_ids.ContainsKey) is { } id) return (_ids[id], 1);
            var name = Only(_names[NameKey(v)]);
            if (name.Same > 0) return name;
            if (Only(_loose[IdKey(v)]) is { Hit: not null } loose) return loose;
            return parts.Select(p => Only(_names[NameKey(p)])).FirstOrDefault(x => x.Same > 0);
        }

        /// <summary>同名時先看在職的。</summary>
        private static (Employee? Hit, int Same) Only(IEnumerable<Employee> same)
        {
            var list = same.ToList();
            if (list.Count > 1 && list.Where(e => e.Active).ToList() is { Count: > 0 } active) list = active;
            return (list.Count == 1 ? list[0] : null, list.Count);
        }

        public Employee? Twin(string id) => _ids.ContainsKey(id) ? null : _loose[IdKey(id)].FirstOrDefault();
    }

    /// <summary>猜檔案編碼用：解對了，第一列才會是認得的欄位名稱。</summary>
    /// <summary>欄位可能的名稱，包含用別的語系下載的範本。</summary>
    private static IEnumerable<string> Titles(ImportField f) => f.Aliases.Append(f.Name).Concat(L.All.Select(l => L.BuiltIn(l, f.Name)).OfType<string>());
    private static HashSet<string> Known_(List<ImportField> fields) => [.. fields.SelectMany(Titles).Select(Cleaner.Header)];

    /// <summary>很多系統用這些字代表沒有資料。</summary>
    private static string Blank(string s) => s.ToLowerInvariant() is "-" or "--" or "n/a" or "#n/a" or "na" or "nan" or "null" or "none" or "nil" or "無" or "无" or "なし" or "없음" ? "" : s;

    private static string Cell(string[] row, int i) => i < row.Length ? Cleaner.Text(row[i]) : "";
    private static bool Matches(ImportField f, string header) => Cleaner.Header(header) is { Length: > 0 } h && Titles(f).Any(a => Cleaner.Header(a) == h);

    private static List<string> Headers(string[] row)
    {
        var used = new HashSet<string>();
        return [.. row.Select((h, i) =>
        {
            var name = Cleaner.Text(h) is { Length: > 0 } t ? t : L.T($"第 {i + 1} 欄");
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
        if (given?.Columns is null)
            foreach (var f in fields.Where(f => !columns.ContainsKey(f.Key)))
                if (headers.Where(h => Matches(f, h) && !columns.ContainsValue(h)).OrderByDescending(h => f.Key is "manager" or "delegate" && ById().IsMatch(h)).FirstOrDefault() is { } hit) columns[f.Key] = hit;
        var extra = !custom ? [] : (use?.Custom ?? []).Where(h => known.Contains(h) && !columns.ContainsValue(h)).Distinct().ToList();
        // 換了欄位就重新看是天數還是時數
        if (given is null && saved is not null && saved.Columns?.GetValueOrDefault("days") != columns.GetValueOrDefault("days")) use = saved with { Hours = null };
        return (use ?? new(null, null)) with { Columns = columns, Custom = extra };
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
            foreach (var r in g.Skip(1)) Fail(r, column, L.T($"和第 {g.First().Number} 列重複"));
    }

    private async Task EmployeesAsync(List<Row> rows, List<string> custom, CancellationToken ct)
    {
        var all = await db.Employees.ToDictionaryAsync(e => e.Id, ct);
        var shifts = await db.Shifts.AsNoTracking().ToListAsync(ct);
        NoRepeats(rows, r => r["id"], L.T("員工編號"));
        var existing = new People([.. all.Values]);
        var today = DateOnly.FromDateTime(CompanyData.LocalNow(clock, await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new()));
        _choices["shift"] = [.. shifts.Select(x => new Choice(x.Id, x.Name)), new(Skip, L.T("公司預設班"))];
        _choices["status"] = [new(Active, L.T("在職")), new(Inactive, L.T("離職"))];
        var touched = new List<(Row Row, Employee E, bool New)>();
        var holders = await db.RoleGrants.Select(g => g.UserId).Distinct().ToHashSetAsync(ct);
        var badMails = new List<int>();
        foreach (var r in rows.DistinctBy(r => r["id"]))
        {
            if (r["id"].Length > 50) { Fail(r, L.T("員工編號"), L.T("太長")); continue; }
            var isNew = !all.TryGetValue(r["id"], out var e);
            if (isNew && existing.Twin(r["id"]) is { } twin) _notes.Add(L.T($"「{r["id"]}」和已經有的「{twin.Id} {twin.Name}」編號只差開頭的 0 或大小寫，會當成另一個人。如果是同一位，請先把檔案裡的編號改好。"));
            if (isNew) { all[r["id"]] = e = new() { Id = r["id"], UserId = r["id"] }; db.Add(e); }
            // 沒填的格子不動原本的值，避免少一欄就把資料清掉
            void Set(string key, string name, int max, Action<string> set) { if (r[key].Length > max) Fail(r, name, L.T($"最多 {max} 個字")); else if (r.Has(key)) set(r[key]); }
            Set("name", L.T("姓名"), 100, v => e!.Name = v);
            Set("department", L.T("部門"), 100, v => e!.Department = v);
            Set("title", L.T("職稱"), 100, v => e!.Title = v);
            // Email 不影響簽核，寫錯就先留空，不要擋住整個人
            Set("email", "Email", 200, v => { if (CompanyEndpoints.IsEmail(v)) e!.Email = v; else badMails.Add(r.Number); });
            Set("extension", L.T("分機"), 20, v => e!.Extension = v);
            Set("userId", L.T("登入帳號"), 100, v => { if (!isNew && e!.UserId != v && holders.Contains(e.UserId)) Fail(r, L.T("登入帳號"), L.T("這個人有角色，登入帳號要由流程管理員在員工資料改")); else e!.UserId = v; });
            void SetDate(string key, string name, Action<DateOnly> set) { if (!r.Has(key)) return; if (DateOf(r[key]) is { } d) set(d); else Fail(r, name, L.T($"看不懂日期「{r[key]}」")); }
            SetDate("hireDate", L.T("到職日"), d => { if (CompanyEndpoints.Plausible(d, today)) e!.HireDate = d; else Fail(r, L.T("到職日"), L.T($"「{r["hireDate"]}」不合理，請檢查年份")); });
            SetDate("seniorityDate", L.T("年資起算日"), d => { if (CompanyEndpoints.Plausible(d, today)) e!.SeniorityDate = d; else Fail(r, L.T("年資起算日"), L.T($"「{r["seniorityDate"]}」不合理，請檢查年份")); });
            if (r.Has("weeklyHours"))
            {
                if (Cleaner.Amount(r["weeklyHours"], true) is { Days: 0, Hours: > 0 and <= 60 } w) e!.WeeklyHours = w.Hours; else Fail(r, L.T("每週工時"), L.T($"「{r["weeklyHours"]}」要在 0 到 60 小時之間"));
            }
            if (r.Has("shift"))
            {
                var code = Mapped("shift", r["shift"]) ?? r["shift"];
                if (code == Skip) e!.ShiftId = null; else if (Find(shifts, code) is { } s) e!.ShiftId = s.Id; else Unknown(r, "shift", L.T("固定班別"), r["shift"]);
            }
            if (r.Has("status")) { if (IsActive(Mapped("status", r["status"]) ?? r["status"]) is { } on) e!.Active = on; else Unknown(r, "status", L.T("在職狀態"), r["status"]); }
            // 有離職日又已經過了，就是離職，不管狀態欄怎麼寫
            SetDate("endDate", L.T("離職日"), d => { e!.EndDate = d; if (d < e.HireDate) Fail(r, L.T("離職日"), L.T("早於到職日")); if (d < today) e.Active = false; });
            if (custom.Count > 0)
            {
                var extra = Json.Read<JsonObject>(e!.CustomJson);
                foreach (var h in custom.Where(h => r.Has($"custom:{h}"))) extra[h] = r[$"custom:{h}"];
                e.CustomJson = Json.Write(extra);
            }
            touched.Add((r, e!, isNew));
        }

        if (badMails.Count > 0) _notes.Add(L.T($"有 {badMails.Count} 個 Email 格式不對，先不匯入：第 {string.Join(L.T("、"), badMails.Take(8))} 列{(badMails.Count > 8 ? L.T("等") : "")}。"));

        // 主管和代理人可能在後面的列才出現，所以等全部讀完再找
        var people = new People([.. all.Values]);
        string? Who(Row r, string key, string column, Employee self, string? old)
        {
            var (hit, same) = people.Find(r[key]);
            if (hit is null && same == 0)
            {
                _missingRefs++;
                if (_options.BlankRefs) return old;
            }
            if (hit is null) { Fail(r, column, same > 1 ? L.T($"有 {same} 位「{r[key]}」，請改填員工編號") : L.T($"找不到「{r[key]}」")); return null; }
            if (hit != self) return hit.Id;
            if (key == "manager") return null; // 最高主管常把自己填成主管
            Fail(r, column, L.T("不能是自己"));
            return null;
        }
        foreach (var (r, e, _) in touched)
        {
            if (r.Has("manager")) e.ManagerId = Who(r, "manager", L.T("直屬主管"), e, e.ManagerId);
            if (r.Has("delegate")) e.DelegateId = Who(r, "delegate", L.T("簽核代理人"), e, e.DelegateId);
        }
        var byId = touched.ToDictionary(t => t.E.Id, t => t.Row);
        foreach (var g in all.Values.GroupBy(e => e.UserId).Where(g => g.Count() > 1))
            if (g.Select(e => byId.GetValueOrDefault(e.Id)).OfType<Row>().LastOrDefault() is { } r) Fail(r, L.T("登入帳號"), L.T($"「{g.Key}」有 {g.Count()} 個人使用"));
        try { CompanyEndpoints.CheckLoops(all.Values.Where(e => e.ManagerId is not null).ToDictionary(e => e.Id, e => e.ManagerId!)); }
        catch (AppException x) { _errors.Add((0, new(0, L.T("直屬主管"), x.Message))); }

        foreach (var (r, e, isNew) in touched)
            Count(r, isNew, db.Entry(e).Properties.Any(p => p.IsModified),
                [.. Kinds["employees"].Fields.Where(f => _mapped.Contains(f.Key) && f.Key is not ("lastName" or "firstName")).Select(f => f.Key switch
                {
                    "id" => e.Id, "name" => e.Name, "department" => e.Department, "title" => e.Title, "email" => e.Email, "extension" => e.Extension, "userId" => e.UserId,
                    "manager" => e.ManagerId is { } m ? all[m].Name : "", "delegate" => e.DelegateId is { } d ? all[d].Name : "",
                    "hireDate" => e.HireDate?.ToString("yyyy-MM-dd") ?? "", "shift" => e.ShiftId ?? "", "seniorityDate" => e.SeniorityDate?.ToString("yyyy-MM-dd") ?? "", "endDate" => e.EndDate?.ToString("yyyy-MM-dd") ?? "", "weeklyHours" => e.WeeklyHours?.ToString("0.##") ?? "", _ => e.Active ? L.T("在職") : L.T("離職"),
                })]);
    }

    private async Task CalendarAsync(List<Row> rows, CancellationToken ct)
    {
        var off = CompanyData.OffDays(await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new());
        var days = await db.Calendar.ToDictionaryAsync(d => d.Date, ct);
        NoRepeats(rows, r => DateOf(r["date"])?.ToString() ?? $"#{r.Number}", L.T("日期"));
        foreach (var r in rows)
        {
            if (DateOf(r["date"]) is not { } date) { Fail(r, L.T("日期"), L.T($"看不懂日期「{r["date"]}」")); continue; }
            // 人事行政總處的檔案：0 上班、2 放假
            bool? holiday = r["off"].ToLowerInvariant() switch { "2" or "1" or "是" or "y" or "yes" or "true" or "はい" or "có" or "放假" or "休" or "v" => true, "0" or "否" or "n" or "no" or "false" or "いいえ" or "không" or "上班" or "補班" => false, _ => null };
            if (holiday is not { } isOff) { Fail(r, L.T("是否放假"), L.T($"看不懂「{r["off"]}」，請填是或否")); continue; }
            var existing = days.GetValueOrDefault(date);
            // 和每週固定休假一樣、又沒有名稱的日子不用另外記
            var plain = isOff == off.Contains(date.DayOfWeek) && !r.Has("name");
            if (plain)
            {
                if (existing is not null) { db.Remove(existing); Count(r, false, true, Shown(("date", date.ToString("yyyy-MM-dd")), ("off", isOff ? L.T("放假") : L.T("上班")), ("name", ""))); }
                else _same++;
                continue;
            }
            var isNew = existing is null;
            if (existing is null) { days[date] = existing = new() { Date = date }; db.Add(existing); }
            (existing.IsWorkday, existing.Name) = (!isOff, r["name"].Length > 100 ? r["name"][..100] : r["name"]);
            Count(r, isNew, db.Entry(existing).Properties.Any(p => p.IsModified), Shown(("date", date.ToString("yyyy-MM-dd")), ("off", isOff ? L.T("放假") : L.T("上班")), ("name", existing.Name)));
        }
    }

    private async Task RosterAsync(List<Row> rows, CancellationToken ct)
    {
        var shifts = await db.Shifts.AsNoTracking().ToListAsync(ct);
        _choices["shift"] = _choices["state"] = [.. shifts.Select(x => new Choice(x.Id, x.Name)), new(Off, L.T("休假")), new(Skip, L.T("不匯入"))];
        var people = await PeopleAsync(ct);
        var dates = rows.Select(r => DateOf(r["date"])).OfType<DateOnly>().ToList();
        var (from, to) = dates.Count == 0 ? (default, default) : (dates.Min(), dates.Max());
        var roster = await db.Roster.Where(x => x.Date >= from && x.Date <= to).ToDictionaryAsync(x => (x.EmployeeId, x.Date), ct);
        var seen = new Dictionary<(string, DateOnly), int>();
        foreach (var r in rows)
        {
            var who = Person(people, r);
            if (DateOf(r["date"]) is not { } date) { Fail(r, L.T("日期"), L.T($"看不懂日期「{r["date"]}」")); continue; }
            var field = r.Has("shift") ? "shift" : "state";
            if (!r.Has(field)) { Fail(r, L.T("班別"), L.T("空白")); continue; }
            var code = Mapped(field, r[field]) ?? r[field];
            if (code == Skip) { _same++; continue; }
            var rest = IsRest(code);
            var shift = rest ? null : Find(shifts, code);
            if (!rest && shift is null) { Unknown(r, field, field == "shift" ? L.T("班別") : L.T("出勤狀態"), r[field]); continue; }
            if (who is null) continue;
            if (!seen.TryAdd((who.Id, date), r.Number)) { Fail(r, L.T("日期"), L.T($"和第 {seen[(who.Id, date)]} 列重複")); continue; }
            var isNew = !roster.TryGetValue((who.Id, date), out var x);
            if (isNew) db.Add(x = new() { EmployeeId = who.Id, Date = date });
            x!.ShiftId = shift?.Id;
            Count(r, isNew, db.Entry(x).Properties.Any(p => p.IsModified), Shown(("employee", who.Name), ("date", date.ToString("yyyy-MM-dd")), ("shift", shift?.Name ?? L.T("排休"))));
        }
    }

    private async Task GrantsAsync(List<Row> rows, CancellationToken ct)
    {
        const string mark = LeaveGrant.ImportMark;
        var setting = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();
        var shifts = await db.Shifts.AsNoTracking().ToListAsync(ct);
        var types = await db.LeaveTypes.AsNoTracking().ToListAsync(ct);
        var people = await PeopleAsync(ct);
        _choices["type"] = [.. types.Where(t => t.UsesQuota).Select(t => new Choice(t.Id, t.Name)), new(Skip, L.T("不匯入"))];
        var hours = _options.Hours ?? (_options.Columns!.GetValueOrDefault("days") is { } h && HourHeader().IsMatch(h));
        _options = _options with { Hours = hours };
        var year = CompanyData.LocalNow(clock, setting).Year;
        var grants = (await db.LeaveGrants.Where(g => g.Note.StartsWith(mark)).ToListAsync(ct)).GroupBy(g => (g.EmployeeId, g.LeaveTypeId, g.ValidFrom, g.ValidTo)).ToDictionary(g => g.Key, g => g.First());
        var seen = new Dictionary<(string, string, DateOnly, DateOnly), int>();
        foreach (var r in rows)
        {
            var who = Person(people, r);
            var name = Mapped("type", r["type"]) ?? r["type"];
            if (name == Skip) { _same++; continue; }
            var type = types.FirstOrDefault(t => t.Id == name || t.Name == name) ?? (name.TrimEnd('假') is { Length: > 0 } stem ? types.FirstOrDefault(t => t.Name.StartsWith(stem)) : null);
            if (type is null) Unknown(r, "type", L.T("假別"), r["type"]);
            else if (!type.UsesQuota) { Fail(r, L.T("假別"), L.T($"「{type.Name}」不限額度，不用匯入")); type = null; }
            var amount = Cleaner.Amount(r["days"], hours);
            if (amount is not { Days: >= 0 and <= 366, Hours: >= 0 and <= 366 * 24 }) { Fail(r, L.T("天數"), L.T($"「{r["days"]}」不是合理的額度")); amount = null; }
            var from = r.Has("from") ? DateOf(r["from"]) : new DateOnly(year, 1, 1);
            var to = r.Has("to") ? DateOf(r["to"]) : new DateOnly((from ?? new(year, 1, 1)).Year, 12, 31);
            if (from is null) Fail(r, L.T("生效日"), L.T($"看不懂日期「{r["from"]}」"));
            if (to is null) Fail(r, L.T("到期日"), L.T($"看不懂日期「{r["to"]}」"));
            if (to < from) { Fail(r, L.T("到期日"), L.T("早於生效日")); to = null; }
            if (who is null || type is null || amount is null || from is null || to is null) continue;
            var key = (who.Id, type.Id, from.Value, to.Value);
            if (!seen.TryAdd(key, r.Number)) { Fail(r, L.T("員工編號"), L.T($"和第 {seen[key]} 列重複")); continue; }
            var shift = shifts.FirstOrDefault(s => s.Id == who.ShiftId) ?? shifts.FirstOrDefault(s => s.Id == setting.DefaultShiftId);
            // 同一個人、同假別、同期間再匯入一次是更新，不會變成兩倍
            var isNew = !grants.TryGetValue(key, out var g);
            if (isNew) db.Add(g = new() { EmployeeId = who.Id, LeaveTypeId = type.Id, ValidFrom = from.Value, ValidTo = to.Value, CreatedAt = clock.GetUtcNow().UtcDateTime, CreatedBy = me.Name });
            var dayMinutes = shift is null ? 480 : WorkSchedule.Minutes(shift);
            g!.Minutes = (int)Math.Round(amount.Value.Days * dayMinutes + amount.Value.Hours * 60);
            var note = r.Has("note") ? $"{mark}：{r["note"]}" : mark;
            g.Note = note.Length > 200 ? note[..200] : note;
            Count(r, isNew, db.Entry(g).Properties.Any(p => p.IsModified),
                Shown(("employee", who.Name), ("type", type.Name), ("days", $"{(decimal)g.Minutes / dayMinutes:0.##}"), ("from", from.Value.ToString("yyyy-MM-dd")), ("to", to.Value.ToString("yyyy-MM-dd")), ("note", r["note"])));
        }
    }

    private async Task<People> PeopleAsync(CancellationToken ct) => new(await db.Employees.AsNoTracking().ToListAsync(ct));

    private Employee? Person(People people, Row r)
    {
        var (hit, same) = people.Find(r["employee"]);
        if (hit is null) Fail(r, L.T("員工編號"), same == 0 ? L.T($"找不到「{r["employee"]}」，請先匯入員工") : L.T($"有 {same} 位「{r["employee"]}」，請改填員工編號"));
        return hit;
    }

    private string[] Shown(params (string Key, string Value)[] cells) => [.. cells.Where(c => _mapped.Contains(c.Key)).Select(c => c.Value)];

    /// <summary>代號、名稱，或「常0900-1800」這種直接寫時間的。</summary>
    private static Shift? Find(List<Shift> shifts, string s)
    {
        if (shifts.FirstOrDefault(x => string.Equals(x.Id, s, StringComparison.OrdinalIgnoreCase) || x.Name == s) is { } hit) return hit;
        if (Clock().Match(s) is not { Success: true } m) return null;
        int At(int i) => int.Parse(m.Groups[i].Value) * 60 + int.Parse(m.Groups[i + 1].Value);
        var same = shifts.Where(x => x.Start == At(1) && x.End == At(3) % 1440).ToList();
        return same.Count == 1 ? same[0] : null;
    }

    private static bool IsRest(string s) => s.ToLowerInvariant() is Off or "休" or "排休" or "休假" or "休息" or "休息日" or "例" or "例假" or "例假日" or "例休" or "國" or "國定" or "國定假日" or "x" or "dayoff" or "day off" or "rest";

    private static bool? IsActive(string s) => s.ToLowerInvariant() switch
    {
        Active or "在職" or "在職中" or "是" or "はい" or "có" or "y" or "yes" or "1" or "true" or "正職" or "試用" or "試用期" or "留停" or "留職停薪" or "在籍" or "休職" or "休職中" or "在职" or "正式" or "试用" or "试用期" or "转正" or "재직" or "재직중" or "휴직" or "aktiv" or "actif" or "activo" or "current" or "probation" or "育嬰留停" or "on leave" or "loa" or "leave of absence" or "employed" => true,
        Inactive or "離職" or "否" or "n" or "no" or "0" or "false" or "已離職" or "退職" or "退社" or "离职" or "已离职" or "퇴사" or "퇴직" or "inaktiv" or "ausgeschieden" or "inactif" or "sorti" or "inactivo" or "baja" or "former" or "deceased" or "離退" or "退休" or "資遣" or "terminated" or "resigned" or "retired" or "left" => false,
        _ => null,
    };

    [GeneratedRegex(@"(\d{2}):?(\d{2})\s*[-~～–至]\s*(\d{2}):?(\d{2})")] private static partial Regex Clock();
    // 主管的編號和姓名都有時，用編號比較準
    [GeneratedRegex("編號|工號|工号|番号|번호|number|matricule|[ _]?id$", RegexOptions.IgnoreCase)] private static partial Regex ById();
    [GeneratedRegex("時數|小時|hour|hrs", RegexOptions.IgnoreCase)] private static partial Regex HourHeader();
}
