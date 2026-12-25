using Bpm.Api.Company;

namespace Bpm.Api.Components;

/// <summary>從公司的員工名單選一個人。</summary>
public sealed class EmployeeModule() : RefModule("employee", "找不到這位員工，或已經離職")
{
    public override string Type => "employee";
}

/// <summary>公司啟用的假別，旁邊顯示剩餘額度。</summary>
public sealed class LeaveTypeModule() : RefModule("leaveType", "這個假別沒有開放")
{
    public override string Type => "leavetype";
    public override string Feature => Features.Leave;
}

/// <summary>自己已經核准、可以取消的假。銷假單用。</summary>
public sealed class LeaveRecordModule() : RefModule("leaveRecord", "這筆假已經不能取消")
{
    public override string Type => "leaverecord";
    public override string Feature => Features.Leave;
    public override bool Mappable => false;
}
