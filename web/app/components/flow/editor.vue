<template>
  <div ref="root" class="ed" tabindex="-1" @keydown="keys">
    <header class="ed-bar">
      <input v-model="state.name" class="ed-name" :aria-label="tr('流程名稱')" maxlength="100">
      <div class="ed-acts">
        <button type="button" class="tool" @click="adding = { edge: null }; picked = null">{{ tr("加一關") }}</button>
        <button type="button" class="tool" :disabled="!canUndo" :title="tr('復原（Ctrl Z）')" @click="undo">{{ tr("復原") }}</button>
        <button type="button" class="tool" :disabled="!canRedo" :title="tr('重做（Ctrl Shift Z）')" @click="redo">{{ tr("重做") }}</button>
        <UiConfirm v-if="dirty" :title="tr('不要這次的修改？')" :description="tr('關掉之後，這次改的內容不會留下來。')" :action="tr('不要了')" @confirm="leave"><button type="button" class="btn-ink btn-ink--ghost btn-ink--sm">{{ tr("取消") }}</button></UiConfirm>
        <button v-else type="button" class="btn-ink btn-ink--ghost btn-ink--sm" @click="leave">{{ tr("取消") }}</button>
        <button type="button" class="btn-ink btn-ink--sm" :disabled="saving" @click="commit">{{ tr("儲存並套用") }}</button>
      </div>
    </header>

    <div class="map is-edit">
      <VueFlow v-if="layout" :id="flowId" :nodes="nodes" :edges="edges" :nodes-draggable="false" :min-zoom="0.12" :max-zoom="1.6" :delete-key-code="null" :zoom-on-double-click="false" :connection-radius="40" @connect="connect" @edge-click="pickEdge(Number($event.edge.id))" @edge-mouse-enter="hovered = Number($event.edge.id)" @edge-mouse-leave="hovered = null" @pane-click="pick(null)" @nodes-initialized="first">
        <Background :gap="26" :size="1" />
        <template #node-stage="{ data }">
          <button type="button" class="node" :style="{ height: `${data.height}px` }" :title="data.sub || undefined" :class="{ 'is-edge': data.type !== 1, 'is-picked': data.id === picked, 'is-bad': bad.has(data.id) }" :aria-pressed="data.id === picked" @click="pick(data.id)">
            <Handle v-if="data.type !== 0" type="target" :position="Position.Top" /><Handle v-if="data.type !== -1" type="source" :position="Position.Bottom" :title="tr('拉到另一關，接一條線')" />
            <span class="node-name">{{ data.name || tr("還沒取名") }}</span><span v-if="data.sub" class="node-sub">{{ data.sub }}</span>
          </button>
        </template>
        <template #edge-line="line"><FlowLine :id="line.id" :marker-end="line.markerEnd" :data="line.data" /></template>
      </VueFlow>
      <div class="map-tools"><button type="button" class="tool" :aria-label="tr('放大')" @click="zoomIn({ duration: 200 })">＋</button><button type="button" class="tool" :aria-label="tr('縮小')" @click="zoomOut({ duration: 200 })">－</button><button type="button" class="tool" @click="fit(400)">{{ tr("全圖") }}</button></div>
    </div>

    <aside ref="panel" class="ed-side" :aria-label="tr('設定')">
      <form v-if="adding" class="grid gap-3" @submit.prevent="add">
        <h2 class="t-h3">{{ tr("加一關") }}</h2>
        <p v-if="between" class="note">{{ tr("放在「{0}」和「{1}」中間。", between[0], between[1]) }}</p>
        <p v-else class="note">{{ tr("先放在最下面，再從別關的下緣拉線過來。想直接插進流程裡，請點某一關，用出口裡的「在這中間加一關」。") }}</p>
        <div class="seg justify-self-start" role="radiogroup" :aria-label="tr('這一關做什麼')"><button type="button" role="radio" class="tool" :aria-checked="sign" @click="sign = true">{{ tr("有人要簽核") }}</button><button type="button" role="radio" class="tool" :aria-checked="!sign" @click="sign = false">{{ tr("只通知，不停") }}</button></div>
        <label class="f"><span>{{ tr("名稱") }}</span><input ref="nameInput" v-model.trim="name" class="input input--sm" required maxlength="100" :placeholder="sign ? tr('例如：人資確認') : tr('例如：通知總務')"></label>
        <div v-if="sign" class="f"><span>{{ tr("誰來簽") }}</span><DesignHandler :setting="who" :roles="roles" :pickers="pickers" :label="tr('誰來簽')" :empty="tr('選負責的人或角色')" required @change="who = { ...who, ...$event }" /></div>
        <label v-if="others.length" class="ck"><input v-model="everyone" type="checkbox">{{ tr("從{0}走到「{1}」的，也先經過這一關", others.map((s) => tr("「{0}」", s)).join(tr("、")), between![1]) }}</label>
        <p v-if="sign && between" class="note">{{ tr("核准就往下走，駁回會走到「{0}」。加好之後都能再改。", nameOf(rejectTarget(state))) }}</p>
        <div class="flex gap-2"><button type="submit" class="btn-ink btn-ink--sm">{{ tr("加進去") }}</button><button type="button" class="tool" @click="adding = null">{{ tr("取消") }}</button></div>
      </form>

      <div v-else-if="node" :key="node.id" class="grid gap-6">
        <section class="grid gap-3">
          <label class="f"><span>{{ node.type === START ? tr("開始") : node.type === END ? tr("結束") : tr("關卡名稱") }}</span><input v-model="node.stageName" class="input input--sm" maxlength="100" @change="renamed"></label>
          <template v-if="node.type === STAGE">
            <div class="seg justify-self-start" role="radiogroup" :aria-label="tr('這一關怎麼處理')"><button v-for="m in MODES" :key="m[0]" type="button" role="radio" class="tool" :aria-checked="setting.mode === m[0]" @click="setMode({ mode: m[0] })">{{ m[1] }}</button></div>
            <div v-if="setting.mode !== 'auto'" class="f"><span>{{ tr("誰來處理") }}</span><DesignHandler :setting="setting" :roles="roles" :pickers="pickers" :label="tr('誰來處理')" :empty="tr('還沒選')" @change="setMode" /></div>
          </template>
        </section>

        <section v-if="node.type !== END" class="grid gap-3">
          <div><h2 class="t-h3">{{ tr("接下來去哪裡") }}</h2><p class="note">{{ tr("條件成立的出口都會走。同時成立兩個以上，就會分頭進行。") }}</p></div>
          <div v-for="x in exits" :key="x.i" class="exit" :class="{ 'is-lit': x.i === lit }" :data-exit="x.i">
            <label class="f"><span>{{ tr("到") }}</span><select v-model="x.edge.targetNodeId" class="input input--sm"><option v-for="n in targets" :key="n.id" :value="n.id">{{ n.stageName }}</option></select></label>
            <p v-if="!x.edge.condition" class="note">{{ tr("沒有條件，一定會走。") }}</p>
            <ConditionEditor v-model="x.edge.condition" :fields="allFields" allow-new />
            <div class="flex flex-wrap justify-between"><button type="button" class="tool" @click="adding = { edge: x.i }">{{ tr("在這中間加一關") }}</button><button type="button" class="tool" @click="state.edges.splice(x.i, 1)">{{ tr("刪除出口") }}</button></div>
          </div>
          <button type="button" class="tool justify-self-start" :disabled="!targets.length" @click="addExit">{{ tr("加一條出口") }}</button>
        </section>

        <section v-if="node.type === STAGE" class="grid gap-3">
          <div><h2 class="t-h3">{{ tr("通知與指派") }}</h2><p class="note">{{ tr("走到這一關時觸發，會寫在歷程記錄並寄信。輪到誰處理、退回、結案本來就會寄，不用設。") }}</p></div>
          <div v-for="(r, i) in node.rules" :key="i" class="exit">
            <label class="f"><span>{{ tr("做什麼") }}</span><select v-model="r.action!.type" class="input input--sm"><option :value="1">{{ tr("通知") }}</option><option :value="2">{{ tr("傳訊息") }}</option><option :value="3">{{ tr("指派（「有指派才停」會看這個）") }}</option></select></label>
            <label class="f"><span>{{ tr("內容") }}</span><input v-model="r.action!.message" class="input input--sm" maxlength="500"></label>
            <div v-if="r.action!.type !== 3" class="f"><span>{{ tr("寄給誰") }}</span><DesignHandler :setting="r.action!.to ?? {}" :roles="readers" :pickers="pickers" :label="tr('寄給誰')" :empty="tr('申請人')" @change="r.action!.to = tidyTo({ ...r.action!.to, ...$event })" /></div>
            <ConditionEditor v-model="r.condition" :fields="allFields" allow-new :add-text="tr('只在某些情況')" />
            <button type="button" class="tool justify-self-end" @click="node!.rules!.splice(i, 1)">{{ tr("刪除") }}</button>
          </div>
          <button type="button" class="tool justify-self-start" @click="(node!.rules ??= []).push({ sort: node!.rules.length, condition: null, action: { type: 1, targetUser: 0, message: '' } })">{{ tr("加一則") }}</button>
        </section>
        <button v-if="node.type === STAGE || state.nodes.filter((n) => n.type === node!.type).length > 1" type="button" class="tool danger justify-self-start" @click="remove">{{ tr("刪除這一關") }}</button>
      </div>

      <div v-else class="grid gap-4">
        <div v-if="notes?.length"><h2 class="t-h3 mb-2">{{ tr("匯入時改了這些") }}</h2><ul class="grid gap-2 text-[0.9375rem]"><li v-for="n in notes" :key="n">{{ n }}</li></ul><p class="note mt-2">{{ tr("按「儲存並套用」才會存。") }}</p></div>
        <p class="note">{{ tr("點一關，改名稱、誰來簽和接下來去哪裡。從一關的下緣拉到另一關，就會接一條線。") }}</p>
        <div><h2 class="t-h3 mb-2">{{ tr("檢查") }}</h2><DesignIssues v-if="issues?.length" :issues="issues" @go="$event.ref && show($event.ref)" /><p v-else class="note">{{ issues ? tr("流程圖沒有問題。欄位對應存檔後再檢查。") : tr("檢查中") }}</p></div>
        <button v-if="!state.nodes.some((n) => n.type === END)" type="button" class="tool justify-self-start" @click="addEnd">{{ tr("加上結束") }}</button>
      </div>
    </aside>
    <p class="sr-only" aria-live="polite">{{ announce }}</p>
  </div>
