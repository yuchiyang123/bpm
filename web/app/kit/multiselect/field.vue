<template>
  <div class="many"><USelectMenu :id="uid" v-model="list" multiple :items="c.options ?? []" value-key="value" :placeholder="c.placeholder || tr('可以選多個')" :search-input="{ placeholder: tr('搜尋選項') }" size="xl" class="w-full menu" v-bind="aria">
    <template #empty>{{ tr("沒有符合的選項") }}</template>
  </USelectMenu></div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const list = computed<string[]>({ get: () => (Array.isArray(model.value) ? model.value : []), set: (v) => (model.value = v) });
</script>

<style scoped>
.many :deep(.menu) { min-height: 2.75rem; background: var(--ui-bg-elevated); }
</style>
