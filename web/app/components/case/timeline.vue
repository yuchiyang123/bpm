<template>
  <ol class="tl">
    <li v-for="e in rows" :key="e.id" class="tl-item" :class="[`is-${e.tone}`, { 'is-now': e.now }]">
      <i aria-hidden="true" />
      <div class="tl-body">
        <div class="tl-head"><h3>{{ e.stage }}</h3><time :datetime="e.at">{{ formatTime(e.at) }}</time></div>
        <PersonChip v-if="e.who" :user="e.whoId" :name="e.who" :info="people[e.whoId ?? '']" />
        <p class="tl-act">
          <span class="tl-verb">{{ e.verb }}</span>
          <PersonChip v-if="e.target" :user="e.personId" :name="e.target" :info="people[e.personId ?? '']" />
        </p>
        <p v-if="e.said" class="tl-said">{{ e.said }}</p>
        <details v-if="e.filled.length" :open="e.type === 'completed'">
          <summary>{{ tr("填了 {0} 項", e.filled.length) }}</summary>
          <dl><template v-for="f in e.filled" :key="f.label"><dt>{{ f.label }}</dt><dd>{{ f.text }}</dd></template></dl>
        </details>
        <CaseFiles :files="e.files" />
      </div>
    </li>
  </ol>
</template>

<script setup lang="ts">
// 每一筆三行：哪一關、誰（部門 工號 姓名）、做了什麼。最新的在最上面。
import type { CaseEvent, CaseNode, CasePerson, FormSchema } from "~/types/bpm";
type Tone = "done" | "now" | "bad" | "back" | "side" | "quiet";
const props = defineProps<{ events: CaseEvent[]; nodes: CaseNode[]; schema: FormSchema; people: Record<string, CasePerson> }>();

const inputs = computed(() => inputsOf(props.schema));
const describe = (e: CaseEvent, now: boolean): { verb: string; tone: Tone; stage?: string; target?: string } => {
  switch (e.type) {
    case "submitted": return { stage: tr("申請"), verb: tr("送出申請"), tone: "done" };
    case "resubmitted": return { stage: tr("申請"), verb: tr("修改後重新送出"), tone: "done" };
    case "withdrawn": return { stage: tr("申請"), verb: tr("撤回案件"), tone: "bad" };
    case "finished": return { stage: tr("結案"), verb: tr("流程結束，案件結案"), tone: "done" };
    case "waiting": return now ? { verb: tr("等待處理"), tone: "now" } : { verb: tr("送到這一關"), tone: "quiet" };
    case "completed": return { verb: tr("完成這一關"), tone: "done" };
    case "autoPassed": return { verb: tr("自動通過"), tone: "quiet" };
    case "joining": return { verb: tr("等其他分支完成"), tone: "quiet" };
    case "notice": return { verb: tr("{0}：{1}", ACTION_NAMES[e.actionType ?? 1] ?? tr("通知"), e.message), tone: "quiet" };
    case "stuck": return { verb: tr("流程卡住了"), tone: "bad" };
    case "reopened": return { verb: tr("重新處理"), tone: "side" };
    case "transferred": return { verb: tr("轉給"), target: e.roleName, tone: "side" };
    case "signerAsked": return { verb: tr("請人加簽"), target: e.roleName, tone: "side" };
    case "signerCancelled": return { verb: tr("取消加簽"), target: e.roleName, tone: "side" };
    case "signerAgreed": return { verb: tr("加簽：同意"), tone: "done" };
    case "signerObjected": return { verb: tr("加簽：不同意"), tone: "bad" };
    case "returned": return { verb: e.roleName ? tr("退回到「{0}」", e.roleName) : tr("退回給申請人修改"), tone: "back" };
  }
};
/** 這一關後來有結果的，「等待處理」就不用再列一次。 */
const RESULTS = new Set(["completed", "returned", "stuck"]);
const rows = computed(() => {
  const later = (i: number, fit: (t: string) => boolean) => props.events.slice(i + 1).some((x) => x.nodeId === props.events[i]!.nodeId && fit(x.type));
  const waiting = new Set(props.nodes.filter((n) => n.state === "waiting").map((n) => n.nodeId));
  return props.events.flatMap((e, i) => {
    if (e.type === "waiting" && later(i, (t) => RESULTS.has(t))) return [];
    const now = e.type === "waiting" && waiting.has(e.nodeId ?? "") && !later(i, (t) => t === "transferred" || t === "waiting");
    const d = describe(e, now);
    return [{
      ...e, ...d, now, stage: d.stage ?? e.nodeName ?? "",
      // 等待的那一筆，寫的是要由誰處理
      who: now && !e.personId ? props.nodes.find((n) => n.nodeId === e.nodeId)?.roleName ?? e.roleName : e.type === "waiting" ? e.roleName : e.actorName, whoId: e.type === "waiting" ? e.personId : e.actorId,
      said: e.type === "notice" ? "" : e.message,
      filled: e.data ? inputs.value.filter((c) => c.key in e.data!).map((c) => ({ label: c.label, text: displayText(c, e.data![c.key]) })).filter((f) => f.text) : [],
    }];
  }).reverse();
});
</script>

<style scoped>
.tl-item { --c: var(--ui-text-muted); position: relative; display: grid; grid-template-columns: 1rem minmax(0, 1fr); gap: 0.85rem; padding-bottom: 1.5rem; }
.tl-item::before { content: ""; position: absolute; left: calc(0.5rem - 1px); top: 1.5rem; bottom: -0.3rem; width: 2px; background: var(--ui-border); }
.tl-item:last-child::before { display: none; }
.is-done { --c: var(--ui-text-highlighted); }
.is-now { --c: var(--ui-primary); }
.is-bad { --c: var(--ui-error); }
.is-back { --c: var(--ui-warning); }
i { width: 0.8rem; height: 0.8rem; margin: 0.4rem 0.1rem 0; border: 2px solid var(--c); border-radius: 50%; background: var(--c); }
.is-now i, .is-side i, .is-quiet i { background: var(--ui-bg); }
.tl-body { min-width: 0; }
.tl-head { display: flex; align-items: baseline; justify-content: space-between; gap: 1rem; }
h3 { font-size: 1.0625rem; font-weight: 700; line-height: 1.5; overflow-wrap: anywhere; }
time { flex: none; font-size: 0.8125rem; color: var(--ui-text-muted); font-variant-numeric: tabular-nums; }
.tl-act { display: flex; flex-wrap: wrap; align-items: center; gap: 0 0.6rem; }
.tl-verb { font-weight: 600; color: var(--c); overflow-wrap: anywhere; }
.is-quiet h3 { font-size: 0.9375rem; font-weight: 600; color: var(--ui-text-toned); }
.is-quiet .tl-verb { font-weight: 400; font-size: 0.9375rem; }
.tl-said { color: var(--ui-text); overflow-wrap: anywhere; white-space: pre-wrap; }
summary { width: fit-content; font-size: 0.875rem; color: var(--ui-text-muted); cursor: pointer; }
dl { display: grid; grid-template-columns: minmax(6rem, auto) 1fr; gap: 0.15rem 1rem; padding: 0.4rem 0; font-size: 0.9375rem; }
dt { color: var(--ui-text-muted); }
dd { color: var(--ui-text-highlighted); overflow-wrap: anywhere; white-space: pre-wrap; }
</style>
