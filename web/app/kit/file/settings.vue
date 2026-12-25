<template>
  <div class="set grid gap-3">
    <div class="pair">
      <label class="f"><span>{{ tr("最多幾個") }}</span><input class="input input--sm" type="number" min="1" max="20" :value="p.maxFiles ?? 5" @change="p.maxFiles = toNumber(val($event)) || 5"></label>
      <label class="f"><span>{{ tr("每個幾 MB") }}</span><input class="input input--sm" type="number" min="1" max="10" :value="p.maxSizeMb ?? 10" @change="p.maxSizeMb = Math.min(10, toNumber(val($event)) || 10)"></label>
    </div>
    <label class="f"><span>{{ tr("可以傳的副檔名，用逗號隔開") }}</span><input class="input input--sm" :value="p.accept?.join(', ')" :placeholder="tr('不限')" @change="p.accept = val($event).split(/[,，\s]+/).map((x) => x.replace('.', '').toLowerCase()).filter(Boolean)"></label>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const p = computed(() => props.c.props!);
const val = (e: Event) => (e.target as HTMLInputElement).value;
</script>
