<template>
  <ol class="tl">
    <li v-for="e in rows" :key="e.id" class="tl-item" :class="`is-${e.type}`" @pointerenter="emit('focus', e.nodeId ?? null)" @pointerleave="emit('focus', null)">
      <i aria-hidden="true" />
      <div class="tl-body">
        <p class="tl-line">
          <span>{{ e.text }}</span>
          <time :datetime="e.at" class="tl-time">{{ formatTime(e.at) }}</time>
        </p>
        <p v-if="e.type === 'stuck'" class="tl-reason">{{ e.message }}</p>
        <details v-if="e.filled.length" :open="e.type === 'completed'">
          <summary>填了 {{ e.filled.length }} 項</summary>
          <dl><template v-for="f in e.filled" :key="f.label"><dt>{{ f.label }}</dt><dd>{{ f.text }}</dd></template></dl>
        </details>
      </div>
    </li>
  </ol>
</template>

<script setup lang="ts">
import type { CaseEvent, FormSchema } from "~/types/bpm";
const props = defineProps<{ events: CaseEvent[]; schema: FormSchema; applicant: string }>();
const emit = defineEmits<{ focus: [nodeId: string | null] }>();

const inputs = computed(() => inputsOf(props.schema));
// 角色名稱已經是這個人（或他代理的人）時不重複寫
const as = (e: CaseEvent) => (!e.roleName || e.actorName?.includes(e.roleName.split("（")[0]!) ? " " : `（${e.roleName}）`);
const describe = (e: CaseEvent) => {
  switch (e.type) {
    case "submitted": return `${e.actorName} 送出申請`;
    case "waiting": return `「${e.nodeName}」等${e.roleName}處理`;
    case "completed": return `${e.actorName}${as(e)}完成「${e.nodeName}」`;
    case "autoPassed": return `「${e.nodeName}」自動通過`;
    case "joining": return `「${e.nodeName}」等其他分支完成`;
    case "notice": return `${ACTION_NAMES[e.actionType ?? 1] ?? "通知"}：${e.message}（${e.nodeName}）`;
    case "stuck": return `流程卡在「${e.nodeName}」`;
    case "finished": return "流程結束，案件結案";
    case "withdrawn": return `${e.actorName} 撤回案件`;
    case "reopened": return `${e.actorName} 重新處理「${e.nodeName}」`;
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
i { width: 0.65rem; height: 0.65rem; margin: 0.45rem 0.15rem 0; border: 1.5px solid var(--ui-text-muted); border-radius: 50%; background: var(--ui-bg); transition: transform var(--duration-spring) var(--ease-spring); }
.is-completed i, .is-submitted i, .is-finished i { background: var(--ui-text-highlighted); border-color: var(--ui-text-highlighted); }
.is-stuck i { background: var(--ui-primary); border-color: var(--ui-primary); border-radius: 1px; }
.is-waiting i { border-color: var(--ui-primary); }
.is-notice i, .is-autoPassed i { width: 0.35rem; height: 0.35rem; margin: 0.6rem 0.3rem 0; }
.tl-line { display: flex; justify-content: space-between; gap: 1rem; color: var(--ui-text-highlighted); }
.is-notice .tl-line, .is-autoPassed .tl-line, .is-waiting .tl-line, .is-joining .tl-line { color: var(--ui-text-toned); }
.is-completed .tl-line, .is-submitted .tl-line, .is-finished .tl-line { font-weight: 600; }
.tl-time { flex: none; font-size: 0.8125rem; font-weight: 400; line-height: 2.1; color: var(--ui-text-muted); font-variant-numeric: tabular-nums; }
.tl-reason { color: var(--ui-error); font-size: 0.9375rem; }
summary { font-size: 0.875rem; color: var(--ui-text-muted); cursor: pointer; }
dl { display: grid; grid-template-columns: minmax(6rem, auto) 1fr; gap: 0.15rem 1rem; padding: 0.4rem 0; font-size: 0.9375rem; }
dt { color: var(--ui-text-muted); }
dd { color: var(--ui-text-highlighted); overflow-wrap: anywhere; white-space: pre-wrap; }
@media (hover: hover) { .tl-item:hover i { transform: scale(1.35); } }
</style>
