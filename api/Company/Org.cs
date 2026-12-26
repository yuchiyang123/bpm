namespace Bpm.Api.Company;

public sealed record OrgPerson(string Id, string Name, string Title);
/// <param name="Name">空的是沒有填部門的人。</param>
/// <param name="Parent">上一層部門；null 是最上層。</param>
public sealed record OrgUnit(string Name, string? Parent, List<OrgPerson> People);

/// <summary>
/// 組織圖。員工資料只有部門名稱，沒有部門的上下關係，所以從直屬主管推出來：
/// 部門裡大多數人往上找，第一個遇到的別的部門就是上一層。
/// </summary>
public static class Org
{
    public static List<OrgUnit> Build(IReadOnlyCollection<Employee> all)
    {
        var byId = all.ToDictionary(e => e.Id);
        List<Employee> Bosses(Employee e)
        {
            var (list, seen) = (new List<Employee>(), new HashSet<string> { e.Id });
            for (var x = e; x.ManagerId is { } up && seen.Add(up) && byId.TryGetValue(up, out var boss); x = boss) list.Add(boss);
            return list;
        }
        var staff = all.Where(e => e.Active).Select(e => (E: e, Bosses: Bosses(e))).ToList();
        var units = staff.GroupBy(x => x.E.Department).ToDictionary(g => g.Key, g => g.OrderBy(x => x.Bosses.Count).ThenBy(x => x.E.Id, StringComparer.Ordinal).ToList());
        var parents = new Dictionary<string, string?>();
        // 從離最高主管最近的部門開始接。互相是對方上層時，先接的算數，不會繞成一圈
        foreach (var (name, people) in units.Where(u => u.Key.Length > 0).OrderBy(u => u.Value[0].Bosses.Count).ThenBy(u => u.Key, StringComparer.Ordinal))
        {
            var above = people.Select(p => p.Bosses.Select(b => b.Department).FirstOrDefault(d => d.Length > 0 && d != name && units.ContainsKey(d)))
                .OfType<string>().GroupBy(d => d).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key);
            parents[name] = above.FirstOrDefault(d => !Under(d, name));
        }
        bool Under(string? unit, string top) { for (; unit is not null; unit = parents.GetValueOrDefault(unit)) if (unit == top) return true; return false; }
        return [.. units.OrderBy(u => u.Key.Length == 0).ThenBy(u => u.Value[0].Bosses.Count).ThenBy(u => u.Value[0].E.Id, StringComparer.Ordinal)
            .Select(u => new OrgUnit(u.Key, parents.GetValueOrDefault(u.Key), [.. u.Value.Select(x => new OrgPerson(x.E.Id, x.E.Name, x.E.Title))]))];
    }
}
