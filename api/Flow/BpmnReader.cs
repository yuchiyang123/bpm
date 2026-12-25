using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Bpm.Api.Forms;
using Bpm.Api.Identity;

namespace Bpm.Api.Flow;

public sealed record BpmnImport(SaveOwnFlow Flow, Dictionary<string, StageSetting> Stages, List<string> Notes);

/// <summary>
/// 把 BPMN 2.0（Camunda、bpmn.io、Signavio 等匯出的 .bpmn）轉成這裡的流程草稿。
/// 這裡的流程沒有閘道，條件直接寫在連線上，所以閘道會併進連線；併不掉的留成自動通過的關卡。
/// 每一處簡化都寫在 Notes，由使用者在編輯器裡確認。
/// </summary>
public static partial class BpmnReader
{
    public const int MaxBytes = 4 * 1024 * 1024;
    private const int MaxNodes = 200;
    private const string Start = "__start", End = "__end";

    private enum Kind { Start, End, Manual, Auto, Passing, Dropped }
    private sealed record Item(string Id, string Name, string Type, Kind Kind, string? Default);
    private sealed record Link(string From, string To, ConditionGroup? Condition = null, string Id = "", string Name = "", string Expression = "");

    private static Kind? KindOf(XElement e) => e.Name.LocalName switch
    {
        "startEvent" => Kind.Start,
        "endEvent" => Kind.End,
        "boundaryEvent" => Kind.Dropped,
        "subProcess" when (string?)e.Attribute("triggeredByEvent") == "true" => Kind.Dropped,
        "task" or "userTask" or "manualTask" or "subProcess" or "transaction" or "adHocSubProcess" or "callActivity" => Kind.Manual,
        "serviceTask" or "sendTask" or "receiveTask" or "scriptTask" or "businessRuleTask" => Kind.Auto,
        "exclusiveGateway" or "inclusiveGateway" or "parallelGateway" or "complexGateway" or "eventBasedGateway" or "intermediateCatchEvent" or "intermediateThrowEvent" => Kind.Passing,
        _ => null,
    };

