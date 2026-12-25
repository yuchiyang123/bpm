<template>
  <div class="set grid gap-3">
    <div class="pair">
      <label class="f"><span>{{ tr("打開時流程看到") }}</span><input v-model="p.trueValue" class="input input--sm" placeholder="是"></label>
      <label class="f"><span>{{ tr("關閉時流程看到") }}</span><input v-model="p.falseValue" class="input input--sm" placeholder="否"></label>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const p = computed(() => props.c.props!);
</script>