</template>

<script setup lang="ts">
// 畫流程。所有事情都能在右邊的面板完成，拉線接關卡只是比較快的做法，手機和鍵盤也能用。
import { Handle, MarkerType, Position, VueFlow, useVueFlow } from "@vue-flow/core";
import { Background } from "@vue-flow/background";
import type { ConditionField, FlowDraft, FlowEdge, FlowSnapshot, Recipient, Role, StageMode, StageSetting } from "~/types/bpm";
import { APPROVE, END, REJECT, STAGE, START, addStage, leavesOf, rejectTarget, removeStage, resultField } from "~/utils/flow";

const props = defineProps<{ flow: FlowDraft; versionId: number | null; revision?: number | null; stages: StageSettings; roles: Role[]; fields: ConditionField[]; pickers: { key: string; label: string }[]; notes?: string[] }>();
const emit = defineEmits<{ saved: [flow: FlowSnapshot, stages: StageSettings]; close: [] }>();
const notice = useNotice();
const { state, issues, saving, save, flush, undo, redo, canUndo, canRedo, dirty } = useFlowEditor(props.flow, props.stages, props.versionId, props.revision);
const flowId = `edit-${useId()}`;
const { fitView, zoomIn, zoomOut, setViewport, dimensions } = useVueFlow(flowId);
const MODES: [StageMode, string][] = [["manual", tr("要有人處理")], ["auto", tr("自動通過")], ["assigned", tr("有指派才停")]];
const picked = ref<string | null>(null);
const lit = ref<number | null>(null);
const hovered = ref<number | null>(null);
const announce = ref("");
const panel = useTemplateRef("panel");
const root = useTemplateRef("root");
onMounted(() => root.value?.focus()); // 焦點放在編輯器裡，Ctrl Z 才會是流程的復原

