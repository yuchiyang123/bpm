<template>
  <PersonPicker :id="uid" v-model="person" :placeholder="c.placeholder" v-bind="aria" />
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
import type { RefValue } from "../define";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const person = computed({ get: () => (model.value ?? null) as RefValue | null, set: (v) => (model.value = v) });
</script>
