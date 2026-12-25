<template>
  <div class="grid gap-10">
    <section>
      <div class="seg" role="radiogroup" :aria-label="tr('要匯入什麼')"><button v-for="k in kinds" :key="k.id" type="button" role="radio" class="tool" :aria-checked="kind === k.id" @click="kind = k.id">{{ k.name }}</button></div>
      <p class="note mt-3 max-w-[44em]">{{ kinds.find((k) => k.id === kind)?.note }}</p>
      <div class="mt-4 flex flex-wrap items-center gap-3">
        <label class="btn-ink btn-ink--sm file">{{ file ? tr("換一個檔案") : tr("選擇 Excel 或 CSV") }}<input type="file" accept=".xlsx,.xls,.csv,.txt,.tsv" class="sr-only" @change="choose"></label>
        <button type="button" class="tool" @click="template">{{ tr("下載範本") }}</button>
        <span v-if="file" class="note">{{ file.name }}・{{ formatSize(file.size) }}</span>
      </div>
      <p v-if="problem" class="error-text mt-3" role="alert">{{ problem }}</p>
    </section>

    <template v-if="result">
      <section>
        <h2 class="t-h2">{{ tr("欄位對應") }}</h2>
        <p class="note">{{ tr("{0}第 {1} 列當成欄位名稱，共 {2} 列資料。", result.remembered ? tr("套用了上次的對應。") : tr("照欄位名稱先猜好了。"), result.headerRow, result.total) }}</p>
        <ul v-if="result.notes.length" class="notes"><li v-for="n in result.notes" :key="n">{{ n }}</li></ul>
        <div class="map">
          <label v-if="result.sheets.length" class="f"><span>{{ tr("工作表") }}</span><select class="input input--sm" :value="result.mapping.sheet" :disabled="busy" @change="send(false, { ...result.mapping, sheet: val($event), columns: null })"><option v-for="s in result.sheets" :key="s" :value="s">{{ s }}</option></select></label>
          <label v-if="result.askMonth || result.mapping.month" class="f"><span>{{ tr("班表是哪個月") }}</span><input type="month" class="input input--sm" :value="result.mapping.month" :disabled="busy" @change="set({ month: val($event) || undefined })"></label>
          <label v-if="result.askDateOrder" class="f"><span>{{ tr("日期的順序") }}</span><select class="input input--sm" :value="result.mapping.dateOrder ?? ''" :disabled="busy" @change="set({ dateOrder: (val($event) || undefined) as ImportMapping['dateOrder'] })"><option value="">{{ tr("請選") }}</option><option value="monthFirst">{{ tr("月/日/年") }}</option><option value="dayFirst">{{ tr("日/月/年") }}</option></select></label>
          <label v-if="kind === 'grants'" class="f"><span>{{ tr("沒寫單位的數字是") }}</span><select class="input input--sm" :value="String(!!result.mapping.hours)" :disabled="busy" @change="set({ hours: val($event) === 'true' })"><option value="false">{{ tr("天") }}</option><option value="true">{{ tr("小時") }}</option></select></label>
        </div>
        <div class="map">
          <label v-for="f in result.fields" :key="f.key" class="f"><span>{{ f.name }}<b v-if="f.required" class="req">{{ tr("* 必填") }}</b></span>
            <select class="input input--sm" :value="result.mapping.columns[f.key] ?? ''" :disabled="busy" @change="remap(f.key, ($event.target as HTMLSelectElement).value)"><option value="">{{ f.required ? tr("還沒對應") : tr("不匯入") }}</option><option v-for="h in result.headers" :key="h" :value="h">{{ h }}</option></select>
          </label>
        </div>
        <fieldset v-if="kind === 'employees' && extra.length" class="mt-4"><legend class="note">{{ tr("檔案裡多的欄位，勾選就保留成自訂欄位，表單可以帶出來用") }}</legend>
          <label v-for="h in extra" :key="h" class="ck mr-5"><input type="checkbox" :checked="result.mapping.custom?.includes(h)" :disabled="busy" @change="keep(h)">{{ h }}</label>
        </fieldset>
      </section>

      <section v-if="result.unknown.length" :class="{ 'is-busy': busy }">
        <h2 class="t-h2">{{ tr("代號對照") }}</h2>
        <p class="note">{{ tr("這些是你們公司自己的寫法，選一次就會記住，下次不用再選。") }}</p>
        <template v-for="u in result.unknown" :key="u.field">
          <h3 class="t-h3 mt-4">{{ u.name }}</h3>
          <div class="map"><label v-for="v in u.values" :key="v.value" class="f"><span>{{ tr("「{0}」{1} 筆", v.value, v.count) }}</span><select v-model="picked[`${u.field}|${v.value}`]" class="input input--sm" :disabled="busy"><option :value="undefined">{{ tr("請選") }}</option><option v-for="c in u.choices" :key="c.id" :value="c.id">{{ c.name }}</option></select></label></div>
        </template>
        <button type="button" class="btn-ink btn-ink--sm mt-4" :disabled="busy || !Object.values(picked).some(Boolean)" @click="translate">{{ tr("套用對照") }}</button>
      </section>

      <section :class="{ 'is-busy': busy }">
        <h2 class="t-h2">{{ result.errorCount ? tr("有 {0} 個地方要修", result.errorCount) : result.skipped ? tr("會略過 {0} 筆", result.skipped) : tr("檢查通過") }}</h2>
        <div v-if="result.errorCount || result.skipped || result.mapping.blankRefs" class="mt-3 grid justify-items-start">
          <label v-if="result.missingRefs || result.mapping.blankRefs" class="ck"><input type="checkbox" :checked="result.mapping.blankRefs" :disabled="busy" @change="set({ blankRefs: !result.mapping.blankRefs })">{{ tr("找不到的主管和代理人先留空") }}</label>
          <label class="ck"><input type="checkbox" :checked="result.mapping.skipBad" :disabled="busy" @change="set({ skipBad: !result.mapping.skipBad })">{{ tr("略過有錯的，其他先匯入") }}</label>
        </div>
        <template v-if="result.errors.length">
          <p class="note">{{ result.errorCount ? tr("在原本的檔案改好再選一次。還有錯誤時整批都不會匯入。") : tr("這些不會匯入，改好之後可以再匯入一次。") }}</p>
          <ul class="errors"><li v-for="(e, i) in result.errors" :key="i"><span class="t-num">{{ e.row ? tr("第 {0} 列", e.row) : tr("整份") }}</span><span>{{ e.column }}</span><span>{{ e.message }}{{ e.count > 1 ? tr("，共 {0} 筆", e.count) : "" }}</span></li></ul>
          <p v-if="result.errors.length >= 200" class="note mt-2">{{ tr("只列出前 {0} 種。", result.errors.length) }}</p>
        </template>
        <template v-if="!result.errorCount">
          <p class="note mt-3">{{ tr("新增 {0} 筆、更新 {1} 筆、沒有變動 {2} 筆。{3}", result.added, result.updated, result.same, kind === "employees" ? tr("檔案裡空白的格子不會清掉原本的資料。") : "") }}</p>
          <button type="button" class="btn-ink mt-4" :disabled="busy || !(result.added + result.updated)" @click="send(true)">{{ result.added + result.updated ? tr("匯入 {0} 筆", result.added + result.updated) : tr("沒有要匯入的變動") }}</button>
        </template>
        <div v-if="result.preview.length" class="scroll">
          <table>
            <thead><tr><th>{{ tr("列") }}</th><th>{{ tr("動作") }}</th><th v-for="c in result.previewColumns" :key="c">{{ c }}</th></tr></thead>
            <tbody><tr v-for="(r, n) in result.preview" :key="n"><td class="t-num">{{ r.row }}</td><td>{{ { add: tr("新增"), update: tr("更新"), same: tr("不變") }[r.action] }}</td><td v-for="(x, i) in r.cells" :key="i">{{ x }}</td></tr></tbody>
          </table>
        </div>
      </section>
    </template>
  </div>
