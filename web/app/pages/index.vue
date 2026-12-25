<template>
  <div class="container-site page">
    <h1 class="t-h1">{{ tr("{0}的工作台", session.me?.name) }}<template v-if="lang !== 'en'"> <span class="t-em">Desk</span></template></h1>

    <section class="mt-12">
      <h2 class="t-h2">{{ tr("待辦") }}</h2>
      <p v-if="!session.todos.length" class="note mt-3">{{ session.me?.roles.length ? tr("沒有等你處理的關卡。") : tr("這個身分不負責任何關卡，送出申請後可以切換成其他人來簽核。") }}</p>
      <div v-else class="rows mt-4">
        <NuxtLink v-for="t in session.todos" :key="`${t.caseId}-${t.nodeId}`" :to="`/cases/${t.caseId}`" class="row todo">
          <span class="todo-stage">{{ t.stageName }}</span>
          <span><span class="row-title">{{ t.title }}</span><span class="note block">{{ t.formName }}・{{ t.applicantName }}・<span class="t-num">{{ t.no }}</span></span></span>
          <time class="note" :datetime="t.since">{{ tr("等了 {0}", timeAgo(t.since).replace(tr("前"), "")) }}</time>
        </NuxtLink>
      </div>
    </section>

    <section class="mt-14">
      <h2 class="t-h2">{{ tr("提出申請") }}</h2>
      <p v-if="forms && !forms.length" class="note mt-3">{{ tr("還沒有發布的表單。切換成流程管理員就能設計並發布。") }}</p>
      <ul class="sheets mt-5">
        <li v-for="f in forms" :key="f.id">
          <NuxtLink :to="`/apply/${f.id}`" class="sheet">
            <span class="sheet-lines" aria-hidden="true"><i /><i /><i /></span>
            <span class="t-h3">{{ f.name }}</span>
            <span class="note sheet-desc">{{ f.description }}</span>
            <span class="note">{{ tr("{0}・第 {1} 版", f.flowName, f.number) }}</span>
          </NuxtLink>
        </li>
      </ul>
    </section>

    <section v-if="mine?.items.length" class="mt-14">
      <h2 class="t-h2">{{ tr("我最近的案件") }}</h2>
      <CaseRows :items="mine.items.slice(0, 5)" class="mt-4" />
      <NuxtLink to="/cases" class="link-ink mt-4">{{ tr("看全部案件") }}</NuxtLink>
    </section>
  </div>
</template>

<script setup lang="ts">
import type { ApplyItem, CasePage } from "~/types/bpm";
useHead({ title: tr("工作台") });
const session = useSession();
const notice = useNotice();
const forms = ref<ApplyItem[] | null>(null);
const mine = ref<CasePage | null>(null);
onMounted(async () => {
  try { [forms.value, mine.value] = await Promise.all([session.api<ApplyItem[]>("/apply"), session.api<CasePage>("/cases", { query: { mine: true } })]); }
  catch (e) { notice.fail(e); }
});
</script>

<style scoped>
.todo { grid-template-columns: 9rem 1fr auto; }
.todo-stage { font-weight: 600; color: var(--ui-primary); }
.sheets { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(100%, 17rem), 1fr)); gap: 1.25rem; }
/* 一張紙：滑過去會被拿起來 */
.sheet { display: flex; flex-direction: column; gap: 0.35rem; height: 100%; padding: 1.4rem; border: 1px solid var(--ui-border); border-radius: var(--radius-card); background: var(--ui-bg-elevated); transition: transform var(--duration-spring) var(--ease-spring), box-shadow var(--duration-hover) ease; }
.sheet:active { transform: scale(0.98); }
.sheet-desc { flex: 1; padding-bottom: 0.5rem; }
.sheet-lines { display: grid; gap: 0.4rem; margin-bottom: 1.4rem; }
.sheet-lines i { height: 0.65rem; border: 1px solid var(--ui-border-accented); border-radius: 3px; transform-origin: left; transition: transform var(--duration-spring) var(--ease-spring); }
.sheet-lines i:nth-child(1) { width: 45%; } .sheet-lines i:nth-child(2) { width: 80%; } .sheet-lines i:nth-child(3) { width: 30%; background: var(--ui-text-highlighted); border-color: transparent; }
@media (hover: hover) {
  .sheet:hover { transform: translateY(-4px) rotate(-0.6deg); box-shadow: var(--shadow-card); }
  .sheet:hover .sheet-lines i:nth-child(1) { transform: scaleX(1.5); } .sheet:hover .sheet-lines i:nth-child(2) { transform: scaleX(0.8); } .sheet:hover .sheet-lines i:nth-child(3) { transform: scaleX(1.3); }
}
@media (max-width: 640px) { .todo { grid-template-columns: 1fr auto; } .todo > :nth-child(2) { grid-column: 1 / -1; grid-row: 2; } }
@media (prefers-reduced-motion: reduce) { .sheet, .sheet-lines i { transition: none; } .sheet:hover { transform: none; } }
</style>
