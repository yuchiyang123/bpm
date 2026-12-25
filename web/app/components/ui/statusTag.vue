<template>
  <span class="status" :data-status="status"><i aria-hidden="true" />{{ STATUS_NAMES[status] }}</span>
</template>

<script setup lang="ts">
import type { CaseStatus } from "~/types/bpm";
defineProps<{ status: CaseStatus }>();
</script>

<style scoped>
/* 不只靠顏色：進行中是半滿、結案是實心、卡住是朱紅方塊、草稿和撤回是空心 */
.status { display: inline-flex; align-items: center; gap: 0.45rem; font-size: 0.875rem; white-space: nowrap; color: var(--ui-text-toned); }
i { width: 0.6rem; height: 0.6rem; border: 1.5px solid currentColor; border-radius: 50%; }
[data-status="running"] i { background: linear-gradient(90deg, currentColor 50%, transparent 50%); }
[data-status="completed"] i { background: currentColor; }
[data-status="stuck"] { color: var(--ui-primary); font-weight: 600; }
[data-status="stuck"] i { border-radius: 1px; background: currentColor; }
[data-status="withdrawn"] { color: var(--ui-text-muted); }
[data-status="draft"] i { border-style: dashed; }
</style>
