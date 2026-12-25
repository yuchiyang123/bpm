<template>
  <div class="link">
    <div class="link-main">
      <section>
        <div class="choose-flow">
          <label class="f"><span>{{ tr("流程") }}</span>
            <select class="input" :value="designer.flow?.versionId ?? ''" :disabled="busy" @change="choose(Number(($event.target as HTMLSelectElement).value))">
              <option value="" disabled>{{ flows ? tr("選一個流程") : tr("讀取流程中") }}</option>
              <option v-if="designer.flow && !known" :value="designer.flow.versionId">{{ designer.flow.flowName }} {{ designer.flow.flowVersion }}</option>
              <optgroup v-for="f in flows?.items" :key="f.id" :label="f.flowName"><option v-for="v in f.flowVersionList" :key="v.versionId" :value="v.versionId">{{ f.flowName }} {{ v.flowVersion }}{{ v.isActive ? "" : tr("（未啟用）") }}</option></optgroup>
            </select>
          </label>
          <button v-if="designer.flow" type="button" class="tool" :disabled="busy" @click="choose(designer.flow.versionId, true)">{{ tr("重新讀取流程圖") }}</button>
        </div>
        <div class="mt-3 flex flex-wrap items-center gap-x-2 gap-y-1">
          <button v-if="own" type="button" class="btn-ink btn-ink--sm" :disabled="busy" @click="edit">{{ tr("編輯流程") }}</button>
          <button v-if="designer.flow" type="button" :class="own ? 'tool' : 'btn-ink btn-ink--sm'" :disabled="busy" @click="copy">{{ own ? tr("複製成另一張") : tr("複製一份來改") }}</button>
          <button type="button" class="tool" :disabled="busy" @click="blank">{{ tr("畫新的流程") }}</button>
          <label class="tool cursor-pointer" :class="{ 'opacity-50': busy }">{{ tr("匯入 BPMN") }}<input type="file" accept=".bpmn,.xml" class="sr-only" :disabled="busy" @change="bpmn"></label>
        </div>
        <p v-if="designer.flow && !own" class="note mt-2">{{ tr("這張是{0}的流程，不能直接改。複製一份之後就能加關卡、改條件，原本的不受影響。", designer.flow.versionId < 0 ? tr("內建") : tr("主站")) }}</p>
        <p v-if="newer" class="note mt-2">{{ tr("這張流程已經改到{0}，這份表單還是{1}。按「重新讀取流程圖」才會套用。", newer, designer.flow!.flowVersion) }}</p>
        <p v-if="flows?.stale" class="note mt-2">{{ flows.fetchedAt ? tr("連不到主站，這是 {0} 讀到的清單。", formatTime(flows.fetchedAt)) : tr("連不到主站，只列出這個系統裡的流程。") }}</p>
        <p v-if="problem" class="error-text mt-2">{{ problem }}</p>
      </section>

      <section v-if="orphans.length" class="card">
        <p>{{ tr("{0}原本是給已經刪掉的關卡填的，現在沒有人會填。", orphans.map((c) => tr("「{0}」", c.label)).join(tr("、"))) }}</p>
        <button type="button" class="btn-ink btn-ink--ghost btn-ink--sm justify-self-start" @click="dropOrphans">{{ tr("刪除這 {0} 個欄位", orphans.length) }}</button>
      </section>

      <template v-if="designer.flow && designer.analysis">
        <section>
          <div class="head">
            <div><h2 class="t-h2">{{ tr("流程欄位") }}</h2><p class="note">{{ tr("流程的條件用到這些欄位。每一個都要對應到表單上的元件。") }}</p></div>
            <button v-if="unmapped.length" type="button" class="btn-ink btn-ink--sm" @click="generate(unmapped)">{{ tr("產生缺少的 {0} 個元件", unmapped.length) }}</button>
          </div>
          <ul class="lines">
            <li v-for="f in designer.analysis.fields" :key="f.name" :data-ref="f.name" :class="{ 'is-bad': bad.has(f.name), 'is-lit': lit === f.name }" @pointerenter="show(f.name, f.usedAt)" @focusin="show(f.name, f.usedAt)" @pointerleave="show(null)">
              <div><p class="row-title">{{ f.name }}</p><p class="note">{{ f.numeric ? tr("比大小：") : "" }}{{ f.values.join(tr("、")) }}</p></div>
              <label><span class="sr-only">{{ tr("{0}對應的元件", f.name) }}</span>
                <select class="input input--sm" :value="map[f.name] ?? ''" @change="setMap(f.name, ($event.target as HTMLSelectElement).value)">
                  <option value="">{{ tr("還沒對應") }}</option><option v-for="x in mappable" :key="x.id" :value="x.key">{{ x.label || x.key }}</option>
                </select>
              </label>
              <p class="owner">
                <template v-if="component(f.name)"><button type="button" class="link-ink" @click="emit('edit', component(f.name)!.id)">{{ ownerText(component(f.name)!) }}</button></template>
                <span v-else class="note">{{ tr("建議：{0}", f.suggestedStages.length ? stageNames(f.suggestedStages) : tr("申請人")) }}</span>
              </p>
            </li>
          </ul>
        </section>

        <section>
          <h2 class="t-h2">{{ tr("關卡") }}</h2>
          <p class="note">{{ tr("「有指派才停」：這一關觸發了指派規則才等人處理，否則自動通過。") }}</p>
          <ul class="lines">
            <li v-for="s in stages" :key="s.id" :data-ref="s.id" :class="{ 'is-bad': bad.has(s.id), 'is-lit': lit === s.id }" @pointerenter="show(s.id, [s.id])" @focusin="show(s.id, [s.id])" @pointerleave="show(null)">
              <div><p class="row-title">{{ s.name }}</p><p class="note">{{ fieldsOf(s.id) || s.messages.join(tr("、")) || tr("沒有要填的欄位") }}</p></div>
              <div class="seg" role="radiogroup" :aria-label="tr('{0}怎麼處理', s.name)">
                <button v-for="m in MODES" :key="m[0]" type="button" role="radio" class="tool" :aria-checked="setting(s.id).mode === m[0]" @click="setting(s.id).mode = m[0]">{{ m[1] }}</button>
              </div>
              <label><span class="sr-only">{{ tr("{0}的負責角色", s.name) }}</span>
                <select class="input input--sm" :value="setting(s.id).roleId ?? ''" :disabled="setting(s.id).mode === 'auto'" @change="setting(s.id).roleId = ($event.target as HTMLSelectElement).value || null">
                  <option value="">{{ setting(s.id).mode === "auto" ? tr("不需要") : tr("選負責角色") }}</option><option v-for="r in roles" :key="r.id" :value="r.id">{{ r.name }}</option>
                </select>
              </label>
            </li>
          </ul>
        </section>
        <DesignLeave />
        <section><h2 class="t-h2 mb-3">{{ tr("發布前檢查") }}</h2><DesignIssues :issues="designer.issues" @go="emit('go', $event)" /></section>
      </template>
      <p v-else class="note">{{ tr("選了流程之後，這裡會列出條件用到的欄位和每一關，讓你對應元件、指定負責角色。") }}</p>
    </div>
    <div v-if="designer.flow" class="link-map"><FlowMap :key="designer.flow.versionId" :flow="designer.flow" :focus="focus" :subs="subs" @pick="scrollTo" /></div>
    <UModal :open="!!editing" fullscreen :dismissible="false" :transition="false" :content="{ onOpenAutoFocus: (e: Event) => e.preventDefault() }" :title="tr('編輯流程')" :description="tr('加關卡、改條件、決定誰來簽')">
      <template #content><FlowEditor v-if="editing" v-bind="editing" :roles="roles" :fields="fields" @close="editing = null" @saved="saved" /></template>
    </UModal>
  </div>
