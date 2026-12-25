<template>
  <div class="container-site page">
    <p v-if="problem" class="t-lead">{{ problem }}</p>
    <template v-else-if="c">
      <header class="top">
        <div>
          <p class="note"><span class="t-num">{{ c.no }}</span>{{ tr("・{0} 第 {1} 版・{2}・{3} 送出", c.formName, c.formNumber, c.applicantName, formatTime(c.submittedAt)) }}</p>
          <h1 class="t-h2 mt-2">{{ c.title }}</h1>
          <p class="mt-4 flex flex-wrap items-center gap-x-4"><UiStatusTag :status="c.status" /><span class="note">{{ summary }}</span></p>
        </div>
        <div class="flex flex-wrap gap-2">
          <NuxtLink v-if="c.isMine && ['withdrawn', 'completed'].includes(c.status)" :to="`/apply/${c.formId}?from=${c.id}`" class="btn-ink btn-ink--ghost btn-ink--sm">{{ tr("用同樣內容再送一次") }}</NuxtLink>
          <UiConfirm v-if="c.canWithdraw" :title="tr('撤回這個案件？')" :description="tr('還沒處理的關卡會取消，不能復原。內容會留著，可以帶到新的申請。')" :action="tr('撤回')" @confirm="act(`/cases/${c!.id}/withdraw`, tr('案件已撤回'))">
            <button class="btn-ink btn-ink--ghost btn-ink--sm">{{ tr("撤回") }}</button>
          </UiConfirm>
        </div>
      </header>

      <div class="body">
        <div class="left">
          <section v-for="n in stuck" :key="n.nodeId" class="panel panel--stuck" role="alert">
            <h2 class="t-h3">{{ tr("卡在「{0}」", n.name) }}</h2>
            <p class="mt-2">{{ n.reason }}</p>
            <button v-if="n.canReopen" class="btn-ink btn-ink--sm mt-4" @click="act(`/cases/${c.id}/nodes/${n.nodeId}/reopen`, tr('可以重新填寫這一關了'))">{{ tr("重新填寫這一關") }}</button>
            <p v-else class="note mt-2">{{ c.isMine ? tr("可以撤回後改內容再送一次。") : tr("請申請人撤回後修正，或請流程管理員調整流程。") }}</p>
          </section>

          <section v-for="n in handle" :key="n.nodeId" class="panel">
            <h2 class="t-h2">{{ tr("輪到你：{0}", n.name) }}</h2>
            <p v-if="!ownFields(n.nodeId)" class="note mt-2">{{ tr("這一關沒有要填的欄位，確認做完就可以往下走。") }}</p>
            <FormRenderer :schema="c.schema" :values="drafts[n.nodeId]!" view="stage" :stage="n.nodeId" :server-errors="serverErrors[n.nodeId]" :calc="{ caseId: c.id }" class="mt-5" @submit="complete(n)" @reset="drafts[n.nodeId] = stageValues(n.nodeId)">
              <template #default="{ submit, hasSubmit }"><button v-if="!hasSubmit" type="button" class="btn-ink mt-6" :disabled="busy" @click="submit">{{ tr("完成這一關") }}</button></template>
            </FormRenderer>
          </section>

          <section v-if="others.length" class="waiting">
            <p v-for="n in others" :key="n.nodeId">
              <span>{{ tr("「{0}」等{1}處理", n.name, n.roleName) }}</span>
              <button v-for="u in people(n)" :key="u.id" class="tool" @click="session.switchTo(u.id)">{{ tr("切換成{0}", u.name) }}</button>
            </p>
          </section>

          <section class="mt-10">
            <h2 class="t-h2">{{ tr("內容") }}</h2>
            <FormRenderer :schema="c.schema" :values="c.data" view="read" class="mt-5" />
            <div v-if="c.leaveParts?.length" class="mt-6"><p class="note">{{ tr("請假明細{0}", c.leaveState ? `・${LEAVE_STATES[c.leaveState]}` : "") }}</p><FormDays :parts="c.leaveParts" class="mt-1" /></div>
          </section>
        </div>

        <aside class="right">
          <div class="map-box"><FlowMap ref="map" :flow="c.flow" :states="states" :taken="c.takenEdges" :subs="subs" :focus="focus" embedded /></div>
          <h2 class="t-h2 mt-10">{{ tr("經過") }}</h2>
          <CaseTimeline :events="c.events" :schema="c.schema" :applicant="c.applicantName" class="mt-5" @focus="focusNode" />
        </aside>
      </div>
    </template>
  </div>
</template>

<script setup lang="ts">
import type { CaseDetail, CaseNode, FormValues } from "~/types/bpm";
const session = useSession();
const notice = useNotice();
const route = useRoute();
const c = ref<CaseDetail | null>(null);
const problem = ref("");
const busy = ref(false);
const focus = ref<string[]>();
const map = useTemplateRef<{ center: (id: string) => void; reset: (ms: number) => void }>("map");
const drafts = reactive<Record<string, FormValues>>({});
const serverErrors = reactive<Record<string, Record<string, string>>>({});
useHead({ title: () => c.value?.title ?? tr("案件") });