const byId = computed(() => new Map(state.value.nodes.map((n) => [n.id, n])));
const nameOf = (id?: string) => byId.value.get(id ?? "")?.stageName ?? tr("結束");
const node = computed(() => byId.value.get(picked.value ?? "") ?? null);
const bad = computed(() => new Set(issues.value?.filter((i) => i.level === "error").map((i) => i.ref)));
const targets = computed(() => state.value.nodes.filter((n) => n.id !== picked.value && n.type !== START));
const exits = computed(() => state.value.edges.flatMap((edge, i) => (edge.sourceNodeId === picked.value ? [{ edge, i }] : [])));

const subOf = (id: string) => { const s = state.value.stages[id]; return !s || s.mode === "auto" ? tr("自動") : handlerName(s, props.roles, props.pickers) ?? tr("還沒選誰處理"); };
const layout = useFlowLayout(() => state.value);
const nodes = computed(() => state.value.nodes.flatMap((n) => { const at = layout.value?.nodes[n.id]; return at ? [{ id: n.id, type: "stage", position: { x: at.x, y: at.y }, data: { id: n.id, height: at.height, name: n.stageName, type: n.type, sub: n.type === STAGE ? subOf(n.id) : "" } }] : []; }));
const short = (s: string) => (s.length > 22 ? `${s.slice(0, 21)}…` : s);
/** 排版是稍後才算好的；中間改過連線的話，用兩端找回它的線，找不到就等排好再出現。 */
const lineOf = computed(() => {
  const same = (a: FlowEdge | undefined, b: FlowEdge) => a?.sourceNodeId === b.sourceNodeId && a.targetNodeId === b.targetNodeId;
  const { flow, lines } = layout.value ?? { flow: { edges: [] as FlowEdge[] }, lines: [] };
  return state.value.edges.map((e, i) => lines[same(flow.edges[i], e) ? i : flow.edges.findIndex((x) => same(x, e))] ?? []);
});
const edges = computed(() => state.value.edges.flatMap((e, i) => {
  const points = lineOf.value[i]!;
  if (!points.length) return [];
  const on = i === lit.value || e.sourceNodeId === picked.value;
  return {
    id: String(i), type: "line", source: e.sourceNodeId, target: e.targetNodeId, class: on ? "is-taken" : "", zIndex: on || hovered.value === i ? 1 : 0, data: { points, label: e.condition && i === (hovered.value ?? lit.value) ? short(describeCondition(e.condition)) : undefined },
    markerEnd: { type: MarkerType.ArrowClosed, color: on ? "var(--ui-text-highlighted)" : "var(--ui-border-accented)", width: 16, height: 16 },
    ariaLabel: tr("{0}到{1}：{2}", nameOf(e.sourceNodeId), nameOf(e.targetNodeId), describeCondition(e.condition)),
  };
}));