</template>

<script setup lang="ts">
import type { ConditionField, FlowDraft, FlowField, FlowList, FlowSnapshot, FormComponent, Role, StageMode } from "~/types/bpm";
import { arrange, newFlow } from "~/utils/flow";
const emit = defineEmits<{ edit: [id: string]; go: [issue: import("~/types/bpm").Issue] }>();
const designer = inject(designerKey)!;
const session = useSession();
const notice = useNotice();
const flows = ref<FlowList | null>(null);
const roles = ref<Role[]>([]);
const busy = ref(false);
const problem = ref("");
const focus = ref<string[]>();
const lit = ref<string | null>(null);
const MODES: [StageMode, string][] = [["auto", tr("自動通過")], ["assigned", tr("有指派才停")], ["manual", tr("一定要處理")]];

const map = computed(() => designer.draft.binding.fieldMap);
const known = computed(() => flows.value?.items.some((f) => f.flowVersionList.some((v) => v.versionId === designer.flow?.versionId)));
const inputs = computed(() => inputsOf(designer.draft.schema));
const mappable = computed(() => inputs.value.filter((x) => isMappable(x)));
const component = (field: string) => inputs.value.find((x) => x.key === map.value[field]);
const unmapped = computed(() => designer.analysis!.fields.filter((f) => !component(f.name)));
const stages = computed(() => {
  const y = new Map(designer.flow!.nodes.map((n) => [n.id, n.positionY]));
  return designer.analysis!.stages.filter((s) => s.type === 1).toSorted((a, b) => y.get(a.id)! - y.get(b.id)!);
});
const setting = (id: string) => (designer.draft.binding.stages[id] ??= { mode: "auto" });
const stageName = (id: string) => designer.flow!.nodes.find((n) => n.id === id)?.stageName ?? tr("已不存在的關卡");
const stageNames = (ids: string[]) => (ids.length > 2 ? tr("{0}等 {1} 關", stageName(ids[0]!), ids.length) : ids.map(stageName).join(tr("、")));
const ownerText = (c: FormComponent) => tr("{0}填", c.stages?.length ? stageNames(c.stages) : tr("申請人"));
const fieldsOf = (id: string) => inputs.value.filter((c) => c.stages?.includes(id)).map((c) => c.label).join(tr("、"));
const bad = computed(() => new Set(designer.issues?.filter((i) => i.level === "error").map((i) => i.ref)));
const subs = computed(() => Object.fromEntries(designer.flow!.nodes.map((n) => {
  const s = designer.draft.binding.stages[n.id];
  return [n.id, n.type !== 1 ? "" : !s || s.mode === "auto" ? tr("自動") : roles.value.find((r) => r.id === s.roleId)?.name ?? tr("沒有負責人")];
})));

