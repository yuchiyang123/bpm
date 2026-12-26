<template>
  <div class="container-site page">
    <div class="desk">
      <section class="todo-area">
        <h1 class="t-h1">{{ tr("待辦") }}</h1>
        <p v-if="!session.todos.length" class="sheet note mt-4">{{ session.me?.roles.length ? tr("沒有等你處理的關卡。") : tr("這個身分不負責任何關卡，送出申請後可以切換成其他人來簽核。") }}</p>
        <template v-else>
          <div class="rows mt-4">
            <div class="row row-head todo" aria-hidden="true"><span>{{ tr("案件") }}</span><span>{{ tr("要你做的") }}</span><span class="when">{{ tr("送到的時間") }}</span></div>
            <NuxtLink v-for="t in shown" :key="`${t.caseId}-${t.nodeId}-${t.kind}`" :to="`/cases/${t.caseId}`" class="row todo">
              <span><span class="row-title">{{ t.title }}</span><span class="note block">{{ t.formName }}・{{ t.applicantName }}</span></span>
              <span class="todo-stage">{{ t.kind === "sign" ? tr("加簽：{0}", t.stageName) : t.kind === "revise" ? tr("修改後重送") : t.stageName }}</span>
              <time class="note when" :datetime="t.since">{{ timeAgo(t.since) }}</time>
            </NuxtLink>
          </div>
          <button v-if="session.todos.length > FEW" type="button" class="tool mt-2" @click="all = !all">{{ all ? tr("收起來") : tr("看全部 {0} 件", session.todos.length) }}</button>
        </template>
      </section>

      <section class="apply-area">
        <h2 class="t-h1">{{ tr("提出申請") }}</h2>
        <p v-if="forms && !forms.length" class="sheet note mt-4">{{ tr("還沒有發布的表單。切換成流程管理員就能設計並發布。") }}</p>
        <div v-if="forms?.length" class="rows mt-4">
          <NuxtLink v-for="f in sorted" :key="f.id" :to="`/apply/${f.id}`" class="row apply" :title="f.description"><span class="row-title">{{ f.name }}</span><span class="note">{{ f.category }}</span></NuxtLink>
        </div>
      </section>

      <section v-if="mine?.items.length" class="mine-area">
        <div class="page-head"><h2 class="t-h1">{{ tr("我最近的案件") }}</h2><NuxtLink to="/cases" class="link-ink">{{ tr("看全部案件") }}</NuxtLink></div>
        <CaseRows :items="mine.items.slice(0, 5)" class="mt-3" />
      </section>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { ApplyItem, CasePage } from "~/types/bpm";
useHead({ title: tr("工作台") });
const session = useSession();
const notice = useNotice();
const forms = ref<ApplyItem[] | null>(null);
const mine = ref<CasePage | null>(null);
const FEW = 8;
const all = ref(false);
const shown = computed(() => (all.value ? session.todos : session.todos.slice(0, FEW)));
/** 同一類的排在一起，沒分類的放最後。 */
const sorted = computed(() => {
  const list = forms.value ?? [];
  const kinds = [...new Set(list.map((f) => f.category))].sort((a, b) => Number(!a) - Number(!b));
  return kinds.flatMap((k) => list.filter((f) => f.category === k));
});
onMounted(async () => {
  try { [forms.value, mine.value] = await Promise.all([session.api<ApplyItem[]>("/apply"), session.api<CasePage>("/cases", { query: { mine: true } })]); }
  catch (e) { notice.fail(e); }
});
</script>

<style scoped>
.desk { display: grid; grid-template-columns: minmax(0, 1fr) 20rem; grid-template-rows: auto 1fr; gap: 2.25rem 2rem; align-items: start; }
.apply-area { grid-column: 2; grid-row: 1 / 3; }
.todo { grid-template-columns: minmax(0, 1fr) minmax(7rem, 11rem) 6rem; }
.todo-stage { font-weight: 600; color: var(--ui-primary); }
.when { text-align: right; }
.apply { grid-template-columns: minmax(0, 1fr) auto; min-height: 3rem; }
@media (hover: hover) { .apply:hover .row-title { color: var(--ui-primary); } }
@media (max-width: 960px) { .desk { grid-template: none / minmax(0, 1fr); } .apply-area { grid-area: auto; } }
@media (max-width: 640px) { .todo { grid-template-columns: minmax(0, 1fr) auto; } .todo > :first-child { grid-column: 1 / -1; } }
</style>
