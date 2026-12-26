<template>
  <BaseEdge :id="id" :path="path" :marker-end="markerEnd" :interaction-width="18" />
  <EdgeText v-if="data.label" :x="middle.x" :y="middle.y" :label="data.label" :label-bg-padding="[6, 3]" :label-bg-border-radius="4" />
</template>

<script setup lang="ts">
// 照排版算好的轉折點畫線，不看關卡的接點在哪。
import { BaseEdge, EdgeText } from "@vue-flow/core";
import { lineMiddle, linePath, type Point } from "~/utils/flowLayout";
const props = defineProps<{ id: string; markerEnd?: string; data: { points: Point[]; label?: string } }>();
const path = computed(() => linePath(props.data.points));
const middle = computed(() => lineMiddle(props.data.points));
</script>