</template>

<script setup lang="ts">
// 同一個檔案送兩次：先檢查與預覽，確認後再真的寫入。後端不留檔案。
import type { ImportKind, ImportMapping, ImportResult } from "~/types/bpm";
const emit = defineEmits<{ changed: [] }>();
const session = useSession();
const notice = useNotice();
const ALL: { id: ImportKind; name: string; need: string; note: string }[] = [
  { id: "employees", name: tr("員工"), need: "", note: tr("用員工編號認人，編號一樣就更新。主管可以填編號或姓名，順序不拘。") },
  { id: "calendar", name: tr("假日"), need: "calendar", note: tr("可以直接放人事行政總處的「政府行政機關辦公日曆表」CSV。") },
  { id: "roster", name: tr("班表"), need: "calendar", note: tr("一人一列、日期橫排的班表可以直接放，一列是一個人的一天也可以。休假填「休」「例」「X」都看得懂。") },
  { id: "grants", name: tr("假別額度"), need: "leave", note: tr("同一個人、同假別、同期間再匯入一次是更新，不會變成兩倍。沒填日期就是今年整年。依年資給的假別，匯入的剩餘額度會取代目前這一期，下一期起自動給。") },
];
const kinds = computed(() => ALL.filter((k) => !k.need || session.me?.features.includes(k.need)));
const kind = ref<ImportKind>("employees");
const file = shallowRef<File | null>(null);
const result = ref<ImportResult | null>(null);
const problem = ref("");
const busy = ref(false);
const picked = ref<Record<string, string | undefined>>({});
const val = (e: Event) => (e.target as HTMLInputElement).value;
const set = (change: Partial<ImportMapping>) => send(false, { ...result.value!.mapping, ...change });
function translate() {
  const values: Record<string, Record<string, string>> = JSON.parse(JSON.stringify(result.value!.mapping.values ?? {}));
  for (const [k, to] of Object.entries(picked.value)) if (to) { const at = k.indexOf("|"); (values[k.slice(0, at)] ??= {})[k.slice(at + 1)] = to; }
  set({ values });
}
const extra = computed(() => { const used = new Set(Object.values(result.value?.mapping.columns ?? {})); return result.value?.headers.filter((h) => !used.has(h)) ?? []; });
watch(kind, () => { file.value = null; result.value = null; problem.value = ""; });