const by = (fn: (n: CaseNode) => boolean) => computed(() => c.value?.nodes.filter(fn) ?? []);
const handle = by((n) => n.canHandle);
const stuck = by((n) => n.state === "stuck" && c.value!.status !== "withdrawn");
const others = by((n) => n.state === "waiting" && !n.canHandle && c.value!.status !== "withdrawn");
const states = computed(() => Object.fromEntries(c.value!.nodes.map((n) => [n.nodeId, n.state])));
const subs = computed(() => Object.fromEntries(c.value!.flow.nodes.map((n) => {
  const done = c.value!.nodes.find((x) => x.nodeId === n.id);
  return [n.id, done?.completedBy ?? c.value!.stageRoles[n.id] ?? ""];
})));
const summary = computed(() => {
  const x = c.value!;
  if (x.status === "completed") return tr("{0} 結案，最後經過「{1}」", formatTime(x.finishedAt), x.outcome);
  const here = x.nodes.filter((n) => n.state === "waiting").map((n) => n.name);
  return x.status === "running" && here.length ? tr("停在 {0}", here.join(tr("、"))) : "";
});
const people = (n: CaseNode) => {
  if (!session.me?.devSwitch) return [];
  if (n.assigneeId) return [session.users.find((u) => u.id === n.assigneeId) ?? { id: n.assigneeId, name: n.roleName ?? n.assigneeId }];
  return session.users.filter((u) => n.roleId && u.roles.includes(n.roleId));
};
const LEAVE_STATES = { held: tr("額度先保留，核准後才扣"), approved: tr("已核准，額度已扣"), cancelled: tr("沒有扣額度") };
const ownFields = (id: string) => inputsOf(c.value!.schema).some((x) => filledBy(x, id));
// 前面填的值照抄給條件顯示用；自己這關的欄位從預設值開始
const stageValues = (id: string): FormValues => {
  const base = initialValues(c.value!.schema, c.value!.data);
  for (const x of inputsOf(c.value!.schema)) if (filledBy(x, id)) base[x.key] = stuckAgain.value.has(id) ? c.value!.data[x.key] ?? defaultValue(x) : defaultValue(x);
  return base;
};
const stuckAgain = computed(() => new Set(c.value?.events.filter((e) => e.type === "stuck").map((e) => e.nodeId)));

async function load() {
  try {
    const next = await session.api<CaseDetail>(`/cases/${Number(route.params.id)}`);
    if (next.status === "draft") return void navigateTo(`/apply/draft?id=${next.id}`, { replace: true });
    c.value = next;
    for (const n of next.nodes) if (n.canHandle) drafts[n.nodeId] ??= stageValues(n.nodeId);
    session.refreshTodos();
    problem.value = "";
  } catch (e) { problem.value = (e as Error).message; }
}
async function act(url: string, done: string, body?: unknown) {
  if (busy.value) return false;
  busy.value = true;
  try { await session.api(url, { method: "POST", body }); notice.ok(done); return true; }
  catch (e) { notice.fail(e); if (e instanceof ApiError && e.errors) return e.errors; return false; }
  finally { busy.value = false; await load(); await nextTick(); setTimeout(() => map.value?.reset(500), 60); }
}
async function complete(n: CaseNode) {
  const r = await act(`/cases/${c.value!.id}/nodes/${n.nodeId}/complete`, tr("「{0}」完成了", n.name), { values: drafts[n.nodeId] });
  if (typeof r === "object") serverErrors[n.nodeId] = r;
  else if (r) Reflect.deleteProperty(drafts, n.nodeId);
}
let timer: ReturnType<typeof setTimeout>;
function focusNode(id: string | null) {
  clearTimeout(timer);
  focus.value = id ? [id] : undefined;
  if (id) timer = setTimeout(() => map.value?.center(id), 250);
}
onMounted(load);
</script>

<style scoped>
.top { display: flex; flex-wrap: wrap; align-items: flex-end; justify-content: space-between; gap: 1.5rem; }
.body { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: clamp(2rem, 5vw, 4.5rem); margin-top: 2.5rem; }
.panel { padding: clamp(1.1rem, 3vw, 1.75rem); border: 1px solid var(--ui-text-highlighted); border-radius: var(--radius-card); background: var(--ui-bg-elevated); }
.panel + .panel, .panel + .waiting { margin-top: 1rem; }
.panel--stuck { border-color: var(--ui-primary); }
.waiting p { display: flex; flex-wrap: wrap; align-items: center; gap: 0.25rem 0.5rem; padding-block: 0.4rem; border-bottom: 1px solid var(--ui-border); }
.waiting .tool { text-decoration: underline; text-underline-offset: 0.25em; text-decoration-color: var(--ui-border-accented); }
.map-box { height: 30rem; border: 1px solid var(--ui-border); border-radius: var(--radius-card); overflow: hidden; }
@media (max-width: 900px) { .body { grid-template-columns: minmax(0, 1fr); } .map-box { height: 24rem; } }
</style>
