// 公開的真實流程紀錄：每種流程寫「有哪些關卡」和「紀錄裡的事件是哪一關、之後去哪裡」。
// 關卡的 next 是「結果 → 下一關」。只有一個去處就不用填結果；去處是陣列代表同時送出去。
// 流程圖表達不了的紀錄一律跳過，不硬湊。
import { gunzipSync } from "node:zlib";

const TU4 = "https://data.4tu.nl/file/";
const attrs = (xml) => Object.fromEntries([...xml.matchAll(/key="([^"]+)" value="([^"]*)"/g)].map((m) => [m[1], m[2].replaceAll("&amp;", "&").replaceAll("&lt;", "<").replaceAll("&gt;", ">").replaceAll("&quot;", '"').replaceAll("&apos;", "'")]));
const xes = (raw) => {
  const text = (raw[0] === 0x1f && raw[1] === 0x8b ? gunzipSync(raw) : raw).toString();
  return text.split("<trace>").slice(1).filter((t) => t.includes("</trace>")).map((t) => {
    const [head, ...events] = t.split("<event>");
    return { head: attrs(head), events: events.map(attrs).map((e) => ({ ...e, name: e["concept:name"], at: new Date(e["time:timestamp"]).getTime() })) };
  });
};
const known = (v) => (!v || v === "UNKNOWN" ? "" : v);
const money = (v) => Math.round(Number(v) * 100) / 100;

/** 一關接一關的紀錄。每一步的去處就是下一步；最後一步要自己寫清楚 go，寫 null 代表停在那裡。 */
function line(at, steps) {
  for (const [i, s] of steps.entries()) {
    const next = steps[i + 1]?.stage;
    if (s.go && next && s.go !== next) return null;
    s.go ??= next;
  }
  return steps.length ? { at, go: steps[0].stage, steps } : null;
}

// ---- TU/e：送出 → 初審 → 預算負責人 → 主管，任何一關都可能退回補正 ----
const Who = { ADMINISTRATION: "admin", PRE_APPROVER: "pre", "BUDGET OWNER": "budget", SUPERVISOR: "boss" };
function approvals(events, prefix) {
  const steps = [];
  let open = false; // 已經退回，等申請人補正
  for (const [i, e] of events.entries()) {
    const name = e.name.replace(prefix, "");
    if (name === "SUBMITTED by EMPLOYEE") { if (i) { if (!open) return null; open = false; steps.push({ stage: "fix", at: e.at }); } continue; }
    if (name === "REJECTED by EMPLOYEE") { if (!open) return null; if (i === events.length - 1) { open = false; steps.push({ stage: "fix", at: e.at, go: "drop" }); } continue; }
    if (name === "Request Payment") continue;
    if (name === "Payment Handled") { steps.push({ stage: "pay", at: e.at, go: "end" }); continue; }
    const m = name.match(/^(APPROVED|REJECTED|FINAL_APPROVED) by (.+)$/), stage = Who[m?.[2]];
    if (!stage || open) return null;
    if (m[1] === "REJECTED") { open = true; steps.push({ stage, at: e.at, go: "fix" }); }
    else if ((m[1] === "FINAL_APPROVED") !== (stage === "boss")) return null;
    else steps.push({ stage, at: e.at, go: stage === "boss" ? "pay" : undefined });
  }
  return steps;
}
const First = { 行政初審: "admin", 指定人員預審: "pre", 不用初審: "boss" };
const checked = { 核准: "boss", "核准，再給預算負責人看": "budget", 退回: "fix" };
const claimStages = (y) => ({
  admin: { name: "行政初審", role: "intake", x: 120, y, next: checked },
  pre: { name: "指定人員預審", role: "manager", x: 420, y, next: checked },
  budget: { name: "預算負責人", role: "finance", x: 120, y: y + 170, next: { 核准: "boss", 退回: "fix" } },
  boss: { name: "主管核准", role: "@manager", x: 420, y: y + 330, next: { 核准: "pay", 退回: "fix" } },
  fix: { name: "申請人補正", role: "@applicant", x: 780, y: y + 170, next: { "重新送出，行政初審": "admin", "重新送出，指定人員預審": "pre", "重新送出，不用初審": "boss", 放棄: "drop" } },
  pay: { name: "付款", role: "finance", x: 420, y: y + 490, next: { 付款: "end" } },
  drop: { name: "放棄報銷", x: 780, y: y + 490, next: { 結束: "end" } },
  end: { name: "結束", x: 600, y: y + 640 },
});
const numbered = [["單號", "text"], ["金額", "number", "金額（歐元）"], ["預算編號", "text"]];
const claim = (prefix, amount, budget) => (raw) => xes(raw).map(({ head, events }) => {
  const steps = events[0]?.name === `${prefix}SUBMITTED by EMPLOYEE` ? approvals(events, prefix) : null;
  return steps && { no: head["concept:name"], values: { 金額: money(head[amount]), 預算編號: known(head[budget]) }, ...line(events[0].at, steps) };
});

