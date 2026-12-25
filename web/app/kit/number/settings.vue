<template>
  <div class="set grid gap-3">
    <div class="pair">
      <label class="f"><span>{{ tr("小數位數") }}</span><input class="input input--sm" type="number" min="0" max="6" :value="p.decimals ?? ''" @change="p.decimals = toNumber(val($event))"></label>
      <label class="f"><span>{{ tr("單位") }}</span><input v-model="p.unit" class="input input--sm" :placeholder="tr('元、台')"></label>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const p = computed(() => props.c.props!);
const val = (e: Event) => (e.target as HTMLInputElement).value;
</script>