/** 條件能選的欄位：表單上有的，加上流程裡已經用到、表單還沒有的。 */
const allFields = computed<ConditionField[]>(() => {
  const list = [...props.fields];
  const used = Map.groupBy([...state.value.edges.map((e) => e.condition), ...state.value.nodes.flatMap((n) => n.rules?.map((r) => r.condition) ?? [])].flatMap(leavesOf), (l) => l.field);
  for (const [key, uses] of used) {
    if (!key || list.some((f) => f.key === key)) continue;
    const values = new Set(uses.map((u) => u.value));
    const signs = [...values].every((v) => v === APPROVE || v === REJECT);
    list.push({ key, label: key, choices: signs ? [APPROVE, REJECT] : null });
  }
  return list;
});

function pick(id: string | null) { picked.value = id; lit.value = null; adding.value = null; panel.value?.scrollTo(0, 0); }
async function pickEdge(i: number) {
  pick(state.value.edges[i]?.sourceNodeId ?? null);
  lit.value = i;
  await nextTick();
  panel.value?.querySelector(`[data-exit="${i}"]`)?.scrollIntoView({ block: "nearest" });
}
function show(id: string) { pick(id); fitView({ nodes: [id], duration: 350, maxZoom: 1, padding: 1 }); }
const fit = (duration: number) => { if (layout.value) setViewport(wholeView(layout.value, dimensions.value), { duration }); };
let ready = false;
function first() { if (!ready) { ready = true; fit(0); } }
// 多一關或少一關，整張圖重排之後再看全圖
watch(() => Object.keys(layout.value?.nodes ?? {}).length, async (n, before) => { if (before) { await nextTick(); setTimeout(() => fit(400), 60); } });

