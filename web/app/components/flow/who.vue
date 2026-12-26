<template>
  <section v-if="sure.length || maybe.length" class="who" :aria-label="tr('會送給誰')">
    <h2 class="t-h3">{{ tr("會送給誰") }}</h2>
    <ol v-if="sure.length">
      <li v-for="(s, i) in sure" :key="s.id"><span class="no">{{ i + 1 }}</span><b class="stage">{{ s.name }}</b><span class="people"><PersonChip v-for="p in s.people" :key="p.id" :user="p.id" :name="p.name" :info="plan.people[p.id]" /><span v-if="s.role" class="note">{{ s.role }}</span></span></li>
    </ol>
    <template v-if="maybe.length">
      <p class="note mt-3">{{ sure.length ? tr("接下來要看填的內容或簽核結果，可能是：") : tr("先把內容填完才能確定。第一關可能是：") }}</p>
      <ul>
        <li v-for="s in maybe" :key="s.id"><span class="no">?</span><b class="stage">{{ s.name }}</b><span class="people"><PersonChip v-for="p in s.people" :key="p.id" :user="p.id" :name="p.name" :info="plan.people[p.id]" /><span v-if="s.role" class="note">{{ s.role }}</span></span></li>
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
.who { margin-top: 2rem; padding-top: 1.25rem; border-top: 1px solid var(--ui-border); }
li { display: grid; grid-template-columns: 1.75rem minmax(6rem, 11rem) 1fr; align-items: center; min-height: 2.75rem; border-bottom: 1px solid var(--ui-border); }
.no { color: var(--ui-text-muted); }
.people { display: flex; flex-wrap: wrap; align-items: center; gap: 0.25rem 1rem; }
@media (max-width: 640px) { li { grid-template-columns: 1.75rem 1fr; padding-block: 0.4rem; } .people { grid-column: 2; } }
</style>