const TUE = "荷蘭恩荷芬理工大學（TU/e）";
const BPI2020 = "van Dongen, B.F. (2020). BPI Challenge 2020. 4TU.ResearchData. CC BY-NC 4.0. ";
export const travel = "差旅報銷（TU/e 2018）";

export const flows = [
  {
    name: travel, category: "差旅", from: TUE, ask: "初審方式", start: "送出報銷", first: First, stages: claimStages(150), fields: numbered,
    file: "DomesticDeclarations.xes.gz", url: `${TU4}6a0a26d2-82d0-4018-b1cd-89afb0e8627f/6eeb0328-f991-48c7-95f2-35033504036e`, md5: "6a78c39491498363ce4788e0e8ca75ef",
    cite: `${BPI2020}https://doi.org/10.4121/uuid:3f422315-ed9d-4882-891f-e180b5b4feb5`, read: claim("Declaration ", "Amount", "BudgetNumber"),
  },
  {
    name: "國外差旅（TU/e 2018）", category: "差旅", from: TUE, ask: "出差初審方式", start: "申請出差", first: { 行政初審: "goAdmin", 指定人員預審: "goPre", 不用初審: "goBoss" }, fields: numbered,
    stages: {
      goAdmin: { name: "出差行政初審", role: "intake", x: 120, y: 150, next: { 核准: "goBoss", "核准，再給預算負責人看": "goBudget" } },
      goPre: { name: "出差指定人員預審", role: "manager", x: 420, y: 150, next: { 核准: "goBoss", "核准，再給預算負責人看": "goBudget" } },
      goBudget: { name: "出差預算負責人", role: "finance", x: 120, y: 320, next: { 核准: "goBoss" } },
      goBoss: { name: "出差主管核准", role: "@manager", x: 420, y: 480, next: { 核准: "claim", "核准，再給處長看": "goHead" } },
      goHead: { name: "處長核准出差", role: "director", x: 120, y: 640, next: { 核准: "claim" } },
      claim: { name: "回來後填報銷", role: "@applicant", x: 420, y: 800, next: First },
      ...claimStages(960),
    },
    file: "InternationalDeclarations.xes.gz", url: `${TU4}91fd1fa8-4df4-4b1a-9a3f-0116c412378f/d45ee7dc-952c-4885-b950-4579a91ef426`, md5: "1ec65e046f70bb399cc6d2c154cd615a",
    cite: `${BPI2020}https://doi.org/10.4121/uuid:2bbf8f6a-fc50-48eb-aa9e-c4ea5ef7e8c5`,
    read: (raw) => xes(raw).map(({ head, events }) => {
      const Go = { ADMINISTRATION: "goAdmin", PRE_APPROVER: "goPre", "BUDGET OWNER": "goBudget", SUPERVISOR: "goBoss", DIRECTOR: "goHead" };
      const useful = events.filter((e) => !["Start trip", "End trip", "Send Reminder"].includes(e.name));
      const cut = useful.findIndex((e) => e.name.startsWith("Declaration "));
      const permit = cut < 0 ? useful : useful.slice(0, cut), rest = cut < 0 ? [] : useful.slice(cut);
      if (permit[0]?.name !== "Permit SUBMITTED by EMPLOYEE" || !rest.length || rest.some((e) => e.name.startsWith("Permit "))) return null;
      const go = permit.slice(1).map((e) => ({ stage: Go[e.name.match(/^Permit (?:FINAL_)?APPROVED by (.+)$/)?.[1]], at: e.at }));
      const steps = rest[0].name === "Declaration SUBMITTED by EMPLOYEE" && go.every((s) => s.stage) ? approvals(rest, "Declaration ") : null;
      return steps && { no: head["concept:name"], values: { 金額: money(head.Amount), 預算編號: known(head.BudgetNumber) }, ...line(permit[0].at, [...go, { stage: "claim", at: rest[0].at }, ...steps]) };
    }),
  },
  {
    name: "請款單（TU/e 2018）", category: "財務", from: TUE, ask: "初審方式", start: "送出請款", first: First, stages: claimStages(150), fields: [["單號", "text"], ["金額", "number", "金額（歐元）"], ["專案", "text"]],
    file: "RequestForPayment.xes.gz", url: `${TU4}a6f651a7-5ce0-4bc6-8be1-a7747effa1cc/7b1f2e56-e4a8-43ee-9a09-6e64f45a1a98`, md5: "2eb4dd20e70b8de4e32cc3c239bde7f2",
    cite: `${BPI2020}https://doi.org/10.4121/uuid:895b26fb-6f25-46eb-9e48-0dca26fcd030`,
    read: (raw) => xes(raw).map(({ head, events }) => {
      const steps = events[0].name === "Request For Payment SUBMITTED by EMPLOYEE" ? approvals(events, "Request For Payment ") : null;
      return steps && { no: head["concept:name"], values: { 金額: money(head.RequestedAmount), 專案: known(head.Project) }, ...line(events[0].at, steps) };
    }),
  },
  {
    name: "個人貸款申請（荷蘭銀行 2012）", category: "貸款", from: "荷蘭一家金融機構", start: "送出貸款申請", first: { 送出: "screen" }, fields: [["單號", "text"], ["金額", "number", "申請金額（歐元）"]],
    stages: {
      screen: { name: "初步審查", role: "intake", x: 420, y: 150, next: { 通過: "complete", 婉拒: "declined", 客戶取消: "cancelled" } },
      complete: { name: "補齊申請資料", role: "intake", x: 420, y: 300, next: { 資料齊全: "offer", 婉拒: "declined", 客戶取消: "cancelled" } },
      offer: { name: "製作報價", role: "finance", x: 420, y: 450, next: { 寄出報價: "reply", 婉拒: "declined", 客戶取消: "cancelled" } },
      reply: { name: "等客戶回覆", role: "intake", x: 420, y: 600, next: { 寄回同意書: "assess", 重新報價: "offer", 婉拒: "declined", 客戶取消: "cancelled" } },
      assess: { name: "信用審核", role: "compliance", x: 420, y: 750, next: { 核准: "payout", 重新報價: "offer", 婉拒: "declined", 客戶取消: "cancelled" } },
      payout: { name: "開戶撥款", role: "finance", x: 420, y: 900, next: { 撥款: "end" } },
      declined: { name: "婉拒", x: 100, y: 900, next: { 結束: "end" } },
      cancelled: { name: "客戶取消", x: 740, y: 900, next: { 結束: "end" } },
      end: { name: "結束", x: 420, y: 1050 },
    },
    file: "BPI_Challenge_2012.xes.gz", url: `${TU4}533f66a4-8911-4ac7-8612-1235d65d1f37/3276db7f-8bee-4f2b-88ee-92dbffb5a893`, md5: "74c7ba9aba85bfcb181a22c9d565e5b5",
    cite: "van Dongen, B.F. (2012). BPI Challenge 2012. 4TU.ResearchData. 4TU General Terms of Use（非商業）. https://doi.org/10.4121/uuid:3926db30-f712-4394-aebc-75976070e91f",
    read: (raw) => {
      const stop = { A_DECLINED: "declined", A_CANCELLED: "cancelled" }, yes = ["O_ACCEPTED", "A_APPROVED", "A_REGISTERED", "A_ACTIVATED"];
      const table = { screen: { A_PREACCEPTED: "complete" }, complete: { A_ACCEPTED: "offer" }, offer: { O_SENT: "reply" }, reply: { O_SENT_BACK: "assess", O_CREATED: "offer" }, assess: { O_CREATED: "offer", ...Object.fromEntries(yes.map((n) => [n, "payout"])) } };
      return xes(raw).map(({ head, events }) => {
        const steps = [];
        let at = "screen";
        for (const e of events) {
          if (at === "reply" && yes.includes(e.name)) return null; // 沒有寄回同意書就核准，流程圖沒有這條路
          const go = table[at]?.[e.name] ?? (table[at] && stop[e.name]);
          if (go) { steps.push({ stage: at, at: e.at, go }); at = go; }
        }
        if (at === "payout") { const done = events.filter((e) => yes.includes(e.name)); if (done.length === 4) steps.push({ stage: "payout", at: done.at(-1).at, go: "end" }); }
        return { no: head["concept:name"], values: { 金額: Number(head.AMOUNT_REQ) }, ...line(events[0].at, steps) };
      });
    },
  },
  {
    name: "採購到付款（跨國塗料公司 2018）", category: "採購", from: "荷蘭一家跨國塗料公司", ask: "廠商要先確認訂單", start: "建立採購單", first: { 要: "confirm", 不用: ["receive", "invoice"] },
    fields: [["單號", "text"], ["金額", "number", "金額（歐元）"], ["廠商", "text"], ["採購類別", "text"], ["品項類型", "text"]],
    stages: {
      confirm: { name: "廠商確認訂單", role: "procurement", x: 420, y: 150, next: { 確認: ["receive", "invoice"] } },
      receive: { name: "收貨", role: "warehouse", x: 200, y: 320, next: { 收到: "match" } },
      invoice: { name: "登記發票", role: "finance", x: 640, y: 320, next: { 登記: "match" } },
      match: { name: "三方核對", role: "finance", x: 420, y: 490, next: { 相符: "pay", "有差異，先凍結付款": "release" } },
      release: { name: "解除付款凍結", role: "procurement", x: 700, y: 640, next: { 解除: "pay" } },
      pay: { name: "付款", role: "finance", x: 420, y: 790, next: { 付款: "end" } },
      end: { name: "結束", x: 420, y: 940 },
    },
    // 原檔 728 MB，只抓前面 40 MB，大約一萬兩千筆採購
    file: "BPI_Challenge_2019.part.xes", url: `${TU4}35ed7122-966a-484e-a0e1-749b64e3366d/864493d1-3a58-47f6-ad6f-27f95f995828`, range: 40 * 1024 * 1024,
    cite: "van Dongen, B.F. (2019). BPI Challenge 2019. 4TU.ResearchData. CC BY 4.0. https://doi.org/10.4121/uuid:d06aff4b-79f0-45e6-8ec8-e19730c248f1",
    read: (raw) => xes(raw).map(({ head, events }) => {
      const at = {};
      for (const e of events) { if (e.name in at) return null; at[e.name] = e.at; }
      const { "Create Purchase Order Item": made, "Receive Order Confirmation": ok, "Record Goods Receipt": got, "Record Invoice Receipt": bill, "Remove Payment Block": free, "Clear Invoice": paid, "Delete Purchase Order Item": gone, "Vendor creates invoice": _, ...other } = at;
      if (!made || Object.keys(other).length || head["Item Category"] === "Consignment") return null;
      const item = { no: head["concept:name"], values: { 金額: money(events[0]["Cumulative net worth (EUR)"]), 廠商: head.Name, 採購類別: head["Spend area text"], 品項類型: head["Item Type"] }, at: made, go: ok ? "confirm" : "receive", steps: [] };
      if (gone) return Object.keys(at).length === 2 ? { ...item, withdrawn: gone } : null;
      if (paid && !(got && bill)) return null;
      const steps = [ok && { stage: "confirm", at: ok, go: "receive" }, ...[got && { stage: "receive", at: got, go: "match" }, bill && { stage: "invoice", at: bill, go: "match" }].filter(Boolean).sort((a, b) => a.at - b.at)].filter(Boolean);
      if (paid || free) steps.push({ stage: "match", at: Math.max(got, bill), go: free ? "release" : "pay" });
      if (free) steps.push({ stage: "release", at: free, go: "pay" });
      if (paid) steps.push({ stage: "pay", at: paid, go: "end" });
      return { ...item, steps };
    }),
  },
  {
    name: "客服工單（義大利軟體公司）", category: "客服", from: "義大利一家軟體公司", start: "建立工單", first: { 送出: "rate" }, fields: [["單號", "text"], ["嚴重程度", "text"], ["客戶", "text"], ["產品", "text"], ["服務等級", "text"]],
    stages: {
      rate: { name: "判斷嚴重程度", role: "intake", x: 420, y: 150, next: { 交給工程師: "work", 直接解決: "solve", 先等待: "wait" } },
      work: { name: "工程師處理", role: "it", x: 420, y: 320, next: { 處理完: "solve", 等待客戶或廠商: "wait", 需要升級版本: "upgrade", 是軟體的問題: "bug" } },
      wait: { name: "等待回覆", role: "it", x: 120, y: 470, next: { 繼續處理: "work", 已經解決: "solve" } },
      upgrade: { name: "升級版本", role: "it", x: 720, y: 420, next: { 已經解決: "solve", 繼續處理: "work" } },
      bug: { name: "開軟體異常單", role: "it", x: 720, y: 560, next: { 已經解決: "solve", 繼續處理: "work" } },
      solve: { name: "回報解決方式", role: "it", x: 420, y: 650, next: { 可以結案: "close", 重新處理: "work", 先等待: "wait" } },
      close: { name: "結案", role: "intake", x: 420, y: 800, next: { 結案: "end" } },
      end: { name: "結束", x: 420, y: 950 },
    },
    file: "helpdesk-italy.csv", url: `${TU4}94ee26c8-78f6-4387-b32b-f028f2103a2c/697ff9af-fca0-4363-bd84-e81735d27e9f`, md5: "a91d74377c55be5cbdfda05dae69db30",
    cite: "Polato, M. (2017). Dataset belonging to the help desk log of an Italian Company. 4TU.ResearchData. 4TU General Terms of Use（非商業）. https://doi.org/10.4121/uuid:0c60edf1-6f83-4e75-9367-4c63b3e9d5bb",
    read: (raw) => {
      const Stage = { "Assign seriousness": "rate", "Take in charge ticket": "work", Wait: "wait", "Require upgrade": "upgrade", "Create SW anomaly": "bug", "Resolve ticket": "solve", Closed: "close" };
      const rows = raw.toString().trim().split(/\r?\n/).slice(1).map((l) => l.split(","));
      return [...Map.groupBy(rows, (r) => r[0])].map(([no, list]) => {
        const steps = [];
        for (const r of list) {
          const stage = Stage[r[1]], at = Date.parse(r[3].replaceAll("/", "-").replace(" ", "T") + "+01:00");
          if (!stage) return null;
          if (steps.at(-1)?.stage === stage) steps.at(-1).at = at; else steps.push({ stage, at }); // 同一關連續記好幾次，算一次
        }
        if (steps.at(-1).stage !== "close" || steps[0].stage !== "rate") return null;
        steps.at(-1).go = "end";
        const r = list[0];
        return { no, values: { 嚴重程度: r[7], 客戶: r[8].replace("Value", "Customer"), 產品: r[9].replace("Value", "Product"), 服務等級: r[12] }, ...line(steps[0].at, steps) };
      });
    },
  },
  {
    name: "問題處理（Volvo IT）", category: "資訊", from: "Volvo IT 比利時", ask: "開單之後", start: "開問題單", first: { 直接處理: "work", 先排隊: "queue" }, fields: [["單號", "text"], ["影響程度", "text"], ["產品", "text"]],
    stages: {
      queue: { name: "排隊等人接手", role: "it", x: 120, y: 150, next: { 接手處理: "work" } },
      work: { name: "處理中", role: "it", x: 420, y: 300, next: { 解決了: "end", 轉給別組: "queue", 指派給專人: "assigned", 等待外部: "wait" } },
      assigned: { name: "專人準備處理", role: "it", x: 720, y: 150, next: { 開始處理: "work", 解決了: "end", 等待外部: "wait" } },
      wait: { name: "等待外部回覆", role: "it", x: 720, y: 450, next: { 繼續處理: "work", 解決了: "end" } },
      end: { name: "結案", x: 420, y: 620 },
    },
    file: "BPI_Challenge_2013_closed_problems.xes.gz", url: `${TU4}1987a2a6-9f5b-4b14-8d26-ab7056b17929/8b99119d-9525-452e-bc8f-236ac76fa9c9`, md5: "4f9c35942f42cb90d911ee4936bbad87",
    cite: "Steeman, W. (2013). BPI Challenge 2013, closed problems. 4TU.ResearchData. 4TU General Terms of Use（非商業）. https://doi.org/10.4121/uuid:c2c3b154-ab26-4b31-a0e8-8f2350ddac11",
    read: (raw) => {
      // 紀錄寫的是「進入」某個狀態，所以下一筆的時間才是這一關做完的時間
      const Stage = { "In Progress": "work", "Awaiting Assignment": "queue", Assigned: "assigned", Wait: "wait", Closed: "end" };
      return xes(raw).map(({ head, events }) => {
        const seen = [];
        for (const e of events) { const stage = Stage[e["lifecycle:transition"]]; if (!stage) return null; if (seen.at(-1)?.stage !== stage) seen.push({ stage, at: e.at }); }
        if (seen.findIndex((s) => s.stage === "end") !== seen.length - 1 || seen.length < 2) return null;
        const { impact, product } = events[0];
        return { no: head["concept:name"], values: { 影響程度: impact, 產品: product }, ...line(seen[0].at, seen.slice(0, -1).map((s, i) => ({ stage: s.stage, at: seen[i + 1].at, go: seen[i + 1].stage }))) };
      });
    },
  },
];

