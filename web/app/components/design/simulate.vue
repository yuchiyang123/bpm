<template>
  <div class="sim">
    <div class="sim-in">
      <div class="flex flex-wrap items-center justify-between gap-2">
        <h2 class="t-h2">{{ tr("試跑") }}</h2>
        <button type="button" class="tool" @click="randomize">{{ tr("隨機填一組") }}</button>
      </div>
      <p class="note mt-1">{{ tr("改任何一個值，右邊的路線馬上重算。不會送出案件。") }}</p>
      <div class="mt-6 grid gap-5"><FormField v-for="c in applicant" :key="c.id" v-model="values[c.key]" :c="{ ...c, required: false }" :note="calc.notes.value[c.key]" :days="calc.days.value[c.key]" preview /></div>
      <template v-if="staged.length">
        <h3 class="t-h3 mt-9">{{ tr("各關會填的值") }}</h3>
        <div class="mt-4 grid gap-5"><FormField v-for="c in staged" :key="c.id" v-model="values[c.key]" :c="{ ...c, required: false, help: who(c) }" preview /></div>
      </template>
      <p v-if="!applicant.length && !staged.length" class="note mt-6">{{ tr("還沒有元件對應到流程欄位，先到「流程」頁對應。") }}</p>
    </div>
    <div class="sim-out">
      <div class="sim-map"><FlowMap ref="map" :flow="designer.flow!" :states="states" :taken="taken" :subs="subs" :route="sim?.steps.map((s) => s.nodeId)" /></div>
      <div class="sim-bar">
        <p v-if="problem" class="error-text">{{ problem }}</p>
        <template v-else-if="sim">
          <div class="scrub">
            <button type="button" class="tool" :disabled="at <= 1" :aria-label="tr('上一步')" @click="walk(at - 1)">←</button>
            <input :key="sim.steps.length" v-model.number="at" type="range" min="1" :max="sim.steps.length" @input="walk(at)" :aria-label="tr('第 {0} 步，共 {1} 步', at, sim.steps.length)">
            <button type="button" class="tool" :disabled="at >= sim.steps.length" :aria-label="tr('下一步')" @click="walk(at + 1)">→</button>
            <span class="note t-num">{{ at }}/{{ sim.steps.length }}</span>
          </div>
          <p class="sim-now"><b>{{ step?.name }}</b><span class="note">{{ step?.roleName ? tr("{0}處理", step.roleName) : tr("自動通過") }}</span></p>
          <p v-for="r in step?.rules" :key="r.message" class="note">{{ tr("{0}：{1}", ACTION_NAMES[r.actionType ?? 1], r.message) }}</p>
          <p v-if="sim.status === 'stuck' && at === sim.steps.length" class="error-text sim-stuck" role="status">{{ sim.stuckReason }}</p>
        </template>
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent, FormValues, NodeState, Simulation } from "~/types/bpm";
const designer = inject(designerKey)!;
const session = useSession();
const values = ref<FormValues>(initialValues(designer.draft.schema));
const sim = ref<Simulation | null>(null);
const at = ref(1);
const problem = ref("");
const calc = useCalc({ schema: () => designer.draft.schema, values: () => values.value, source: () => ({ draftId: designer.id }), before: designer.save });
const map = useTemplateRef<{ center: (id: string) => void; fit: (ids: string[]) => void }>("map");

// 影響路線的欄位，加上它們的顯示條件用到的欄位
const relevant = computed(() => {
  const inputs = inputsOf(designer.draft.schema);
  const keys = new Set(Object.values(designer.draft.binding.fieldMap));
  for (const c of flatten(designer.draft.schema.components)) if (flatten([c]).some((x) => keys.has(x.key))) conditionFields(c.visibleWhen).forEach((k) => keys.add(k));
  // 計算欄位要連同它的來源一起填，一直往前找到不用算的為止
  const all = inputs.map((c) => c.key);
  for (let size = -1; size !== keys.size;) { size = keys.size; for (const c of inputs) if (keys.has(c.key)) calcUses(c, all).forEach((k) => keys.add(k)); }
  return inputs.filter((c) => keys.has(c.key));
});
const applicant = computed(() => relevant.value.filter((c) => filledBy(c, null)));
const staged = computed(() => relevant.value.filter((c) => !filledBy(c, null)));
const stageName = (id: string) => designer.flow!.nodes.find((n) => n.id === id)?.stageName;
const who = (c: FormComponent) => c.stages!.map(stageName).join(tr("、"));

