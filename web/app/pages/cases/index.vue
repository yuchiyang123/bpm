<template>
  <div class="container-site page">
    <h1 class="t-h1">{{ tr("案件") }}<template v-if="lang !== 'en'"> <span class="t-em">Cases</span></template></h1>
    <div class="bar">
      <input v-model="q" type="search" class="input bar-search" :placeholder="tr('找標題、編號、申請人或表單')" :aria-label="tr('搜尋案件')">
      <select v-if="data?.forms.length || kind" v-model="kind" class="input bar-kind" :aria-label="tr('單據分類')">
        <option value="">{{ tr("所有單據") }}</option>
        <optgroup v-for="g in groups" :key="g.name" :label="g.label || tr('未分類')">
          <option v-if="g.name && g.forms.length > 1" :value="`c:${g.name}`">{{ tr("{0}全部（{1}）", g.label, g.count) }}</option>
          <option v-for="f in g.forms" :key="f.id" :value="`f:${f.id}`">{{ tr("{0}（{1}）", f.name, f.count) }}</option>
        </optgroup>
      </select>
      <div class="seg" role="group" :aria-label="tr('狀態')">
        <button v-for="s in statuses" :key="s.id" class="tool" :aria-pressed="status === s.id" @click="status = s.id">{{ s.name }}<span class="t-num">{{ s.count }}</span></button>
      </div>
      <label class="bar-mine"><input v-model="mine" type="checkbox"> {{ tr("只看我申請的") }}</label>
    </div>
    <p v-if="data && !data.items.length" class="note mt-8">{{ q || status || mine || kind ? tr("沒有符合的案件。") : tr("還沒有案件。") }}</p>
    <CaseRows v-else-if="data" :items="data.items" class="mt-6" :class="{ 'is-loading': loading }" />
    <div v-if="data && data.total > data.pageSize" class="pager">
      <button class="tool" :disabled="page <= 1" @click="page--">{{ tr("上一頁") }}</button>
      <span class="note t-num">{{ page }} / {{ Math.ceil(data.total / data.pageSize) }}</span>
      <button class="tool" :disabled="page * data.pageSize >= data.total" @click="page++">{{ tr("下一頁") }}</button>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { CasePage, CaseStatus } from "~/types/bpm";
useHead({ title: tr("案件") });
const session = useSession();
const notice = useNotice();
const route = useRoute();
const q = ref(String(route.query.q ?? ""));
const status = ref<CaseStatus | "">((route.query.status as CaseStatus) ?? "");
const mine = ref(false);
// c:分類 或 f:表單編號
const kind = ref(String(route.query.kind ?? ""));
const page = ref(1);
const data = ref<CasePage | null>(null);
const loading = ref(false);

const groups = computed(() => {
  const forms = data.value?.forms ?? [];
  return [...new Set(forms.map((f) => f.category))].map((name) => { const own = forms.filter((f) => f.category === name); return { name, label: own[0]?.categoryName ?? "", forms: own, count: own.reduce((n, f) => n + f.count, 0) }; });
});
const statuses = computed(() => {
  const counts = data.value?.counts ?? {};
  return [
    { id: "" as const, name: tr("全部"), count: Object.values(counts).reduce((a, b) => a + (b ?? 0), 0) },
    ...(Object.keys(STATUS_NAMES) as CaseStatus[]).map((id) => ({ id, name: STATUS_NAMES[id], count: counts[id] ?? 0 })),
  ];
});
let ticket = 0;
async function load() {
  const mineTicket = ++ticket;
  loading.value = true;
  try {
    const res = await session.api<CasePage>("/cases", { query: { q: q.value || undefined, status: status.value || undefined, mine: mine.value || undefined, form: kind.value.startsWith("f:") ? kind.value.slice(2) : undefined, category: kind.value.startsWith("c:") ? kind.value.slice(2) : undefined, page: page.value } });
    if (mineTicket === ticket) data.value = res; // 慢的舊結果不要蓋掉新的
  } catch (e) { notice.fail(e); } finally { if (mineTicket === ticket) loading.value = false; }
}
const search = useDebounceFn(() => { page.value === 1 ? load() : (page.value = 1); }, 200);
watch(q, search);
watch([status, mine, kind], () => { page.value === 1 ? load() : (page.value = 1); });
watch(page, load);
onMounted(load);
</script>

<style scoped>
.bar { display: flex; flex-wrap: wrap; align-items: center; gap: 0.85rem 1.25rem; margin-top: 2.5rem; }
.bar-search { flex: 1 1 18rem; max-width: 28rem; }
.bar-kind { width: auto; max-width: 100%; }
.bar-mine { display: inline-flex; align-items: center; gap: 0.5rem; min-height: 2.75rem; cursor: pointer; }
.bar-mine input { width: 1.1rem; height: 1.1rem; accent-color: var(--ui-text-highlighted); }
.is-loading { opacity: 0.6; transition: opacity 200ms 150ms; }
.pager { display: flex; align-items: center; justify-content: center; gap: 1rem; margin-top: 1.5rem; }
</style>
