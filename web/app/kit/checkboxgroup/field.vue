<template>
  <div class="picks">
    <label v-for="o in c.options" :key="o.value" class="pick"><input v-model="list" type="checkbox" class="mark" :value="o.value" v-bind="aria"><span>{{ o.label }}</span></label>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const list = computed<string[]>({ get: () => (Array.isArray(model.value) ? model.value : []), set: (v) => (model.value = v) });
</script>
