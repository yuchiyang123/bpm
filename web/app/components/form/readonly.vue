<template>
  <div>
    <p class="ro-label">{{ c.label }}</p>
    <component :is="view" v-if="view" :c="c" :value="value" />
    <p v-else class="ro-value">{{ displayText(c, value) || "—" }}</p>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
import { readonlyView } from "~/kit/views";
const props = defineProps<{ c: FormComponent; value: unknown }>();
const view = computed(() => readonlyView(props.c.type));
</script>

<style scoped>
.ro-label { font-size: 0.8125rem; color: var(--ui-text-muted); }
.ro-value { white-space: pre-wrap; overflow-wrap: anywhere; color: var(--ui-text-highlighted); }
</style>