function show(id: string | null, nodes?: string[]) { lit.value = id; focus.value = nodes; }
function setMap(field: string, key: string) {
  if (key) map.value[field] = key; else Reflect.deleteProperty(map.value, field);
}
async function choose(id: number, refresh = false, done = tr("流程圖是最新的了")) {
  busy.value = true;
  problem.value = "";
  try { await designer.linkFlow(id, refresh); adopt(); if (refresh) notice.ok(done); }
  catch (e) { problem.value = (e as Error).message; }
  finally { busy.value = false; }
}

// ── 編輯流程 ──
const editing = ref<{ flow: FlowDraft; versionId: number | null; revision?: number | null; stages: StageSettings; notes?: string[] } | null>(null);
const own = computed(() => (designer.flow?.versionId ?? 0) < -1000);
const newer = computed(() => {
  const latest = flows.value?.items.flatMap((f) => f.flowVersionList).find((v) => v.versionId === designer.flow?.versionId)?.flowVersion;
  return own.value && latest && latest !== designer.flow!.flowVersion ? latest : null;
});
/** 條件可以用的表單欄位；已經對應好的，用流程那邊的名字。 */
const fields = computed<ConditionField[]>(() => {
  const names = new Map(Object.entries(map.value).map(([field, key]) => [key, field]));
  return mappable.value.map((c) => ({ key: names.get(c.key) ?? c.key, label: names.get(c.key) ?? (c.label || c.key), choices: choicesOf(c) }));
});
const open = (flow: FlowDraft, versionId: number | null, stages: StageSettings, revision?: number | null) => (editing.value = { flow, versionId, stages, revision });
const draftOf = (f: FlowSnapshot, name = f.flowName ?? tr("流程")): FlowDraft => ({ name, nodes: f.nodes, edges: f.edges });
const blank = () => { const f = newFlow(); open(f, null, { [f.nodes[1]!.id]: { mode: "manual", roleId: "@manager" } }); };
const copy = () => open(draftOf(designer.flow!, tr("{0}（自訂）", (designer.flow!.flowName ?? tr("流程")).slice(0, 94))), null, designer.draft.binding.stages);
/** 別的軟體畫的流程：後端轉成草稿，在編輯器裡確認過才會存。 */
async function bpmn(e: Event) {
  const input = e.target as HTMLInputElement;
  const file = input.files?.[0];
  input.value = "";
  if (!file) return;
  busy.value = true;
  problem.value = "";
  const body = new FormData();
  body.append("file", file);
  try {
    const r = await session.api<{ flow: FlowDraft; stages: StageSettings; notes: string[] }>("/flows/bpmn", { method: "POST", body });
    arrange(r.flow);
    editing.value = { flow: r.flow, versionId: null, stages: r.stages, notes: r.notes };
  } catch (x) { problem.value = (x as Error).message; } finally { busy.value = false; }
}
async function edit() {
  busy.value = true;
  try { const f = await session.api<FlowSnapshot>(`/flows/own/${designer.flow!.versionId}`); open(draftOf(f), f.versionId, designer.draft.binding.stages, f.revision); } // 從最新的改起
  catch (e) { notice.fail(e); } finally { busy.value = false; }
}
async function saved(f: FlowSnapshot, stages: StageSettings) {
  editing.value = null;
  designer.draft.binding.stages = Object.fromEntries(f.nodes.filter((n) => n.type === 1).map((n) => [n.id, stages[n.id] ?? { mode: "auto" }]));
  await choose(f.versionId, true, tr("流程存好了，也套用到這份表單了"));
  // 新關卡的簽核結果沒有欄位可填就走不下去，直接補上
  const missing = unmapped.value.filter((x) => x.suggestedStages.length);
  if (!problem.value && missing.length) generate(missing);
  try { flows.value = await session.api<FlowList>("/flows"); } catch { /* 清單下次進來再讀 */ }
}
const orphans = computed(() => {
  const ids = new Set(designer.flow?.nodes.map((n) => n.id));
  return designer.flow ? inputs.value.filter((c) => c.stages?.length && !c.stages.some((s) => ids.has(s))) : [];
});
/** 換了流程，同名的結果欄位交給新流程裡對應的關卡填，不用重做。 */
function adopt() {
  const lost = new Set(orphans.value.map((c) => c.id));
  for (const f of designer.analysis?.fields ?? []) {
    const c = component(f.name);
    if (!c || !lost.has(c.id) || !f.suggestedStages.length) continue;
    c.stages = [...f.suggestedStages];
    for (const s of f.suggestedStages) setting(s).mode = "manual";
  }
}
function dropOrphans() {
  const gone = orphans.value.map((c) => c.id);
  for (const id of gone) designer.remove(id);
  designer.selectedId = null;
  notice.ok(tr("刪掉 {0} 個欄位了", gone.length), tr("要找回來請按上面的復原。"));
}

