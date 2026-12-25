<template>
  <div class="picks">
    <label v-for="o in c.options" :key="o.value" class="pick"><input v-model="text" type="radio" class="mark" :name="uid" :value="o.value" v-bind="aria"><span>{{ o.label }}</span></label>
    <button v-if="!c.required && model" type="button" class="tool" @click="model = null">{{ tr("清除") }}</button>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const text = computed({ get: () => (model.value ?? "") as string, set: (v) => (model.value = v === "" ? null : v) });
</script>
