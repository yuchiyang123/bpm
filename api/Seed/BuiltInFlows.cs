using Bpm.Api.Flow;

namespace Bpm.Api.Seed;

/// <summary>系統內建、不在主站上的流程。編號是負的，設計器的流程清單會和主站的一起列出來。</summary>
public static class BuiltInFlows
{
    public static readonly FlowSnapshot Leave = DemoForm.Load<FlowSnapshot>("flow-leave.json");

    public static readonly FlowSnapshot Cancel = DemoForm.Load<FlowSnapshot>("flow-cancel.json");

    private static readonly FlowSnapshot[] All = [Leave, Cancel];

    public static FlowSnapshot? Find(int versionId) => All.FirstOrDefault(f => f.VersionId == versionId);

    public static IEnumerable<FlowListItem> List => All.Select(f =>
        new FlowListItem(f.FlowId, f.FlowName!, "內建", [new(f.VersionId, f.FlowVersion!, true, DateTime.UnixEpoch)]));
}