// ---- 變成系統的流程圖和表單 ----
const list = (go) => [go].flat();
const field = (stage) => `${stage.name}結果`;
const choices = (next) => (Object.keys(next ?? {}).length > 1 ? Object.keys(next) : null);
/** 走到 go 要選哪個結果；只有一條路就不用選。undefined 代表流程圖沒有這條路。 */
export const answer = (next, go) => { const hit = Object.entries(next).find(([, to]) => list(to).includes(go)); return hit && (choices(next) ? hit[0] : null); };

export function design(def) {
  const when = (key, value) => (value ? { operator: "AND", leaves: [{ field: key, op: "=", value }], groups: [] } : null);
  const out = (id, key, next) => Object.entries(next ?? {}).flatMap(([label, to]) => list(to).map((t) => ({ sourceNodeId: id, targetNodeId: t, condition: when(key, choices(next) && label) })));
  const stages = Object.entries(def.stages);
  const node = (id, stageName, type, x, y) => ({ id, stageName, type, positionX: x, positionY: y, rules: [] });
  const pick = (key, next, on) => ({ id: key, type: "radio", key, label: key, width: 12, required: true, options: choices(next).map((o) => ({ value: o, label: o })), ...(on && { stages: [on] }) });
  return {
    flow: {
      name: def.name,
      nodes: [node("start", def.start, 0, 420, 0), ...stages.map(([id, s]) => node(id, s.name, id === "end" ? -1 : 1, s.x, s.y))],
      edges: [...out("start", def.ask, def.first), ...stages.flatMap(([id, s]) => out(id, field(s), s.next))],
    },
    components: [
      ...def.fields.map(([key, type, label], i) => ({ id: key, type, key, label: label ?? key, width: 6, ...(i === 0 && { required: true }) })),
      ...(choices(def.first) ? [pick(def.ask, def.first)] : []),
      ...stages.filter(([, s]) => choices(s.next)).map(([id, s]) => pick(field(s), s.next, id)),
    ],
    roles: Object.fromEntries(stages.filter(([id]) => id !== "end").map(([id, s]) => [id, s.role ?? null])),
  };
}

