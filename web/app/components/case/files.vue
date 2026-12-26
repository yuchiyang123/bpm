<template>
  <details v-if="files.length" open class="att">
    <summary>{{ tr("附件 {0} 個", files.length) }}</summary>
    <ReadFiles :c="{} as FormComponent" :value="files" />
  </details>
</template>

<script setup lang="ts">
import type { FileValue, FormComponent } from "~/types/bpm";
import ReadFiles from "~/kit/file/readonly.vue";
defineProps<{ files: FileValue[] }>();
</script>

<style scoped>
summary { width: fit-content; font-size: 0.875rem; color: var(--ui-text-muted); cursor: pointer; }
.att :deep(ul) { display: grid; gap: 0.15rem; padding: 0.3rem 0 0.2rem; font-size: 0.9375rem; }
</style>
