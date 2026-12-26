<template>
  <section v-if="sure.length || maybe.length" class="who" :aria-label="tr('會送給誰')">
    <h2 class="t-h2">{{ tr("會送給誰") }}</h2>
    <ol v-if="sure.length" class="mt-4">
      <li v-for="(s, i) in sure" :key="s.id"><span class="no">{{ i + 1 }}</span><div class="min-w-0"><p class="stage">{{ s.name }}<span v-if="s.role" class="note">{{ s.role }}</span></p><PersonChip v-for="p in s.people" :key="p.id" :user="p.id" :name="p.name" :info="plan.people[p.id]" /></div></li>
    </ol>
    <template v-if="maybe.length">
      <p class="note mt-3">{{ sure.length ? tr("接下來要看填的內容或簽核結果，可能是：") : tr("先把內容填完才能確定。第一關可能是：") }}</p>
      <ul class="mt-3">
        <li v-for="s in maybe" :key="s.id"><span class="no">?</span><div class="min-w-0"><p class="stage">{{ s.name }}<span v-if="s.role" class="note">{{ s.role }}</span></p><PersonChip v-for="p in s.people" :key="p.id" :user="p.id" :name="p.name" :info="plan.people[p.id]" /></div></li>
      </ul>
    </template>
    <p v-if="sure.length && !maybe.length" class="note mt-2">{{ tr("每一關都當作核准。同一關有好幾個人時，其中一位處理就好。") }}</p>
  </section>
</template>

<script setup lang="ts">
import type { RoutePlan } from "~/types/bpm";
const props = defineProps<{ plan: RoutePlan }>();
const rows = (ids: string[]) => ids.filter((id) => props.plan.handlers[id]).map((id) => ({ id, name: props.plan.flow.nodes.find((n) => n.id === id)?.stageName ?? id, ...props.plan.handlers[id]! }));
const sure = computed(() => rows(props.plan.nodes));
const maybe = computed(() => rows(props.plan.next));
</script>

<style scoped>
/* 一關一格，由上往下就是送的順序 */
li { position: relative; display: grid; grid-template-columns: 1.6rem minmax(0, 1fr); gap: 0.75rem; padding-bottom: 1.1rem; }
ol li:not(:last-child)::before { content: ""; position: absolute; left: calc(0.8rem - 0.5px); top: 1.8rem; bottom: 0.2rem; width: 1px; background: var(--ui-border-accented); }
.no { display: grid; place-items: center; width: 1.6rem; height: 1.6rem; border-radius: 50%; background: var(--ui-bg-accented); font-size: 0.8125rem; font-weight: 600; color: var(--ui-text-toned); }
.stage { display: flex; flex-wrap: wrap; align-items: baseline; gap: 0 0.6rem; font-weight: 600; color: var(--ui-text-highlighted); }
.stage .note { font-weight: 400; }
</style>
