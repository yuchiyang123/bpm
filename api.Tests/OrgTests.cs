using Bpm.Api.Company;

namespace Bpm.Api.Tests;

/// <summary>從直屬主管推出部門的上下關係。</summary>
public class OrgTests
{
    private static Employee E(string id, string dept, string? boss = null, bool active = true) => new() { Id = id, Name = id, Department = dept, ManagerId = boss, Active = active };
    private static string Show(params Employee[] all) => string.Join(" ", Org.Build(all).Select(u => $"{(u.Name.Length > 0 ? u.Name : "?")}<{u.Parent ?? "-"}:{string.Join(",", u.People.Select(p => p.Id))}"));

    [Fact]
    public void Departments_follow_the_managers() =>
        Assert.Equal("總經理室<-:1 營運處<總經理室:2 財務處<總經理室:5 業務部<營運處:3,4", Show(E("1", "總經理室"), E("2", "營運處", "1"), E("4", "業務部", "3"), E("3", "業務部", "2"), E("5", "財務處", "1")));

    [Fact]
    public void Most_people_decide_when_one_reports_elsewhere() =>
        Assert.Equal("甲<-:1 乙<甲:2 丙<乙:3,4,5", Show(E("1", "甲"), E("2", "乙", "1"), E("3", "丙", "1"), E("4", "丙", "2"), E("5", "丙", "2")));

    [Fact]
    public void Departments_that_report_to_each_other_do_not_loop()
    {
        var units = Org.Build([E("1", "甲"), E("2", "乙", "1"), E("3", "甲", "2"), E("4", "甲", "2")]);
        Assert.Single(units, u => u.Parent is null);
        // 主管繞成一圈的舊資料也不能卡住
        Assert.Equal(2, Org.Build([E("1", "甲", "2"), E("2", "乙", "1")]).Count);
    }

    [Fact]
    public void Leavers_are_hidden_but_still_connect_the_departments_and_blanks_come_last() =>
        Assert.Equal("甲<-:1 丙<甲:3 ?<-:4", Show(E("4", "", "3"), E("1", "甲"), E("2", "乙", "1", active: false), E("3", "丙", "2")));
}
