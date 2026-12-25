<template>
  <div class="num-box">
    <input :id="uid" class="input t-num" type="text" inputmode="decimal" autocomplete="off" :placeholder="c.placeholder" :value="typing ?? (c.type === 'currency' ? formatNumber(model) : (model ?? ''))" v-bind="aria" @focus="typing = model == null ? '' : String(model)" @input="type" @blur="typing = null">
    <span v-if="c.props?.unit" class="num-unit">{{ c.props.unit }}</span>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
defineProps<{ c: FormComponent; uid: string; aria: Record<string, unknown> }>();
const model = defineModel<unknown>();
const typing = ref<string | null>(null);
function type(e: Event) {
  const s = (e.target as HTMLInputElement).value;
  typing.value = s;
  const n = Number(s.replace(/,/g, ""));
  // 打到一半的「-」「1.」先不動；看不懂的字原樣留著讓檢查指出來
  model.value = s.trim() === "" ? null : Number.isFinite(n) ? n : s;
}
</script>

<style scoped>
.num-box { position: relative; }
.num-unit { position: absolute; right: 0.75rem; top: 50%; transform: translateY(-50%); font-size: 0.875rem; color: var(--ui-text-muted); pointer-events: none; }
</style>
