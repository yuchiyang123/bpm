<template>
  <div class="link">
    <div class="link-main">
      <section>
        <div class="choose-flow">
          <label class="f"><span>流程</span>
            <select class="input" :value="designer.flow?.versionId ?? ''" :disabled="busy" @change="choose(Number(($event.target as HTMLSelectElement).value))">
              <option value="" disabled>{{ flows ? "選一個流程" : "讀取流程中" }}</option>
              <option v-if="designer.flow && !known" :value="designer.flow.versionId">{{ designer.flow.flowName }} {{ designer.flow.flowVersion }}</option>
              <optgroup v-for="f in flows?.items" :key="f.id" :label="f.flowName"><option v-for="v in f.flowVersionList" :key="v.versionId" :value="v.versionId">{{ f.flowName }} {{ v.flowVersion }}{{ v.isActive ? "" : "（未啟用）" }}</option></optgroup>
            </select>
          </label>
          <button v-if="designer.flow" type="button" class="tool" :disabled="busy" @click="choose(designer.flow.versionId, true)">重新讀取流程圖</button>
        </div>
        <p v-if="flows?.stale" class="note mt-2">連不到主站，這是 {{ formatTime(flows.fetchedAt) }} 讀到的清單。</p>
        <p v-if="problem" class="error-text mt-2">{{ problem }}</p>
      </section>

      <template v-if="designer.flow && designer.analysis">
        <section>
          <div class="head">
            <div><h2 class="t-h2">流程欄位</h2><p class="note">流程的條件用到這些欄位。每一個都要對應到表單上的元件。</p></div>
            <button v-if="unmapped.length" type="button" class="btn-ink btn-ink--sm" @click="generate">產生缺少的 {{ unmapped.length }} 個元件</button>
          </div>
          <ul class="lines">
            <li v-for="f in designer.analysis.fields" :key="f.name" :data-ref="f.name" :class="{ 'is-bad': bad.has(f.name), 'is-lit': lit === f.name }" @pointerenter="show(f.name, f.usedAt)" @focusin="show(f.name, f.usedAt)" @pointerleave="show(null)">
              <div><p class="row-title">{{ f.name }}</p><p class="note">{{ f.numeric ? "比大小：" : "" }}{{ f.values.join("、") }}</p></div>
              <label><span class="sr-only">{{ f.name }}對應的元件</span>
                <select class="input input--sm" :value="map[f.name] ?? ''" @change="setMap(f.name, ($event.target as HTMLSelectElement).value)">
                  <option value="">還沒對應</option><option v-for="x in mappable" :key="x.id" :value="x.key">{{ x.label || x.key }}</option>
                </select>
              </label>
              <p class="owner">
                <template v-if="component(f.name)"><button type="button" class="link-ink" @click="emit('edit', component(f.name)!.id)">{{ ownerText(component(f.name)!) }}</button></template>
                <span v-else class="note">建議：{{ f.suggestedStages.length ? stageNames(f.suggestedStages) : "申請人" }}</span>
              </p>
            </li>
          </ul>
        </section>

        <section>
          <h2 class="t-h2">關卡</h2>
          <p class="note">「有指派才停」：這一關觸發了指派規則才等人處理，否則自動通過。</p>
          <ul class="lines">
            <li v-for="s in stages" :key="s.id" :data-ref="s.id" :class="{ 'is-bad': bad.has(s.id), 'is-lit': lit === s.id }" @pointerenter="show(s.id, [s.id])" @focusin="show(s.id, [s.id])" @pointerleave="show(null)">
              <div><p class="row-title">{{ s.name }}</p><p class="note">{{ fieldsOf(s.id) || s.messages.join("、") || "沒有要填的欄位" }}</p></div>
              <div class="seg" role="radiogroup" :aria-label="`${s.name}怎麼處理`">
                <button v-for="m in MODES" :key="m[0]" type="button" role="radio" class="tool" :aria-checked="setting(s.id).mode === m[0]" @click="setting(s.id).mode = m[0]">{{ m[1] }}</button>
              </div>
              <label><span class="sr-only">{{ s.name }}的負責角色</span>
                <select class="input input--sm" :value="setting(s.id).roleId ?? ''" :disabled="setting(s.id).mode === 'auto'" @change="setting(s.id).roleId = ($event.target as HTMLSelectElement).value || null">
                  <option value="">{{ setting(s.id).mode === "auto" ? "不需要" : "選負責角色" }}</option><option v-for="r in roles" :key="r.id" :value="r.id">{{ r.name }}</option>
                </select>
              </label>
            </li>
          </ul>
        </section>
        <DesignLeave />
        <section><h2 class="t-h2 mb-3">發布前檢查</h2><DesignIssues :issues="designer.issues" @go="emit('go', $event)" /></section>
      </template>
      <p v-else class="note">選了流程之後，這裡會列出條件用到的欄位和每一關，讓你對應元件、指定負責角色。</p>
    </div>
    <div v-if="designer.flow" class="link-map"><FlowMap :key="designer.flow.versionId" :flow="designer.flow" :focus="focus" :subs="subs" @pick="scrollTo" /></div>
  </div>
</template>

<script setup lang="ts">
import type { FlowField, FlowList, FormComponent, Role, StageMode } from "~/types/bpm";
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
const MODES: [StageMode, string][] = [["auto", "自動通過"], ["assigned", "有指派才停"], ["manual", "一定要處理"]];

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
const stageName = (id: string) => designer.flow!.nodes.find((n) => n.id === id)?.stageName ?? "已不存在的關卡";
const stageNames = (ids: string[]) => (ids.length > 2 ? `${stageName(ids[0]!)}等 ${ids.length} 關` : ids.map(stageName).join("、"));
const ownerText = (c: FormComponent) => (c.stages?.length ? stageNames(c.stages) : "申請人") + "填";
const fieldsOf = (id: string) => inputs.value.filter((c) => c.stages?.includes(id)).map((c) => c.label).join("、");
const bad = computed(() => new Set(designer.issues?.filter((i) => i.level === "error").map((i) => i.ref)));
const subs = computed(() => Object.fromEntries(designer.flow!.nodes.map((n) => {
  const s = designer.draft.binding.stages[n.id];
  return [n.id, n.type !== 1 ? "" : !s || s.mode === "auto" ? "自動" : roles.value.find((r) => r.id === s.roleId)?.name ?? "沒有負責人"];
})));

function show(id: string | null, nodes?: string[]) { lit.value = id; focus.value = nodes; }
function setMap(field: string, key: string) {
  if (key) map.value[field] = key; else Reflect.deleteProperty(map.value, field);
}
async function choose(id: number, refresh = false) {
  busy.value = true;
  problem.value = "";
  try { await designer.linkFlow(id, refresh); if (refresh) notice.ok("流程圖是最新的了"); }
  catch (e) { problem.value = (e as Error).message; }
  finally { busy.value = false; }
}

/** 依流程欄位產生元件：比大小的給金額或數字，有固定選項的給單選或下拉。申請人的放一區，各關的放另一區。 */
function generate() {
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
  const made = unmapped.value.map(make);
  for (const [title, list] of [["申請內容", made.filter((c) => !c.stages)], ["各關填寫", made.filter((c) => c.stages)]] as const) {
    if (!list.length) continue;
    const box = createComponent("section", taken);
    box.label = title;
    box.slots = [[...list]];
    designer.draft.schema.components.push(box);
  }
  notice.ok(`產生了 ${made.length} 個元件`, "選項和由誰填是推測的，可以回到設計頁調整。");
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
