<template>
  <select :id="uid" v-model="text" class="input" v-bind="aria">
    <option value="">{{ c.placeholder || tr("請選擇") }}</option>
    <option v-for="o in c.options" :key="o.value" :value="o.value">{{ o.label }}</option>
  </select>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const text = computed({ get: () => (model.value ?? "") as string, set: (v) => (model.value = v === "" ? null : v) });
</script>
