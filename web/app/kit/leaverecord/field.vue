<template>
  <div>
    <select :id="uid" class="input" :value="now?.id ?? ''" v-bind="aria" @change="pick">
      <option value="">{{ c.placeholder || tr("請選擇") }}</option>
      <option v-if="now && !records.some((r) => r.id === now!.id)" :value="now.id" disabled>{{ now.name }}</option>
      <option v-for="r in records" :key="r.id" :value="r.id">{{ r.name }}</option>
    </select>
    <p v-if="problem || (ready && !records.length)" class="note">{{ problem || tr("目前沒有可以取消的假。核准之後才會出現在這裡。") }}</p>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
import type { RefValue } from "../define";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const { records, problem, ready } = useMyLeave();
const now = computed(() => model.value as RefValue | null);
const pick = (e: Event) => (model.value = records.value.find((x) => x.id === (e.target as HTMLSelectElement).value) ?? null);
</script>