/** 依流程欄位產生元件：比大小的給金額或數字，有固定選項的給單選或下拉。申請人的放一區，各關的放另一區。 */
function generate(list: FlowField[]) {
  designer.flush();
  const taken = designer.keys();
  const make = (f: FlowField) => {
    const type = f.numeric ? (/金額|價|費|預算|額/.test(f.name) ? "currency" : "number") : f.suggestedOptions.length > 4 ? "select" : "radio";
    const c = createComponent(type, taken);
    c.key = uniqueKey(f.name, taken);
    taken.add(c.key);
    Object.assign(c, { label: f.name, required: true, width: 6 });
    if (!f.numeric) c.options = options(...f.suggestedOptions);
    if (f.suggestedStages.length) {
      c.stages = [...f.suggestedStages];
      for (const s of f.suggestedStages) setting(s).mode = "manual";
    }
    map.value[f.name] = c.key;
    return c;
  };
  const beside = inputs.value.find((c) => c.stages?.length); // 已經有各關填寫的欄位，就放在一起
  const made = list.map(make);
  const at = beside && designer.locate(beside.id);
  if (at && made.every((c) => c.stages)) {
    at.list.push(...made);
    return notice.ok(tr("加了「{0}」", made.map((c) => c.label).join(tr("、"))), tr("給新的關卡填，可以到設計頁調整位置和選項。"));
  }
  for (const [title, list] of [[tr("申請內容"), made.filter((c) => !c.stages)], [tr("各關填寫"), made.filter((c) => c.stages)]] as const) {
    if (!list.length) continue;
    const box = createComponent("section", taken);
    box.label = title;
    box.slots = [[...list]];
    designer.draft.schema.components.push(box);
  }
  notice.ok(tr("產生了 {0} 個元件", made.length), tr("選項和由誰填是推測的，可以回到設計頁調整。"));
}
const scrollTo = (ref: string) => { document.querySelector(`[data-ref="${CSS.escape(ref)}"]`)?.scrollIntoView({ block: "center", behavior: "smooth" }); lit.value = ref; };
defineExpose({ scrollTo });

