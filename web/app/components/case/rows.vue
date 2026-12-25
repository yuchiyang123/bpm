<template>
  <div class="rows">
    <NuxtLink v-for="c in items" :key="c.id" :to="c.status === 'draft' ? `/apply/draft?id=${c.id}` : `/cases/${c.id}`" class="row case">
      <span class="note t-num">{{ c.no }}</span>
      <span><span class="row-title">{{ c.title }}</span><span class="note block">{{ c.formName }}・{{ c.applicantName }}</span></span>
      <span>
        <UiStatusTag :status="c.status" />
        <span class="note block">{{ c.currentStages.length ? c.currentStages.join(tr("、")) : c.outcome }}</span>
      </span>
      <time class="note" :datetime="c.updatedAt">{{ timeAgo(c.updatedAt) }}</time>
    </NuxtLink>
  </div>
</template>

<script setup lang="ts">
import type { CaseSummary } from "~/types/bpm";
defineProps<{ items: CaseSummary[] }>();
</script>

<style scoped>
.case { grid-template-columns: 6.5rem 1fr minmax(8rem, 14rem) 6rem; }
.case time { text-align: right; }
@media (max-width: 720px) {
  .case { grid-template-columns: 1fr auto; }
  .case > :nth-child(2) { grid-column: 1 / -1; grid-row: 2; }
  .case > :nth-child(3) { grid-column: 1 / -1; grid-row: 3; }
}
</style>