const step = computed(() => sim.value?.steps[at.value - 1]);
const shown = computed(() => sim.value?.steps.slice(0, at.value) ?? []);
const states = computed<Record<string, NodeState>>(() => Object.fromEntries(shown.value.map((s) => [s.nodeId, s.state])));
const taken = computed(() => { const on = new Set(shown.value.map((s) => s.nodeId)); return sim.value?.edges.filter((i) => { const e = designer.flow!.edges[i]!; return on.has(e.sourceNodeId) && on.has(e.targetNodeId); }); });
const subs = computed(() => Object.fromEntries(sim.value?.steps.map((s) => [s.nodeId, s.roleName ?? ""]) ?? []));
function walk(to: number) { at.value = to; if (step.value) map.value?.center(step.value.nodeId); }

let ticket = 0;
async function run() {
  const mine = ++ticket;
  if (!(await designer.save())) return;
  try {
    const s = await session.api<Simulation>(`/forms/${designer.id}/simulate`, { method: "POST", body: { values: values.value } });
    if (mine !== ticket) return;
    const wasEnd = !sim.value || at.value >= sim.value.steps.length;
    sim.value = s;
    problem.value = "";
    at.value = wasEnd ? s.steps.length : Math.min(at.value, s.steps.length);
    map.value?.fit(s.steps.map((x) => x.nodeId)); // 重算後看整條路線
  } catch (e) { if (mine === ticket) problem.value = (e as Error).message; }
}
const runSoon = useDebounceFn(run, 200);
watch(values, runSoon, { deep: true });
onMounted(run);

function randomize() {
  const pick = <T,>(xs: T[]) => xs[Math.floor(Math.random() * xs.length)];
  for (const c of relevant.value) {
    if (isCalculated(c)) continue;
    if (c.options?.length) values.value[c.key] = pick(c.options)!.value;
    else if (c.type === "switch" || c.type === "checkbox") values.value[c.key] = Math.random() < 0.5;
    else if (c.type === "period" || c.type === "daterange") {
      const start = new Date(Date.now() + Math.random() * 60 * 86400000);
      const end = new Date(start.getTime() + Math.floor(Math.random() * 7) * 86400000);
      values.value[c.key] = { start: start.toISOString().slice(0, 10), end: end.toISOString().slice(0, 10) };
    } else if (isNumber(c.type)) {
      const field = Object.entries(designer.draft.binding.fieldMap).find(([, k]) => k === c.key)?.[0];
      const marks = designer.analysis?.fields.find((f) => f.name === field)?.values.map(Number).filter(Number.isFinite) ?? [];
      values.value[c.key] = marks.length ? Math.max(1, pick(marks)! + pick([-1, 0, 1])!) : Math.ceil(Math.random() * 100);
    }
  }
}
</script>

<style scoped>
.sim { display: grid; grid-template-columns: minmax(17rem, 24rem) minmax(0, 1fr); height: 100%; }
.sim-in { position: relative; overflow-y: auto; padding: 1.75rem var(--gutter) 4rem; container-type: inline-size; }
.sim-out { display: grid; grid-template-rows: minmax(0, 1fr) auto; border-left: 1px solid var(--ui-border); min-height: 0; }
.sim-map { min-height: 0; }
.sim-bar { min-height: 8.5rem; padding: 0.9rem 1.25rem 1.1rem; border-top: 1px solid var(--ui-border); background: var(--ui-bg-elevated); }
.scrub { display: flex; align-items: center; gap: 0.5rem; }
.scrub input { flex: 1; min-width: 0; height: 2.25rem; accent-color: var(--ui-text-highlighted); cursor: ew-resize; }
.sim-now { display: flex; align-items: baseline; gap: 0.75rem; }
.sim-now b { font-weight: 650; color: var(--ui-text-highlighted); }
.sim-stuck { max-height: 6rem; overflow-y: auto; }
@media (max-width: 900px) { .sim { display: block; overflow-y: auto; } .sim-in { overflow: visible; padding-bottom: 2rem; } .sim-out { display: block; border-left: 0; border-top: 1px solid var(--ui-border); } .sim-map { height: 24rem; } .sim-bar { position: sticky; bottom: 0; } }
</style>