async function send(commit: boolean, mapping: ImportMapping | undefined = result.value?.mapping) {
  if (!file.value || busy.value) return;
  busy.value = true;
  const body = new FormData();
  body.append("file", file.value);
  if (mapping) body.append("mapping", JSON.stringify(mapping));
  try {
    const r = await session.api<ImportResult>(`/import/${kind.value}`, { method: "POST", body, query: { commit } });
    problem.value = "";
    if (!commit) { picked.value = Object.fromEntries(r.unknown.flatMap((u) => u.values.map((v) => [`${u.field}|${v.value}`, v.to]))); return void (result.value = r); }
    notice.ok(tr("匯入完成：新增 {0} 筆、更新 {1} 筆", r.added, r.updated));
    file.value = null;
    result.value = null;
    emit("changed");
  } catch (e) { problem.value = (e as Error).message; } finally { busy.value = false; }
}
function choose(e: Event) {
  const input = e.target as HTMLInputElement;
  const picked = input.files?.[0];
  input.value = "";
  if (!picked) return;
  file.value = picked;
  result.value = null;
  send(false, undefined);
}
function remap(key: string, header: string) {
  const { columns } = result.value!.mapping;
  const next = Object.fromEntries(Object.entries(columns).filter(([k, h]) => k !== key && h !== header));
  if (header) next[key] = header;
  set({ columns: next, hours: key === "days" ? undefined : result.value!.mapping.hours });
}
function keep(h: string) {
  const { custom = [] } = result.value!.mapping;
  set({ custom: custom.includes(h) ? custom.filter((x) => x !== h) : [...custom, h] });
}
const template = () => session.download(`/import/${kind.value}/template`, tr("{0}匯入範本.csv", ALL.find((k) => k.id === kind.value)!.name)).catch(() => notice.fail(new Error(tr("範本下載失敗"))));
</script>

<style scoped>
.file { cursor: pointer; }
.file:focus-within { outline: 2px solid var(--ui-primary); outline-offset: 2px; }
.map { display: grid; grid-template-columns: repeat(auto-fill, minmax(12rem, 1fr)); gap: 0.75rem 1rem; margin-top: 1rem; }
.notes { margin-top: 0.75rem; padding-left: 1.1rem; list-style: disc; font-size: 0.9375rem; }
.is-busy { opacity: 0.6; }
.errors { margin-top: 1rem; border-top: 1px solid var(--ui-border); }
.errors li { display: grid; grid-template-columns: 5.5rem 7rem minmax(0, 1fr); gap: 0.25rem 1rem; padding: 0.5rem 0; border-bottom: 1px solid var(--ui-border); }
.errors li > :last-child { color: var(--ui-error); }
.scroll { margin-top: 1.5rem; overflow-x: auto; }
table { width: 100%; font-size: 0.9375rem; }
th { font-size: 0.8125rem; font-weight: 500; text-align: left; color: var(--ui-text-muted); }
th, td { padding: 0.4rem 1rem 0.4rem 0; border-bottom: 1px solid var(--ui-border); white-space: nowrap; }
@media (max-width: 480px) { .errors li { grid-template-columns: 5rem 1fr; } .errors li > :last-child { grid-column: 1 / -1; } }
</style>
