<template>
  <span class="status" :data-status="status">{{ STATUS_NAMES[status] }}</span>
</template>

<script setup lang="ts">
import type { CaseStatus } from "~/types/bpm";
defineProps<{ status: CaseStatus }>();
</script>

<style scoped>
.status { --c: var(--ui-text-toned); display: inline-flex; align-items: center; min-height: 1.5rem; padding: 0 0.55rem; border-radius: 0.25rem; background: color-mix(in oklab, var(--c) 11%, transparent); color: var(--c); font-size: 0.8125rem; font-weight: 600; white-space: nowrap; }
[data-status="running"] { --c: var(--ui-primary); }
[data-status="completed"] { --c: var(--ui-success); }
[data-status="returned"] { --c: var(--ui-warning); }
[data-status="stuck"] { --c: var(--ui-error); }
</style>
