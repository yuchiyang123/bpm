<template>
  <span class="status" :data-status="status"><i aria-hidden="true" />{{ STATUS_NAMES[status] }}</span>
</template>

<script setup lang="ts">
import type { CaseStatus } from "~/types/bpm";
defineProps<{ status: CaseStatus }>();
</script>

<style scoped>
.status { display: inline-flex; align-items: center; gap: 0.45rem; font-size: 0.875rem; white-space: nowrap; color: var(--ui-text-toned); }
i { width: 0.5rem; height: 0.5rem; border-radius: 50%; background: var(--ui-text-dimmed); }
[data-status="running"] i { background: var(--ui-primary); }
[data-status="completed"] i { background: var(--ui-success); }
[data-status="stuck"] { color: var(--ui-error); font-weight: 600; }
[data-status="stuck"] i { background: var(--ui-error); }
</style>