/** 讀出每一件，附上每一關要填的值。時間倒著走、或流程圖沒有的路，都不要。 */
export function cases(def, raw) {
  const all = def.read(raw);
  const fit = all.filter((c) => {
    if (!c?.steps || !(c.steps.length || c.withdrawn)) return false;
    const times = [c.at, ...c.steps.map((s) => s.at), ...(c.withdrawn ? [c.withdrawn] : [])];
    if (times.some((t, i) => !(t > Date.UTC(2005, 0) && t < Date.UTC(2022, 0)) || (i && t < times[i - 1]))) return false;
    const first = answer(def.first, c.go);
    if (first === undefined) return false;
    c.values = { 單號: c.no, ...c.values, ...(first && { [def.ask]: first }) };
    for (const s of c.steps) {
      const stage = def.stages[s.stage], result = s.go && stage?.role ? answer(stage.next, s.go) : undefined;
      if (result === undefined) return false;
      s.values = result ? { [field(stage)]: result } : {};
    }
    c.finished = !!c.withdrawn || !def.stages[c.steps.at(-1).go].role;
    return true;
  });
  return { total: all.length, fit };
}

/** 從頭到尾平均挑，沒做完的最多放一點點，不然待辦會被塞滿。 */
export function sample(fit, count) {
  const spread = (list, n) => (list.length <= n ? list : Array.from({ length: n }, (_, i) => list[Math.floor((i * list.length) / n)]));
  const open = spread(fit.filter((c) => !c.finished), Math.max(1, Math.round(count / 50)));
  return [...spread(fit.filter((c) => c.finished), count - open.length), ...open];
}