// ── 關卡設定 ──
/** 沒選就是寄給申請人，所以清單裡不用再列一次。 */
const readers = computed(() => props.roles.filter((r) => r.id !== "@applicant"));
const tidyTo = (to: Recipient) => (to.roleId ? to : null);
const setting = computed(() => state.value.stages[picked.value ?? ""] ?? { mode: "auto" as StageMode, roleId: null });
const setMode = (patch: Partial<StageSettings[string]>) => { state.value.stages[picked.value!] = { ...setting.value, ...patch }; };
/** 這次新加的關卡改名時，它的結果欄位跟著改；原本就有的不動，免得表單的對應斷掉。 */
const fresh = new Map<string, string>();
function renamed() {
  const n = node.value!;
  const old = fresh.get(n.id);
  const next = n.stageName.trim();
  if (old === undefined || !next || old === next) return;
  for (const l of state.value.edges.flatMap((e) => leavesOf(e.condition))) if (l.field === resultField(old)) l.field = resultField(next);
  fresh.set(n.id, next);
}

// ── 加、接、刪 ──
const adding = ref<{ edge: number | null } | null>(null);
const sign = ref(true);
const name = ref("");
const who = ref<Partial<StageSetting>>({});
const everyone = ref(false);
/** 還有哪些關卡也走到同一個目標。 */
const others = computed(() => {
  const e = state.value.edges[adding.value?.edge ?? -1];
  return e ? [...new Set(state.value.edges.filter((x) => x !== e && x.targetNodeId === e.targetNodeId).map((x) => nameOf(x.sourceNodeId)))] : [];
});
const nameInput = useTemplateRef("nameInput");
const between = computed(() => { const e = state.value.edges[adding.value?.edge ?? -1]; return e ? [nameOf(e.sourceNodeId), nameOf(e.targetNodeId)] : null; });
watch(adding, async (a) => { if (!a) return; name.value = ""; who.value = {}; everyone.value = false; await nextTick(); panel.value?.scrollTo(0, 0); nameInput.value?.focus(); });
function add() {
  flush();
  const n = addStage(state.value, adding.value!.edge, name.value, sign.value, everyone.value);
  fresh.set(n.id, n.stageName);
  state.value.stages[n.id] = sign.value ? { ...who.value, mode: "manual" } : { mode: "auto", roleId: null };
  pick(n.id);
  announce.value = tr("已加入{0}", n.stageName);
}
function addExit() {
  const used = new Set(exits.value.map((x) => x.edge.targetNodeId));
  const to = targets.value.find((n) => !used.has(n.id)) ?? targets.value[0]!;
  state.value.edges.push({ sourceNodeId: picked.value!, targetNodeId: to.id, condition: null });
}
function addEnd() {
  state.value.nodes.push({ id: newId(), stageName: tr("結束"), type: END, positionX: 300, positionY: Math.max(0, ...state.value.nodes.map((n) => n.positionY)) + 160, rules: [] });
}
function connect({ source, target }: { source: string; target: string }) {
  if (source === target || byId.value.get(target)?.type === START || byId.value.get(source)?.type === END) return;
  flush();
  state.value.edges.push({ sourceNodeId: source, targetNodeId: target, condition: null });
  pickEdge(state.value.edges.length - 1);
}
function remove() {
  const n = node.value!;
  flush();
  removeStage(state.value, n.id);
  Reflect.deleteProperty(state.value.stages, n.id);
  pick(null);
  announce.value = tr("已刪除{0}", n.stageName);
  notice.ok(tr("刪掉「{0}」了", n.stageName), tr("前後已經接起來，要找回來請按復原。"));
}
watch(byId, (m) => { if (picked.value && !m.has(picked.value)) picked.value = null; });

