<template>
  <section v-if="sure.length || maybe.length" :aria-label="tr('會送給誰')">
    <h2 class="t-h2">{{ tr("會送給誰") }}</h2>
    <component :is="g.sure ? 'ol' : 'ul'" v-for="g in groups" :key="String(g.sure)" class="mt-4">
      <li v-if="!g.sure" class="note">{{ tr("接下來可能是：") }}</li>
      <li v-for="(s, i) in g.rows" :key="s.id" class="step">
        <span class="no">{{ g.sure ? i + 1 : "" }}</span>
        <div class="min-w-0">
          <p class="note">{{ s.name }}</p>
          <p class="names"><template v-for="(p, n) in s.people" :key="p.id"><span v-if="n" class="or">{{ tr("或") }}</span><PersonChip plain :user="p.id" :name="p.name" :info="plan.people[p.id]" /></template><template v-if="!s.people.length">{{ s.role }}</template></p>
        </div>
      </li>
    </component>
  </section>
</template>

<script setup lang="ts">
// 只寫關卡和人名；其他資料滑到名字上才看。
import type { RoutePlan } from "~/types/bpm";
const props = defineProps<{ plan: RoutePlan }>();
const rows = (ids: string[]) => ids.filter((id) => props.plan.handlers[id]).map((id) => ({ id, name: props.plan.flow.nodes.find((n) => n.id === id)?.stageName ?? id, ...props.plan.handlers[id]! }));
const sure = computed(() => rows(props.plan.nodes));
const maybe = computed(() => rows(props.plan.next));
const groups = computed(() => [{ sure: true, rows: sure.value }, { sure: false, rows: maybe.value }].filter((g) => g.rows.length));
</script>

<style scoped>
.step { display: grid; grid-template-columns: 1.25rem minmax(0, 1fr); gap: 0.5rem; padding-block: 0.4rem; }
ul .step { grid-template-columns: minmax(0, 1fr); }
ul .no { display: none; }
.no { font-size: 0.875rem; color: var(--ui-text-muted); font-variant-numeric: tabular-nums; }
.names { display: flex; flex-wrap: wrap; align-items: center; gap: 0 0.5rem; font-weight: 600; color: var(--ui-text-highlighted); }
.or { font-size: 0.875rem; font-weight: 400; color: var(--ui-text-muted); }
</style>
