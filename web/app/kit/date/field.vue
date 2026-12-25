<template>
  <input :id="uid" v-model="text" class="input" :type="c.type" :min="c.rules?.minDate" :max="c.rules?.maxDate" v-bind="aria">
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const text = computed({ get: () => (model.value ?? "") as string, set: (v) => (model.value = v === "" ? null : v) });
</script>
