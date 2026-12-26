<template>
  <ol class="tl">
    <li v-for="e in rows" :key="e.id" class="tl-item" :class="`is-${e.type}`">
      <i aria-hidden="true" />
      <div class="tl-body">
        <p class="tl-line">
          <span>{{ e.text }}</span>
          <time :datetime="e.at" class="tl-time">{{ formatTime(e.at) }}</time>
        </p>
        <p v-if="e.type === 'stuck'" class="tl-reason">{{ e.message }}</p>
        <p v-else-if="e.message && SAID.has(e.type)" class="tl-said">{{ e.message }}</p>
        <details v-if="e.filled.length" :open="e.type === 'completed'">
          <summary>{{ tr("填了 {0} 項", e.filled.length) }}</summary>
          <dl><template v-for="f in e.filled" :key="f.label"><dt>{{ f.label }}</dt><dd>{{ f.text }}</dd></template></dl>
        </details>
      </div>
    </li>
  </ol>
</template>

<script setup lang="ts">
import type { CaseEvent, FormSchema } from "~/types/bpm";
const props = defineProps<{ events: CaseEvent[]; schema: FormSchema; applicant: string }>();

/** 這幾種的 message 是人寫的原因或意見，另起一行。 */
const SAID = new Set(["transferred", "signerAsked", "signerAgreed", "signerObjected", "returned"]);
const inputs = computed(() => inputsOf(props.schema));
// 角色名稱已經是這個人（或他代理的人）時不重複寫
const as = (e: CaseEvent) => (!e.roleName || e.actorName?.includes(e.roleName.split(/（| \(/)[0]!) ? " " : tr("（{0}）", e.roleName));
const describe = (e: CaseEvent) => {
  switch (e.type) {
    case "submitted": return tr("{0} 送出申請", e.actorName);
    case "waiting": return tr("「{0}」等{1}處理", e.nodeName, e.roleName);
    case "completed": return tr("{0}{1}完成「{2}」", e.actorName, as(e), e.nodeName);
    case "autoPassed": return tr("「{0}」自動通過", e.nodeName);
    case "joining": return tr("「{0}」等其他分支完成", e.nodeName);
    case "notice": return tr("{0}：{1}（{2}）", ACTION_NAMES[e.actionType ?? 1] ?? tr("通知"), e.message, e.nodeName);
    case "stuck": return tr("流程卡在「{0}」", e.nodeName);
    case "finished": return tr("流程結束，案件結案");
    case "withdrawn": return tr("{0} 撤回案件", e.actorName);
    case "transferred": return tr("{0} 把「{1}」轉給{2}", e.actorName, e.nodeName, e.roleName);
    case "signerAsked": return tr("{0} 請{1}加簽「{2}」", e.actorName, e.roleName, e.nodeName);
    case "signerAgreed": return tr("{0} 加簽「{1}」：同意", e.actorName, e.nodeName);
    case "signerObjected": return tr("{0} 加簽「{1}」：不同意", e.actorName, e.nodeName);
    case "signerCancelled": return tr("{0} 取消請{1}加簽", e.actorName, e.roleName);
    case "returned": return e.roleName ? tr("{0} 從「{1}」退回到「{2}」", e.actorName, e.nodeName, e.roleName) : tr("{0} 從「{1}」退回給申請人", e.actorName, e.nodeName);
    case "resubmitted": return tr("{0} 修改後重新送出", e.actorName);
    case "reopened": return tr("{0} 重新處理「{1}」", e.actorName, e.nodeName);
  }
};
const rows = computed(() => props.events.map((e) => ({
  ...e, text: describe(e),
  filled: e.data ? inputs.value.filter((c) => c.key in e.data!).map((c) => ({ label: c.label, text: displayText(c, e.data![c.key]) })).filter((f) => f.text) : [],
})).reverse());
</script>

<style scoped>
.tl-item { position: relative; display: grid; grid-template-columns: 1rem 1fr; gap: 0.85rem; padding-bottom: 1.1rem; }
.tl-item::before { content: ""; position: absolute; left: 0.45rem; top: 1.3rem; bottom: -0.3rem; width: 1px; background: var(--ui-border-accented); }
.tl-item:last-child::before { display: none; }
i { width: 0.65rem; height: 0.65rem; margin: 0.45rem 0.15rem 0; border: 1.5px solid var(--ui-text-muted); border-radius: 50%; background: var(--ui-bg); }
.is-completed i, .is-submitted i, .is-resubmitted i, .is-finished i { background: var(--ui-text-highlighted); border-color: var(--ui-text-highlighted); }
.is-stuck i { background: var(--ui-error); border-color: var(--ui-error); }
.is-waiting i { border-color: var(--ui-primary); }
.is-notice i, .is-autoPassed i { width: 0.35rem; height: 0.35rem; margin: 0.6rem 0.3rem 0; }
.tl-line { display: flex; justify-content: space-between; gap: 1rem; color: var(--ui-text-highlighted); }
.is-notice .tl-line, .is-autoPassed .tl-line, .is-waiting .tl-line, .is-joining .tl-line { color: var(--ui-text-toned); }
.is-completed .tl-line, .is-submitted .tl-line, .is-resubmitted .tl-line, .is-returned .tl-line, .is-finished .tl-line { font-weight: 600; }
.tl-time { flex: none; font-size: 0.8125rem; font-weight: 400; line-height: 2.1; color: var(--ui-text-muted); font-variant-numeric: tabular-nums; }
.tl-reason { color: var(--ui-error); font-size: 0.9375rem; }
.tl-said { color: var(--ui-text-toned); font-size: 0.9375rem; overflow-wrap: anywhere; white-space: pre-wrap; }
summary { font-size: 0.875rem; color: var(--ui-text-muted); cursor: pointer; }
dl { display: grid; grid-template-columns: minmax(6rem, auto) 1fr; gap: 0.15rem 1rem; padding: 0.4rem 0; font-size: 0.9375rem; }
dt { color: var(--ui-text-muted); }
dd { color: var(--ui-text-highlighted); overflow-wrap: anywhere; white-space: pre-wrap; }
</style>
