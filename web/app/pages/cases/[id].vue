<template>
  <div class="container-site page">
    <p v-if="problem" class="t-lead">{{ problem }}</p>
    <template v-else-if="c">
      <header class="top">
        <div>
          <p class="note"><span class="t-num">{{ c.no }}</span>{{ tr("・{0} 第 {1} 版・{2}・{3} 送出", c.formName, c.formNumber, c.applicantName, formatTime(c.submittedAt)) }}</p>
          <h1 class="t-h1 mt-1 flex flex-wrap items-center gap-x-3 gap-y-1">{{ c.title }}<UiStatusTag :status="c.status" /></h1>
          <p v-if="summary" class="mt-1">{{ summary }}</p>
        </div>
        <div class="flex flex-wrap gap-2">
          <NuxtLink v-if="c.isMine && ['withdrawn', 'completed'].includes(c.status)" :to="`/apply/${c.formId}?from=${c.id}`" class="btn-ink btn-ink--ghost btn-ink--sm">{{ tr("用同樣內容再送一次") }}</NuxtLink>
          <UiConfirm v-if="c.canWithdraw" :title="tr('撤回這個案件？')" :description="tr('還沒處理的關卡會取消，不能復原。內容會留著，可以帶到新的申請。')" :action="tr('撤回')" @confirm="act(`/cases/${c!.id}/withdraw`, tr('案件已撤回'))">
            <button class="btn-ink btn-ink--ghost btn-ink--sm">{{ tr("撤回") }}</button>
          </UiConfirm>
        </div>
      </header>

      <div class="tabs mt-3" role="tablist" :aria-label="tr('案件')">
        <button v-for="t in TABS" :key="t.id" type="button" role="tab" class="tab" :aria-selected="tab === t.id" @click="tab = t.id">{{ t.name }}</button>
      </div>

      <div v-show="tab === 'content'" class="body" role="tabpanel">
        <div class="min-w-0">
          <section v-for="n in stuck" :key="n.nodeId" class="panel panel--stuck" role="alert">
            <h2 class="t-h3">{{ tr("卡在「{0}」", n.name) }}</h2>
            <p class="mt-2">{{ n.reason }}</p>
            <button v-if="n.canReopen" class="btn-ink btn-ink--sm mt-4" @click="act(`/cases/${c.id}/nodes/${n.nodeId}/reopen`, tr('可以重新填寫這一關了'))">{{ tr("重新填寫這一關") }}</button>
            <p v-else class="note mt-2">{{ c.isMine ? tr("可以撤回後改內容再送一次。") : tr("請申請人撤回後修正，或請流程管理員調整流程。") }}</p>
          </section>

          <section v-if="c.status === 'returned'" class="panel">
            <h2 class="t-h2">{{ c.isMine ? tr("退回給你修改") : tr("等{0}修改後重新送出", c.applicantName) }}</h2>
            <p v-if="returned" class="mt-2">{{ tr("{0}：{1}", returned.actorName, returned.message) }}</p>
            <NuxtLink v-if="c.isMine" :to="`/apply/draft?id=${c.id}`" class="btn-ink mt-4">{{ tr("修改內容") }}</NuxtLink>
          </section>

          <template v-for="n in c.nodes" :key="n.nodeId">
            <section v-for="s in n.signers.filter((x) => x.canAnswer)" :key="s.id" class="panel">
              <CaseAnswer :node="n" :signer="s" :busy="busy" @answer="(body) => act(`/cases/${c!.id}/signers/${s.id}/answer`, tr('已回覆'), body)" />
            </section>
          </template>

          <section v-for="n in asking" :key="n.nodeId" class="panel">
            <h2 class="t-h2">{{ tr("「{0}」等加簽", n.name) }}</h2>
            <CaseSigners :node="n" :busy="busy" @cancel="cancel" />
            <CaseHandover :node="n" :busy="busy" @send="(path, done, body) => handOver(n, path, done, body)" />
          </section>

          <section v-for="n in handle" :key="n.nodeId" class="panel">
            <h2 class="t-h2">{{ tr("輪到你：{0}", n.name) }}</h2>
            <p v-if="!ownFields(n.nodeId)" class="note mt-2">{{ tr("這一關沒有要填的欄位，確認做完就可以往下走。") }}</p>
            <CaseSigners :node="n" :busy="busy" @cancel="cancel" />
            <FormRenderer :schema="c.schema" :values="drafts[n.nodeId]!" view="stage" :stage="n.nodeId" :server-errors="serverErrors[n.nodeId]" :calc="{ caseId: c.id }" class="mt-5" @submit="complete(n)" @reset="drafts[n.nodeId] = stageValues(n.nodeId)">
              <template #default="{ submit, hasSubmit }"><button v-if="!hasSubmit" type="button" class="btn-ink mt-6" :disabled="busy" @click="submit">{{ tr("完成這一關") }}</button></template>
            </FormRenderer>
            <CaseHandover v-if="n.canManage" :node="n" :busy="busy" @send="(path, done, body) => handOver(n, path, done, body)" />
          </section>

          <section v-if="others.length" class="waiting">
            <div v-for="n in others" :key="n.nodeId">
              <span>{{ pending(n).length ? tr("「{0}」等{1}加簽", n.name, pending(n).map((s) => s.name).join(tr("、"))) : tr("「{0}」等{1}處理", n.name, n.roleName) }}</span>
              <button v-for="u in people(n)" :key="u.id" class="tool" @click="session.switchTo(u.id)">{{ tr("切換成{0}", u.name) }}</button>
              <CaseHandover v-if="n.canTransfer" class="basis-full" :node="n" :busy="busy" @send="(path, done, body) => handOver(n, path, done, body)" />
            </div>
          </section>

          <section class="sheet read">
            <FormRenderer :schema="c.schema" :values="c.data" view="read" />
            <div v-if="c.leaveParts?.length" class="mt-6"><p class="note">{{ tr("請假明細{0}", c.leaveState ? `・${LEAVE_STATES[c.leaveState]}` : "") }}</p><FormDays :parts="c.leaveParts" class="mt-1" /></div>
          </section>
        </div>
        <aside class="sheet">
          <h2 class="t-h2">{{ tr("歷程記錄") }}</h2>
          <CaseTimeline class="mt-3" :events="c.events" :nodes="c.nodes" :schema="c.schema" :people="c.people" />
        </aside>
      </div>
      <FlowSheet v-if="tab === 'flow'" class="mt-5" role="tabpanel" :flow="c.flow" :states="states" :taken="c.takenEdges" :subs="subs" />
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
const gone = ref(false);
const TABS = [{ id: "content", name: tr("內容") }, { id: "flow", name: tr("流程圖") }];
const tab = ref(TABS.some((t) => t.id === route.query.tab) ? String(route.query.tab) : "content");
watch(tab, (t) => window.history.replaceState(window.history.state, "", `${route.path}?tab=${t}`));
const drafts = reactive<Record<string, FormValues>>({});
const serverErrors = reactive<Record<string, Record<string, string>>>({});
useHead({ title: () => c.value?.title ?? tr("案件") });