onMounted(async () => {
  if (designer.flow && !designer.issues) designer.check();
  session.api<Role[]>("/roles").then((r) => (roles.value = r)).catch(notice.fail);
  try { flows.value = await session.api<FlowList>("/flows"); } catch (e) { problem.value = (e as Error).message; }
});
</script>

<style scoped>
.link { display: grid; grid-template-columns: minmax(0, 1.25fr) minmax(0, 1fr); height: 100%; }
.link-main { position: relative; overflow-y: auto; padding: 1.75rem var(--gutter) 4rem; display: grid; align-content: start; gap: 2.75rem; container-type: inline-size; }
.link-map { border-left: 1px solid var(--ui-border); min-height: 0; }
.choose-flow { display: flex; flex-wrap: wrap; align-items: end; gap: 0.75rem; }
.f { display: grid; gap: 0.3rem; flex: 1; max-width: 28rem; }
.f > span { font-size: 0.875rem; color: var(--ui-text-toned); }
.head { display: flex; flex-wrap: wrap; align-items: end; justify-content: space-between; gap: 1rem; }
.lines { margin-top: 1rem; border-top: 1px solid var(--ui-border); }
.lines li { display: grid; grid-template-columns: minmax(0, 1.1fr) minmax(0, 1fr) minmax(0, 0.9fr); align-items: center; gap: 0.4rem 1rem; padding: 0.65rem 0.5rem; border-bottom: 1px solid var(--ui-border); transition: background-color var(--duration-micro) ease; }
.lines li.is-lit { background: var(--ui-bg-elevated); }
.lines li.is-bad .row-title { color: var(--ui-primary); }
.lines li:has(.seg) { grid-template-columns: minmax(0, 1fr) auto minmax(7rem, 11.5rem); }
.owner { font-size: 0.875rem; }
.owner .link-ink { cursor: pointer; text-align: left; }
@container (max-width: 40rem) { .lines li, .lines li:has(.seg) { grid-template-columns: 1fr; } }
@media (max-width: 900px) { .link { display: block; overflow-y: auto; } .link-main { overflow: visible; } .link-map { height: 24rem; border-left: 0; border-top: 1px solid var(--ui-border); } }
</style>
