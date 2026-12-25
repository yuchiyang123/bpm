<template>
  <div class="set grid gap-3">
    <div class="f"><span>{{ tr("欄數") }}</span>
      <div class="seg"><button v-for="n in [2, 3, 4]" :key="n" type="button" class="tool" :aria-pressed="c.slots!.length === n" @click="resize(n)">{{ n }}</button></div>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
function resize(n: number) {
  const slots = props.c.slots!;
  // 減少欄數時，被收掉的欄位內容併到最後一欄，不會不見
  while (slots.length > n) { const gone = slots.pop()!; slots.at(-1)!.push(...gone); }
  while (slots.length < n) slots.push([]);
}
</script>