const by = (fn: (n: CaseNode) => boolean) => computed(() => c.value?.nodes.filter(fn) ?? []);
const handle = by((n) => n.canHandle);
const stuck = by((n) => n.state === "stuck" && c.value!.status !== "withdrawn");
const pending = (n: CaseNode) => n.signers.filter((s) => s.state === "asked");
/** 我負責、正在等別人加簽的。 */
const asking = by((n) => n.canManage && !n.canHandle);
const others = by((n) => n.state === "waiting" && !n.canHandle && !n.canManage && !(pending(n).length === 1 && pending(n)[0]!.canAnswer) && c.value!.status !== "withdrawn");
const returned = computed(() => c.value?.events.findLast((e) => e.type === "returned"));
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
  if (pending(n).length) return session.users.filter((u) => u.id !== session.me?.id && pending(n).some((s) => s.userId === u.id));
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
// 卡住或被退回來重填的關卡，帶出上次填的，只改要改的
const stuckAgain = computed(() => new Set([
  ...(c.value?.events.filter((e) => e.type === "stuck").map((e) => e.nodeId) ?? []),
  ...(c.value?.nodes.filter((n) => c.value!.events.some((e) => e.type === "returned" && e.roleName === n.name)).map((n) => n.nodeId) ?? []),
]));

async function load() {
  try {
    const next = await session.api<CaseDetail>(`/cases/${Number(route.params.id)}`);
    if (next.status === "draft") return void navigateTo(`/apply/draft?id=${next.id}`, { replace: true });
    c.value = next;
    for (const n of next.nodes) if (n.canHandle) drafts[n.nodeId] ??= stageValues(n.nodeId);
    session.refreshTodos();
    problem.value = "";
  } catch (e) { problem.value = (e as Error).message; gone.value = e instanceof ApiError && e.status === 404; }
}
async function act(url: string, done: string, body?: unknown, method: "POST" | "DELETE" = "POST") {
  if (busy.value) return false;
  busy.value = true;
  let failed = false;
  try { await session.api(url, { method, body }); notice.ok(done); return true; }
  catch (e) { failed = true; notice.fail(e); if (e instanceof ApiError && e.errors) return e.errors; return false; }
  finally {
    busy.value = false;
    await load();
    // 有的表單處理完就不能再看，回到工作台，不要停在「找不到」
    if (problem.value && gone.value && !failed) await navigateTo("/");
  }
}
async function complete(n: CaseNode) {
  const r = await act(`/cases/${c.value!.id}/nodes/${n.nodeId}/complete`, tr("「{0}」完成了", n.name), { values: drafts[n.nodeId] });
  if (typeof r === "object") serverErrors[n.nodeId] = r;
  else if (r) Reflect.deleteProperty(drafts, n.nodeId);
}
const cancel = (id: number) => act(`/cases/${c.value!.id}/signers/${id}`, tr("加簽取消了"), undefined, "DELETE");
const handOver = (n: CaseNode, path: string, done: string, body: unknown) => act(`/cases/${c.value!.id}/nodes/${n.nodeId}/${path}`, done, body);
onMounted(load);
</script>

<style scoped>
.top { display: flex; flex-wrap: wrap; align-items: flex-end; justify-content: space-between; gap: 1.5rem; }
.body { display: grid; grid-template-columns: minmax(0, 3fr) minmax(0, 2fr); gap: 1.25rem; align-items: start; margin-top: 1.25rem; }
@media (max-width: 900px) { .body { grid-template-columns: minmax(0, 1fr); } }
.panel { padding: clamp(1.1rem, 3vw, 1.75rem); border: 1px solid var(--ui-primary); border-radius: 0.5rem; box-shadow: 0 0 0 1px var(--ui-primary); background: var(--ui-bg-elevated); }
.panel + .panel, .panel + .waiting { margin-top: 1rem; }
.read:not(:first-child) { margin-top: 1.25rem; }
.panel--stuck { border-color: var(--ui-error); box-shadow: 0 0 0 1px var(--ui-error); }
.waiting { padding: 0.35rem 1.25rem; border: 1px solid var(--ui-border); border-radius: 0.5rem; background: var(--ui-bg-elevated); }
.waiting > div { display: flex; flex-wrap: wrap; align-items: center; gap: 0.25rem 0.5rem; min-height: 2.75rem; }
.waiting > div + div { border-top: 1px solid var(--ui-border); }
.waiting .tool { color: var(--ui-primary); }
</style>
