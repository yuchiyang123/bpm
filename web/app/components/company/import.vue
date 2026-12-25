<template>
  <div class="grid gap-10">
    <section>
      <div class="seg" role="radiogroup" aria-label="要匯入什麼"><button v-for="k in kinds" :key="k.id" type="button" role="radio" class="tool" :aria-checked="kind === k.id" @click="kind = k.id">{{ k.name }}</button></div>
      <p class="note mt-3 max-w-[44em]">{{ kinds.find((k) => k.id === kind)?.note }}</p>
      <div class="mt-4 flex flex-wrap items-center gap-3">
        <label class="btn-ink btn-ink--sm file">{{ file ? "換一個檔案" : "選擇 Excel 或 CSV" }}<input type="file" accept=".xlsx,.xls,.csv,.txt,.tsv" class="sr-only" @change="choose"></label>
        <button type="button" class="tool" @click="template">下載範本</button>
        <span v-if="file" class="note">{{ file.name }}・{{ formatSize(file.size) }}</span>
      </div>
      <p v-if="problem" class="error-text mt-3" role="alert">{{ problem }}</p>
    </section>

    <template v-if="result">
      <section>
        <h2 class="t-h2">欄位對應</h2>
        <p class="note">{{ result.remembered ? "套用了上次的對應。" : "照欄位名稱先猜好了。" }}第 {{ result.headerRow }} 列當成欄位名稱，共 {{ result.total }} 列資料。</p>
        <div class="map">
          <label v-for="f in result.fields" :key="f.key" class="f"><span>{{ f.name }}{{ f.required ? "（必填）" : "" }}</span>
            <select class="input input--sm" :value="result.mapping.columns[f.key] ?? ''" :disabled="busy" @change="remap(f.key, ($event.target as HTMLSelectElement).value)"><option value="">{{ f.required ? "還沒對應" : "不匯入" }}</option><option v-for="h in result.headers" :key="h" :value="h">{{ h }}</option></select>
          </label>
        </div>
        <fieldset v-if="kind === 'employees' && extra.length" class="mt-4"><legend class="note">檔案裡多的欄位，勾選就保留成自訂欄位，表單可以帶出來用</legend>
          <label v-for="h in extra" :key="h" class="ck mr-5"><input type="checkbox" :checked="result.mapping.custom?.includes(h)" :disabled="busy" @change="keep(h)">{{ h }}</label>
        </fieldset>
      </section>

      <section :class="{ 'is-busy': busy }">
        <h2 class="t-h2">{{ result.errorCount ? `有 ${result.errorCount} 個地方要修` : "檢查通過" }}</h2>
        <template v-if="result.errorCount">
          <p class="note">在原本的檔案改好再選一次。還有錯誤時整批都不會匯入。</p>
          <ul class="errors"><li v-for="(e, i) in result.errors" :key="i"><span class="t-num">{{ e.row ? `第 ${e.row} 列` : "整份" }}</span><span>{{ e.column }}</span><span>{{ e.message }}</span></li></ul>
          <p v-if="result.errorCount > result.errors.length" class="note mt-2">只列出前 {{ result.errors.length }} 個。</p>
        </template>
        <template v-else>
          <p class="note">新增 {{ result.added }} 筆、更新 {{ result.updated }} 筆、沒有變動 {{ result.same }} 筆。{{ kind === "employees" ? "檔案裡空白的格子不會清掉原本的資料。" : "" }}</p>
          <button type="button" class="btn-ink mt-4" :disabled="busy || !(result.added + result.updated)" @click="send(true)">{{ result.added + result.updated ? `匯入 ${result.added + result.updated} 筆` : "沒有要匯入的變動" }}</button>
        </template>
        <div v-if="result.preview.length" class="scroll">
          <table>
            <thead><tr><th>列</th><th>動作</th><th v-for="c in result.previewColumns" :key="c">{{ c }}</th></tr></thead>
            <tbody><tr v-for="r in result.preview" :key="r.row"><td class="t-num">{{ r.row }}</td><td>{{ { add: "新增", update: "更新", same: "不變" }[r.action] }}</td><td v-for="(x, i) in r.cells" :key="i">{{ x }}</td></tr></tbody>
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
  { id: "employees", name: "員工", need: "", note: "用員工編號認人，編號一樣就更新。主管可以填編號或姓名，順序不拘。" },
  { id: "calendar", name: "假日", need: "calendar", note: "可以直接放人事行政總處的「政府行政機關辦公日曆表」CSV。" },
  { id: "roster", name: "班表", need: "calendar", note: "一列是一個人的一天。班別填代號或名稱，休假填「休」。" },
  { id: "grants", name: "假別額度", need: "leave", note: "同一個人、同假別、同期間再匯入一次是更新，不會變成兩倍。沒填日期就是今年整年。" },
];
const kinds = computed(() => ALL.filter((k) => !k.need || session.me?.features.includes(k.need)));
const kind = ref<ImportKind>("employees");
const file = shallowRef<File | null>(null);
const result = ref<ImportResult | null>(null);
const problem = ref("");
const busy = ref(false);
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
    if (!commit) return void (result.value = r);
    notice.ok(`匯入完成：新增 ${r.added} 筆、更新 ${r.updated} 筆`);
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
  const { columns, custom } = result.value!.mapping;
  const next = Object.fromEntries(Object.entries(columns).filter(([k, h]) => k !== key && h !== header));
  if (header) next[key] = header;
  send(false, { columns: next, custom });
}
function keep(h: string) {
  const { columns, custom = [] } = result.value!.mapping;
  send(false, { columns, custom: custom.includes(h) ? custom.filter((x) => x !== h) : [...custom, h] });
}
const template = () => session.download(`/import/${kind.value}/template`, `${ALL.find((k) => k.id === kind.value)!.name}匯入範本.csv`).catch(() => notice.fail(new Error("範本下載失敗")));
</script>

<style scoped>
.file { cursor: pointer; }
.file:focus-within { outline: 2px solid var(--ui-primary); outline-offset: 2px; }
.map { display: grid; grid-template-columns: repeat(auto-fill, minmax(12rem, 1fr)); gap: 0.75rem 1rem; margin-top: 1rem; }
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
