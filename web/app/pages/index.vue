<template>
  <div class="container-site page">
    <h1 class="t-h1">{{ tr("工作台") }}</h1>

    <section class="mt-6">
      <h2 class="t-h2">{{ tr("待辦") }}</h2>
      <p v-if="!session.todos.length" class="note mt-3">{{ session.me?.roles.length ? tr("沒有等你處理的關卡。") : tr("這個身分不負責任何關卡，送出申請後可以切換成其他人來簽核。") }}</p>
      <div v-else class="rows mt-3">
        <NuxtLink v-for="t in session.todos" :key="`${t.caseId}-${t.nodeId}-${t.kind}`" :to="`/cases/${t.caseId}`" class="row todo">
          <span class="todo-stage">{{ t.kind === "sign" ? tr("加簽：{0}", t.stageName) : t.kind === "revise" ? tr("修改後重送") : t.stageName }}</span>
          <span><span class="row-title">{{ t.title }}</span><span class="note block">{{ t.formName }}・{{ t.applicantName }}・<span class="t-num">{{ t.no }}</span></span></span>
          <time class="note" :datetime="t.since">{{ tr("等了 {0}", timeAgo(t.since).replace(tr("前"), "")) }}</time>
        </NuxtLink>
      </div>
    </section>

    <section class="mt-9">
      <h2 class="t-h2">{{ tr("提出申請") }}</h2>
      <p v-if="forms && !forms.length" class="note mt-3">{{ tr("還沒有發布的表單。切換成流程管理員就能設計並發布。") }}</p>
      <div v-if="forms?.length" class="rows mt-3">
        <NuxtLink v-for="f in forms" :key="f.id" :to="`/apply/${f.id}`" class="row apply">
          <span><span class="row-title">{{ f.name }}</span><span v-if="f.description" class="note block">{{ f.description }}</span></span>
          <span class="link-ink">{{ tr("申請") }}</span>
        </NuxtLink>
      </div>
    </section>

    <section v-if="mine?.items.length" class="mt-9">
      <h2 class="t-h2">{{ tr("我最近的案件") }}</h2>
      <CaseRows :items="mine.items.slice(0, 5)" class="mt-3" />
      <NuxtLink to="/cases" class="link-ink mt-3">{{ tr("看全部案件") }}</NuxtLink>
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
.apply { grid-template-columns: 1fr auto; }
@media (max-width: 640px) { .todo { grid-template-columns: 1fr auto; } .todo > :nth-child(2) { grid-column: 1 / -1; grid-row: 2; } }
</style>
