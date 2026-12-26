<template>
  <div class="container-site page">
    <div class="page-head">
      <h1 class="t-h1">{{ tr("通知信") }}</h1>
      <button type="button" class="btn-ink btn-ink--ghost" :disabled="busy" @click="test">{{ tr("寄測試信給自己") }}</button>
    </div>
    <p v-if="data?.simulated" class="note mt-2">{{ tr("現在是模擬：信都寫好了，但不會真的寄出去。") }}</p>
    <p v-else-if="data?.redirectTo" class="note mt-2">{{ tr("測試中：所有的信都改寄到 {0}。", data.redirectTo) }}</p>
    <input v-model="q" type="search" class="input search" :placeholder="tr('找收件人、Email 或主旨')" :aria-label="tr('搜尋通知信')">
    <div class="tabs mt-4" role="group" :aria-label="tr('狀態')">
      <button type="button" class="tab" :aria-pressed="!problems" @click="problems = false">{{ tr("全部") }}</button>
      <button type="button" class="tab" :aria-pressed="problems" @click="problems = true">{{ tr("沒寄出") }}<span class="t-num">{{ data?.problems ?? 0 }}</span></button>
    </div>
    <p v-if="data && !data.items.length" class="note mt-5">{{ problems ? tr("沒有寄不出去的信。") : q ? tr("沒有符合的信。") : tr("還沒有通知信。有案件送出後就會出現。") }}</p>
    <div v-else-if="data" class="rows mt-4">
      <div class="row row-head mail" aria-hidden="true"><span>{{ tr("主旨") }}</span><span>{{ tr("收件人") }}</span><span>{{ tr("狀態") }}</span><span class="when">{{ tr("時間") }}</span></div>
      <details v-for="m in data.items" :key="m.id" class="item">
        <summary class="row mail">
          <span class="row-title">{{ m.subject }}</span>
          <span class="to">{{ m.toName }}</span>
          <span class="state" :class="{ 'is-bad': bad(m) }">{{ STATES[m.state] }}</span>
          <time class="when note" :datetime="m.createdAt">{{ timeAgo(m.createdAt) }}</time>
        </summary>
        <div class="open">
          <p v-if="m.address" class="note">{{ m.address }}</p>
          <p v-if="m.error" class="err">{{ m.error }}<template v-if="m.nextTry">{{ tr("（{0} 再試）", formatTime(m.nextTry)) }}</template></p>
          <p v-else-if="m.state === 'noAddress'" class="err">{{ tr("不知道要寄到哪裡。在員工資料補上 Email，再按重寄。") }}</p>
          <p v-if="m.body" class="body">{{ m.body }}</p>
          <p v-else class="note">{{ tr("內容和限閱的欄位有關，這裡不顯示。") }}</p>
          <div class="flex flex-wrap gap-2">
            <NuxtLink v-if="m.caseId" :to="`/cases/${m.caseId}`" class="btn-ink btn-ink--ghost btn-ink--sm">{{ tr("打開案件") }}</NuxtLink>
            <button v-if="bad(m)" type="button" class="btn-ink btn-ink--sm" :disabled="busy" @click="retry(m)">{{ tr("重寄") }}</button>
          </div>
        </div>
      </details>
    </div>
    <div v-if="data && data.total > data.pageSize" class="pager">
      <button class="tool" :disabled="page <= 1" @click="page--">{{ tr("上一頁") }}</button>
      <span class="note t-num">{{ page }} / {{ Math.ceil(data.total / data.pageSize) }}</span>
      <button class="tool" :disabled="page * data.pageSize >= data.total" @click="page++">{{ tr("下一頁") }}</button>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { Letter, LetterPage, LetterState } from "~/types/bpm";
useHead({ title: tr("通知信") });
const session = useSession();
const notice = useNotice();
const STATES: Record<LetterState, string> = { waiting: tr("等著寄"), sent: tr("已寄出"), simulated: tr("模擬寄出"), failed: tr("寄失敗"), noAddress: tr("沒有 Email") };
const bad = (m: Letter) => m.state === "failed" || m.state === "noAddress";
const data = ref<LetterPage | null>(null);
const q = ref("");
const problems = ref(false);
const page = ref(1);
const busy = ref(false);

let ticket = 0;
async function load() {
  const mine = ++ticket;
  try {
    const res = await session.api<LetterPage>("/mails", { query: { q: q.value || undefined, problems: problems.value || undefined, page: page.value } });
    if (mine === ticket) data.value = res;
  } catch (e) { notice.fail(e); }
}
const restart = () => { if (page.value === 1) load(); else page.value = 1; };
watch(q, useDebounceFn(restart, 200));
watch(problems, restart);
watch(page, load);
onMounted(load);
// 還有等著寄的就過幾秒再看一次
useIntervalFn(() => { if (!document.hidden && data.value?.items.some((m) => m.state === "waiting")) load(); }, 4000);

async function send(url: string, done: string) {
  busy.value = true;
  try { await session.api(url, { method: "POST" }); notice.ok(done); await load(); } catch (e) { notice.fail(e); } finally { busy.value = false; }
}
const test = () => send("/mails/test", tr("測試信排進去了，幾秒後會寄"));
const retry = (m: Letter) => send(`/mails/${m.id}/retry`, tr("排進去了，幾秒後會寄"));
</script>

<style scoped>
.search { max-width: 28rem; margin-top: 1.25rem; }
.mail { grid-template-columns: minmax(0, 1fr) 10rem 6rem 6rem; font-size: 0.9375rem; }
.row-head.mail { font-size: 0.8125rem; }
.when { text-align: right; }
.item + .item { border-top: 1px solid var(--ui-border); }
.item summary { border-bottom: 0; cursor: pointer; list-style: none; }
.item summary::-webkit-details-marker { display: none; }
.is-bad, .err { color: var(--ui-error); }
.open { display: grid; justify-items: start; gap: 0.75rem; padding: 0.25rem 1.25rem 1.25rem; font-size: 0.9375rem; }
.body { max-width: 42rem; white-space: pre-wrap; overflow-wrap: anywhere; line-height: 1.7; }
.pager { display: flex; align-items: center; justify-content: center; gap: 1rem; margin-top: 1.5rem; }
@media (hover: hover) { .item summary:hover { background: var(--ui-bg-muted); } }
@media (max-width: 800px) {
  .mail { grid-template-columns: minmax(0, 1fr) auto; }
  .row-head.mail { display: none; }
  .to, .when { font-size: 0.875rem; color: var(--ui-text-muted); }
  .state { text-align: right; }
  .to { grid-row: 2; } .when { grid-row: 2; }
  .open { padding-inline: 1rem; }
}
</style>