    public static BpmnImport Read(byte[] bytes, string fileName, RoleDirectory roles)
    {
        XElement root;
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(bytes), new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxBytes });
            root = XDocument.Load(reader).Root!;
        }
        catch (XmlException) { throw AppException.Invalid(L.T("打不開這個檔案，可能壞了，或不是 BPMN。")); }
        if (root.Name.LocalName != "definitions") throw AppException.Invalid(L.T("這不是 BPMN 2.0 檔案。請從畫流程的軟體匯出成「BPMN 2.0 XML」。"));

        static int Work(List<Item> x) => x.Count(i => i.Kind is Kind.Manual or Kind.Auto);
        var all = root.Elements().Where(e => e.Name.LocalName == "process").Select(p => (Process: p, Items: Items(p))).Where(x => Work(x.Items) > 0).OrderByDescending(x => Work(x.Items)).ToList();
        if (all.Count == 0) throw AppException.Invalid(L.T("檔案裡沒有任何關卡。"));
        var (process, list) = all[0];
        if (list.Count > 600) throw TooBig();

        var notes = new List<string>();
        if (all.Count > 1) notes.Add(L.T($"檔案裡有 {all.Count} 個流程，只拿關卡最多的那一個。流程之間互傳的訊息沒有帶進來。"));
        var items = list.ToDictionary(i => i.Id);
        void Note(IEnumerable<Item> which, Func<string, string> text)
        {
            var names = which.Select(Show).Distinct().ToList();
            if (names.Count > 0) notes.Add(text(string.Join(L.T("、"), names.Take(5).Select(n => $"「{n}」")) + (names.Count > 5 ? L.T($"等 {names.Count} 個") : "")));
        }
        Note(list.Where(i => i.Type is "subProcess" or "transaction" or "adHocSubProcess" or "callActivity" && i.Kind == Kind.Manual), n => L.T($"{n}是子流程，裡面的步驟沒有展開，整段當成一關。"));
        Note(list.Where(i => i.Kind == Kind.Dropped), n => L.T($"{n}是逾時或例外的處理，這裡沒有這種設定，沒有帶進來。"));
        Note(list.Where(i => i.Type.StartsWith("intermediate")), n => L.T($"{n}是等待或事件，這裡沒有這種設定，會直接往下走。"));

        var links = process.Elements().Where(e => e.Name.LocalName == "sequenceFlow").Select(e => new Link((string?)e.Attribute("sourceRef") ?? "", (string?)e.Attribute("targetRef") ?? "", null, (string?)e.Attribute("id") ?? "",
                Clean((string?)e.Attribute("name")), e.Elements().FirstOrDefault(x => x.Name.LocalName == "conditionExpression")?.Value.Trim() ?? ""))
            .Where(l => items.GetValueOrDefault(l.From) is { Kind: not (Kind.Dropped or Kind.End) } && items.GetValueOrDefault(l.To) is { Kind: not (Kind.Dropped or Kind.Start) }).ToList();
        links = Decide(list, links, items, notes);

        // 一個開始、一個結束
        (items[Start], items[End]) = (new(Start, "開始", "startEvent", Kind.Start, null), new(End, "結束", "endEvent", Kind.End, null));
        var starts = list.Where(i => i.Kind == Kind.Start && links.Any(l => l.From == i.Id)).ToList();
        links = [.. links.Select(l => l with
        {
            From = items[l.From].Kind == Kind.Start ? Start : l.From, To = items[l.To].Kind == Kind.End ? End : l.To,
            Condition = starts.Count > 1 && starts.FindIndex(s => s.Id == l.From) is >= 0 and var at ? And(Is("開始方式", starts[at].Name.Length > 0 ? starts[at].Name : $"方式 {at + 1}"), l.Condition) : l.Condition,
        })];
        if (starts.Count > 1) notes.Add(L.T($"有 {starts.Count} 種開始方式，合成一個開始，用「開始方式」這個欄位決定從哪裡走。"));
        if (starts.Count == 0)
        {
            notes.Add(L.T("檔案裡沒有開始，改從沒有上一步的關卡開始。"));
            var after = links.Select(l => l.To).ToHashSet();
            links.AddRange(list.Where(i => i.Kind is Kind.Manual or Kind.Auto or Kind.Passing && !after.Contains(i.Id)).Select(i => new Link(Start, i.Id)));
        }

        // 走不到的先拿掉；退回前面的留著，除非整圈都沒有人處理；走到底沒有下一步的接到結束
        var (reached, back) = Walk(links);
        Note(list.Where(i => i.Kind is Kind.Manual or Kind.Auto && !reached.Contains(i.Id)), n => L.T($"{n}從開始走不到，沒有帶進來。"));
        links.RemoveAll(l => !reached.Contains(l.From));
        Item Named(string id) { for (var i = 0; i < 20 && items[id].Kind == Kind.Passing && links.FirstOrDefault(l => l.From == id) is { } l; i++) id = l.To; return items[id]; }
        // 不經過要人處理的關卡，就能從退回的目的地走回來
        var onward = links.ToLookup(l => l.From, l => l.To);
        bool Endless(Link l)
        {
            var (seen, stack) = (new HashSet<string>(), new Stack<string>([l.To]));
            while (stack.TryPop(out var id))
            {
                if (items[id].Kind == Kind.Manual || !seen.Add(id)) continue;
                if (id == l.From) return true;
                foreach (var to in onward[id].Where(items.ContainsKey)) stack.Push(to);
            }
            return false;
        }
        back.RemoveWhere(l => !Endless(l));
        Note(back.Select(l => Named(l.To)), n => L.T($"有退回{n}的路線，但整圈都沒有人處理，會停不下來，所以改成「退回就結束」。"));
        links = [.. links.Select(l => back.Contains(l) ? l with { To = End } : l)];
        var going = links.Select(l => l.From).ToHashSet();
        links.AddRange(reached.Where(id => id != End && !going.Contains(id)).Select(id => new Link(id, End)));

        // 閘道和事件：只有一條進或一條出的，條件併到連線上
        for (var again = true; again;)
        {
            again = false;
            foreach (var id in reached.Where(id => items[id].Kind == Kind.Passing).ToList())
            {
                var (into, outOf) = (links.Where(l => l.To == id).ToList(), links.Where(l => l.From == id).ToList());
                if (into.Count != 1 && outOf.Count != 1) continue;
                links.RemoveAll(l => l.To == id || l.From == id);
                links.AddRange(into.SelectMany(a => outOf.Select(b => new Link(a.From, b.To, And(a.Condition, b.Condition)))));
                reached.Remove(id);
                again = true;
            }
        }
        Note(reached.Select(id => items[id]).Where(i => i.Kind == Kind.Passing), n => L.T($"{n}同時是會合又是分岔，留成自動通過的關卡。"));
        if (reached.Count > MaxNodes) throw TooBig();

        // 兩關之間只留一條線；原本有好幾條的，任何一條成立就走
        var edges = links.GroupBy(l => (l.From, l.To)).Select(g => new FlowEdge(g.Key.From, g.Key.To,
            g.Any(l => l.Condition is null) ? null : g.Count() == 1 ? g.First().Condition : new("OR", [], [.. g.Select(l => l.Condition!)]))).ToList();

        var lanes = process.Descendants().Where(e => e.Name.LocalName == "lane").SelectMany(l => l.Elements().Where(e => e.Name.LocalName == "flowNodeRef").Select(r => (Id: r.Value.Trim(), Name: Clean((string?)l.Attribute("name")))))
            .Where(x => x.Name.Length > 0).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Last().Name);
        var nodes = new List<FlowNode> { new(Start, "開始", NodeType.Start, 0, 0, []) };
        var stages = new Dictionary<string, StageSetting>();
        foreach (var i in list.Where(i => reached.Contains(i.Id)))
        {
            nodes.Add(new(i.Id, Show(i), NodeType.Stage, 0, 0, []));
            var manual = i.Kind == Kind.Manual;
            stages[i.Id] = new() { Mode = manual ? StageMode.Manual : StageMode.Auto, RoleId = !manual ? null : (lanes.GetValueOrDefault(i.Id) is { } lane ? roles.Guess(lane) : null) ?? roles.Guess(i.Name) };
        }
        nodes.Add(new(End, "結束", NodeType.End, 0, 0, []));
        if (stages.Count(s => s.Value is { Mode: StageMode.Manual, RoleId: null }) is > 0 and var unknown)
            notes.Add(L.T($"還有 {unknown} 關不知道由誰處理，要自己選。{(lanes.Count > 0 ? L.T($"原本的分工是：{string.Join(L.T("、"), lanes.Values.Distinct().Take(8))}。") : "")}"));

        var pool = root.Descendants().FirstOrDefault(e => e.Name.LocalName == "participant" && (string?)e.Attribute("processRef") == (string?)process.Attribute("id"));
        var name = new[] { Clean((string?)process.Attribute("name")), Clean((string?)pool?.Attribute("name")), Clean(Path.GetFileNameWithoutExtension(fileName)) }.FirstOrDefault(n => n.Length > 0) ?? L.T("匯入的流程");
        var flow = new SaveOwnFlow(name, nodes, edges, null);
        OwnFlows.Guard(flow);
        return new(flow, stages, notes);
    }

    private static AppException TooBig() => AppException.Invalid(L.T($"這張流程太大，最多 {MaxNodes} 關。請拆成幾張再匯入。"));

    private static List<Item> Items(XElement process) => [.. process.Elements()
        .Select(e => (E: e, Id: (string?)e.Attribute("id") ?? "", Kind: KindOf(e))).Where(x => x.Kind is not null && x.Id.Length is > 0 and <= 100 && x.Id is not (Start or End))
        .Select(x => new Item(x.Id, Clean((string?)x.E.Attribute("name")), x.E.Name.LocalName, x.Kind!.Value, (string?)x.E.Attribute("default"))).DistinctBy(i => i.Id)];

    /// <summary>有好幾個出口的地方：決定每一條的條件。看得懂的運算式照用，看不懂的用線上的文字當選項。</summary>
    private static List<Link> Decide(List<Item> list, List<Link> links, Dictionary<string, Item> items, List<string> notes)
    {
        var (fields, done, asked) = (new HashSet<string>(), new Dictionary<Link, ConditionGroup?>(ReferenceEqualityComparer.Instance), 0);
        string Unique(string s) { s = Clip(s, 90); var u = s; for (var n = 2; !fields.Add(u); n++) u = $"{s} {n}"; return u; }
        foreach (var g in list)
        {
            var outs = links.Where(l => l.From == g.Id).ToList();
            var gateway = g.Type is "exclusiveGateway" or "inclusiveGateway" or "complexGateway" or "eventBasedGateway";
            if (outs.Count < 2 || (!gateway && outs.All(l => l.Expression.Length == 0))) continue;
            string? field = null;
            string Field()
            {
                // 由前面那一關的人決定，就叫「某某關結果」，產生表單時才知道由誰填
                var from = g.Id;
                for (var i = 0; i < 20 && items[from].Kind == Kind.Passing && links.Where(l => l.To == from).Take(2).ToList() is [var one]; i++) from = one.From;
                asked++;
                return items[from] is { Kind: Kind.Manual, Name.Length: > 0 } owner ? Unique($"{Clip(owner.Name, 80)}結果") : Unique(g.Name.Length > 0 ? g.Name : "判斷");
            }
            var otherwise = outs.Find(l => l.Id.Length > 0 && l.Id == g.Default);
            var known = outs.Where(l => l != otherwise).Select(l => (Link: l, Leaf: Parse(l.Expression))).ToList();
            var values = new HashSet<string>();
            string Value(Link l) { var v = l.Name.Length > 0 ? l.Name : Show(items[l.To]); return values.Add(v) ? v : $"{v}（{Show(items[l.To])}）"; }
            var leaves = known.Where(x => gateway || x.Link.Expression.Length > 0)
                .Select(x => (x.Link, Leaf: x.Leaf ?? new(field ??= Field(), "=", Value(x.Link)))).ToList();
            foreach (var (l, leaf) in leaves) done[l] = new("AND", [leaf], []);
            // 「其他情況」：前面的都不成立才走
            if (otherwise is not null && leaves.Count > 0) done[otherwise] = new("AND", [.. leaves.Select(x => x.Leaf with { Op = Opposite(x.Leaf.Op) })], []);
        }
        if (asked > 0) notes.Add(L.T($"有 {asked} 個分岔，照線上的文字變成要選的欄位，例如「{fields.First()}」。選項可以在表單設計裡改名字。"));
        return [.. links.Select(l => l with { Condition = done.GetValueOrDefault(l) })];
    }

    private static string Opposite(string op) => op switch { "=" => "!=", "!=" => "=", ">" => "<=", ">=" => "<", "<" => ">=", _ => ">" };

    /// <summary>${amount > 1000}、=approved = "yes"、${!ok} 這類單一條件。複雜的不猜。</summary>
    private static ConditionLeaf? Parse(string s)
    {
        if (Compare().Match(s) is { Success: true } m) return new(m.Groups[1].Value, m.Groups[2].Value is "==" or "===" ? "=" : m.Groups[2].Value, m.Groups[3].Success && m.Groups[3].Length > 0 ? m.Groups[3].Value : m.Groups[4].Value);
        return Flag().Match(s) is { Success: true } f ? new(f.Groups[2].Value, "=", f.Groups[1].Length > 0 ? "false" : "true") : null;
    }

    /// <summary>從開始往下走：走得到哪些，哪些連線是往回走的。</summary>
    private static (HashSet<string> Reached, HashSet<Link> Back) Walk(List<Link> links)
    {
        var (state, back, next) = (new Dictionary<string, bool>(), new HashSet<Link>(ReferenceEqualityComparer.Instance), links.ToLookup(l => l.From));
        void Visit(string id)
        {
            state[id] = true;
            foreach (var l in next[id])
                if (!state.TryGetValue(l.To, out var open)) Visit(l.To);
                else if (open) back.Add(l);
            state[id] = false;
        }
        Visit(Start);
        return ([.. state.Keys], back);
    }

    private static string Clip(string s, int max) => s.Length > max ? s[..max] : s;
    private static string Clean(string? s) => Clip(Blank().Replace(s ?? "", " ").Trim(), 100);
    private static string Show(Item i) => i.Name.Length > 0 ? i.Name : i.Type switch { "startEvent" => L.T("開始"), "endEvent" => L.T("結束"), _ when i.Kind == Kind.Passing => L.T("分岔"), _ when i.Kind == Kind.Dropped => L.T("沒有名稱的事件"), _ => L.T("沒有名稱的關卡") };
    private static ConditionGroup Is(string field, string value) => new("AND", [new(field, "=", value)], []);
    private static ConditionGroup? And(ConditionGroup? a, ConditionGroup? b) => a is null ? b : b is null ? a : new("AND", [.. a.Leaves ?? [], .. b.Leaves ?? []], []);

    [GeneratedRegex(@"\s+")] private static partial Regex Blank();
    [GeneratedRegex(@"^\s*(?:[$#]\{|=)?\s*([\p{L}_][\p{L}\p{N}_.]{0,80})\s*(===?|!=|>=|<=|=|>|<)\s*(?:[""']([^""']{0,200})[""']|(-?\d+(?:\.\d+)?|true|false))\s*\}?\s*$")] private static partial Regex Compare();
    [GeneratedRegex(@"^\s*[$#]\{\s*(!|not\s+)?\s*([\p{L}_][\p{L}\p{N}_.]{0,80})\s*\}\s*$")] private static partial Regex Flag();
}
