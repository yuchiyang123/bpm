<template>
  <div class="set grid gap-3">
    <label class="f"><span>{{ tr("提醒這段時間也請假的人") }}</span>
      <select class="input input--sm" :value="p.busyDuring ?? ''" @change="p.busyDuring = val($event) || undefined"><option value="">{{ tr("不提醒") }}</option><option v-for="x in periods" :key="x.id" :value="x.key">{{ x.label }}</option></select>
    </label>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const p = computed(() => props.c.props!);
const val = (e: Event) => (e.target as HTMLInputElement).value;
const designer = inject(designerKey)!;
const periods = computed(() => inputsOf(designer.draft.schema).filter((x) => x.type === "period" || x.type === "daterange"));
</script>