function keys(e: KeyboardEvent) {
  if (!(e.ctrlKey || e.metaKey) || !["z", "y"].includes(e.key.toLowerCase())) return;
  e.stopPropagation(); // 不要讓後面的表單設計也跟著復原
  if ((e.target as HTMLElement).matches("input, textarea")) return;
  e.preventDefault();
  if (e.key.toLowerCase() === "y" || e.shiftKey) redo(); else undo();
}

let leaving = false;
const leave = () => { leaving = true; emit("close"); };
async function commit() {
  try { const f = await save(); leaving = true; emit("saved", f, JSON.parse(JSON.stringify(state.value.stages))); } catch (e) { notice.fail(e); }
}
useEventListener(window, "beforeunload", (e) => { if (dirty.value && !leaving) e.preventDefault(); });
onBeforeRouteLeave(() => leaving || !dirty.value || window.confirm(tr("流程還沒儲存，確定要離開嗎？")));
</script>

<style>
.ed { display: grid; grid-template: auto minmax(0, 1fr) / minmax(0, 1fr) 23rem; width: 100%; height: 100%; background: var(--ui-bg); }
.ed:focus { outline: none; }
.ed-bar { grid-column: 1 / -1; display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 0.25rem 1rem; padding: 0.5rem var(--gutter); border-bottom: 1px solid var(--ui-border); }
.ed-name { flex: 1 1 12rem; min-width: 0; height: 2.5rem; padding: 0 0.5rem; margin-left: -0.5rem; border: 1px solid var(--ui-border); border-radius: var(--ui-radius); background: transparent; font-size: 1.0625rem; font-weight: 650; color: var(--ui-text-highlighted); }
.ed-name:focus { border-color: var(--ui-border-accented); background: var(--ui-bg-elevated); outline: none; }
.ed-acts { display: flex; flex-wrap: wrap; align-items: center; gap: 0.25rem; }
.ed-side { position: relative; overflow-y: auto; padding: 1.25rem 1.25rem 4rem; border-left: 1px solid var(--ui-border); }
.ed .exit { display: grid; gap: 0.5rem; padding: 0.75rem 0; border-top: 1px solid var(--ui-border); }
.ed .exit.is-lit { border-top: 2px solid var(--ui-text-highlighted); }
.ed .danger { color: var(--ui-error); }
.ed .map .vue-flow__handle { width: 0.85rem; height: 0.85rem; border: 2px solid var(--ui-bg); background: var(--ui-text-muted); opacity: 1; pointer-events: all; }
.ed .map .vue-flow__handle.target:not(.vue-flow__handle-connecting) { opacity: 0; }
.ed .map .vue-flow__handle::after { content: ""; position: absolute; inset: -0.6rem; }
.ed .map .vue-flow__handle-connecting { background: var(--ui-primary); }
.ed .map .node.is-picked { border-color: var(--ui-text-highlighted); box-shadow: 0 0 0 2px var(--ui-text-highlighted); }
.ed .map .node.is-bad { border-color: var(--ui-error); }
.ed .map .vue-flow__edge-text { font-size: 0.75rem; fill: var(--ui-text-toned); }
.ed .map .vue-flow__edge-textbg { fill: var(--ui-bg); }
.ed .map .vue-flow__edge-textwrapper { cursor: pointer; }
@media (max-width: 900px) {
  .ed { grid-template: auto minmax(0, 1fr) minmax(0, 1.1fr) / minmax(0, 1fr); }
  .ed .map { min-height: 0; }
  .ed .map-tools { top: auto; bottom: 0.6rem; }
  .ed-side { border-left: 0; border-top: 1px solid var(--ui-border-accented); }
}
</style>
