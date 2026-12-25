<template>
  <div class="words">
    <div class="words-bar">
      <div class="seg" role="radiogroup" :aria-label="tr('翻成哪種語言')"><button v-for="l in targets" :key="l.id" type="button" role="radio" class="tool" :aria-checked="to === l.id" @click="to = l.id">{{ l.name }}</button></div>
      <label class="ck"><input v-model="missing" type="checkbox">{{ tr("只看還沒翻的（{0}）", blank) }}</label>
    </div>
    <p class="note mt-3">{{ tr("這裡填的翻譯整間公司共用，存了馬上生效，不用重新發布。灰字是內建的翻譯，不填就用它；兩種都沒有就顯示原文。") }}</p>
    <p v-if="problem" class="error-text mt-3" role="alert">{{ problem }}</p>
    <ul class="mt-4">
      <li v-for="r in shown" :key="r.text"><span>{{ r.text }}</span><input class="input input--sm" :lang="to" :value="r.own[to] ?? ''" :placeholder="r.builtIn[to] ?? ''" :aria-label="tr('「{0}」的翻譯', r.text)" maxlength="2000" @change="save(r, $event)"></li>
      <li v-if="rows && !shown.length"><span class="note">{{ tr("這個語言都翻好了。") }}</span></li>
    </ul>
  </div>
</template>

<script setup lang="ts">
// 表單、流程上給人看的字。只改顯示，選項的值和流程條件不會變。
type Row = { text: string; own: Record<string, string>; builtIn: Record<string, string> };
const designer = inject(designerKey)!;
const session = useSession();
const targets = LANGS.filter((l) => l.id !== "zh-TW");
const to = ref<string>(lang === "zh-TW" ? "en" : lang);
const missing = ref(false);
const rows = ref<Row[] | null>(null);
const problem = ref("");
const done = (r: Row) => !!(r.own[to.value] ?? r.builtIn[to.value]);
const blank = computed(() => rows.value?.filter((r) => !done(r)).length ?? 0);
// 正在填的那一列填完不要馬上消失，所以換語言或重新勾選時才重算
const kept = ref(new Set<string>());
watch([missing, to, rows], () => (kept.value = new Set(rows.value?.filter((r) => !missing.value || !done(r)).map((r) => r.text))));
const shown = computed(() => rows.value?.filter((r) => kept.value.has(r.text)) ?? []);
async function save(r: Row, e: Event) {
  const value = (e.target as HTMLInputElement).value.trim();
  const at = to.value;
  try {
    await session.api("/words", { method: "PUT", body: { lang: at, words: { [r.text]: value } } });
    if (value) r.own[at] = value; else delete r.own[at];
    problem.value = "";
  } catch (x) { problem.value = (x as Error).message; }
}
onMounted(async () => {
  await designer.save();
  try { rows.value = await session.api<Row[]>(`/forms/${designer.id}/words`); } catch (x) { problem.value = (x as Error).message; }
});
</script>

<style scoped>
.words { height: 100%; overflow-y: auto; padding: 1.5rem max(var(--gutter), calc(50% - 30rem)) 4rem; }
.words-bar { display: flex; flex-wrap: wrap; align-items: center; gap: 0.75rem 1.5rem; }
li { display: grid; grid-template-columns: 1fr 1fr; align-items: center; gap: 0.25rem 1.5rem; padding: 0.5rem 0; border-bottom: 1px solid var(--ui-border); overflow-wrap: anywhere; }
@media (max-width: 640px) { li { grid-template-columns: 1fr; } }
</style>
