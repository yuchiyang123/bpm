<template>
  <textarea :id="uid" v-model="text" class="input" :rows="c.props?.rows ?? 3" :placeholder="c.placeholder" :maxlength="c.rules?.maxLength" v-bind="aria" />
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const text = computed({ get: () => (model.value ?? "") as string, set: (v) => (model.value = v === "" ? null : v) });
</script>
