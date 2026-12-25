<template>
  <div class="set grid gap-3">
    <div class="f"><span>{{ tr("大小") }}</span>
      <div class="seg"><button v-for="l in [2, 3]" :key="l" type="button" class="tool" :aria-pressed="(p.level ?? 2) === l" @click="p.level = l">{{ l === 2 ? tr("大") : tr("小") }}</button></div>
    </div>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const p = computed(() => props.c.props!);
</script>
