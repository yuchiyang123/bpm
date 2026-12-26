<template>
  <div class="cases">
    <div class="rows">
      <div class="row row-head case" aria-hidden="true"><span>{{ tr("案件") }}</span><span>{{ tr("表單") }}</span><span>{{ tr("申請人") }}</span><span>{{ tr("狀態") }}</span><span>{{ tr("關卡") }}</span><span class="when">{{ tr("更新") }}</span></div>
      <NuxtLink v-for="c in items" :key="c.id" :to="c.status === 'draft' ? `/apply/draft?id=${c.id}` : `/cases/${c.id}`" class="row case">
        <span class="title"><span class="row-title">{{ c.title }}</span><span class="note block t-num">{{ c.no }}</span></span>
        <span class="form">{{ c.formName }}</span>
        <span class="who">{{ c.applicantName }}</span>
        <span class="status"><UiStatusTag :status="c.status" /></span>
        <span class="stage">{{ c.currentStages.length ? c.currentStages.join(tr("、")) : c.outcome }}</span>
        <time class="when note" :datetime="c.updatedAt">{{ timeAgo(c.updatedAt) }}</time>
      </NuxtLink>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { CaseSummary } from "~/types/bpm";
defineProps<{ items: CaseSummary[] }>();
</script>

<style scoped>
.cases { container-type: inline-size; }
.case { grid-template-columns: minmax(0, 1fr) 14rem 7rem 5.5rem 9rem 6rem; gap: 0.15rem 1.25rem; font-size: 0.9375rem; }
.row-head.case { font-size: 0.8125rem; }
.when { text-align: right; }
/* 工作台那一欄比較窄，只留四欄；手機再疊成三行 */
@container (max-width: 56rem) {
  .row-head { display: none; }
  .case { grid-template-columns: minmax(0, 1fr) 12rem 5.5rem 5.5rem; }
  .who, .stage { display: none; }
  .form { color: var(--ui-text-muted); }
}
@container (max-width: 36rem) {
  .case { grid-template: "title status" "form stage" "who when" / minmax(0, 1fr) auto; }
  .title { grid-area: title; } .form { grid-area: form; } .who { display: block; grid-area: who; } .status { grid-area: status; justify-self: end; } .stage { display: block; grid-area: stage; text-align: right; } .when { grid-area: when; }
  .form, .who, .stage { font-size: 0.875rem; color: var(--ui-text-muted); }
}
</style>
