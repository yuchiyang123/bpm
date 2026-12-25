<template>
  <span v-if="marks.length" class="marks"><span v-for="m in marks" :key="m">{{ m }}</span></span>
</template>

<script setup lang="ts">
// 畫布上的小註記：由哪一關填、有沒有顯示條件
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const designer = inject(designerKey)!;
const marks = computed(() => {
  const stages = props.c.stages?.map((id) => designer.flow?.nodes.find((n) => n.id === id)?.stageName ?? tr("已不存在的關卡")) ?? [];
  return [
    ...(stages.length ? [tr("{0}{1}填寫", stages[0], stages.length > 1 ? tr("等 {0} 關", stages.length) : "")] : []),
    ...(props.c.visibleWhen ? [tr("{0} 時顯示", describeCondition(props.c.visibleWhen))] : []),
  ];
});
</script>

<style scoped>
.marks { display: flex; flex-wrap: wrap; gap: 0.15rem 0.9rem; margin-top: 0.4rem; font-size: 0.8125rem; font-weight: 400; line-height: 1.5; color: var(--ui-text-muted); }
.marks span::before { content: "↳ "; color: var(--ui-primary); }
</style>
