<template>
  <div>
    <select :id="uid" class="input" :value="now?.id ?? ''" v-bind="aria" @change="pick">
      <option value="">{{ c.placeholder || tr("請選擇") }}</option>
      <option v-if="now && !types.some((t) => t.id === now!.id)" :value="now.id" disabled>{{ now.name }}</option>
      <option v-for="t in types" :key="t.id" :value="t.id">{{ t.name }}{{ t.leftDays == null ? "" : tr("（剩 {0} 天）", formatNumber(t.leftDays)) }}{{ t.needsProof ? tr("・要附證明") : "" }}</option>
    </select>
    <p v-if="problem" class="note">{{ problem }}</p>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
import type { RefValue } from "../define";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const { types, problem } = useMyLeave();
const now = computed(() => model.value as RefValue | null);
const pick = (e: Event) => { const t = types.value.find((x) => x.id === (e.target as HTMLSelectElement).value); model.value = t ? { id: t.id, name: t.name } : null; };
</script>
