namespace Bpm.Api.Company;

public sealed record LeaveUse(DateOnly Date, int Minutes);

/// <summary>額度怎麼用掉：每一筆假從「當天有效、最早到期」的額度開始扣。純計算。</summary>
public static class LeaveBalance
{
    /// <returns>每一筆額度剩下的分鐘數，以及沒有額度可扣的分鐘數。</returns>
    public static (List<(LeaveGrant Grant, int Left)> Grants, int Short) Settle(IEnumerable<LeaveGrant> grants, IEnumerable<LeaveUse> uses)
    {
        var all = grants.OrderBy(g => g.ValidTo).ThenBy(g => g.ValidFrom).ThenBy(g => g.Id).ToList();
        var left = all.Where(g => g.Minutes > 0).Select(g => (Grant: g, Left: g.Minutes)).ToList();
        // 扣回的額度先從同一段有效期間拿走，再當一般的使用
        var short_ = 0;
        foreach (var (date, minutes) in all.Where(g => g.Minutes < 0).Select(g => new LeaveUse(g.ValidFrom, -g.Minutes)).Concat(uses.OrderBy(u => u.Date)))
        {
            var need = minutes;
            for (var i = 0; i < left.Count && need > 0; i++)
            {
                if (date < left[i].Grant.ValidFrom || date > left[i].Grant.ValidTo) continue;
                var take = Math.Min(need, left[i].Left);
                left[i] = (left[i].Grant, left[i].Left - take);
                need -= take;
            }
            short_ += need;
        }
        return (left, short_);
    }

    public static int On(IEnumerable<LeaveGrant> grants, IEnumerable<LeaveUse> uses, DateOnly date) =>
        Settle(grants, uses).Grants.Where(g => g.Grant.ValidFrom <= date && date <= g.Grant.ValidTo).Sum(g => g.Left);

    /// <summary>加上新的使用之後還差多少；0 代表夠用。</summary>
    public static int Shortage(IReadOnlyCollection<LeaveGrant> grants, IReadOnlyCollection<LeaveUse> uses, IEnumerable<LeaveUse> added) =>
        Math.Max(0, Settle(grants, uses.Concat(added)).Short - Settle(grants, uses).Short);
}
