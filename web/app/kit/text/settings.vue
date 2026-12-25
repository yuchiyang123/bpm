<template>
  <div class="set grid gap-3">
    <label class="f"><span>{{ tr("格式") }}</span><select v-model="r.format" class="input input--sm"><option :value="undefined">{{ tr("不限") }}</option><option value="email">Email</option><option value="phone">{{ tr("電話") }}</option><option value="url">{{ tr("網址") }}</option><option value="taxId">{{ tr("統一編號") }}</option><option value="custom">{{ tr("自訂規則") }}</option></select></label>
    <template v-if="r.format === 'custom'">
      <label class="f"><span>{{ tr("正規表示式") }}</span><input v-model="r.pattern" class="input input--sm t-num" placeholder="[A-Z]{2}\d{4}"></label>
      <label class="f"><span>{{ tr("不符合時顯示") }}</span><input v-model="r.patternMessage" class="input input--sm"></label>
    </template>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const r = computed(() => props.c.rules!);
</script>
