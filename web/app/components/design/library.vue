<template>
  <div class="lib">
    <section v-for="g in componentGroups(session.me?.features)" :key="g.title">
      <h3>{{ g.title }}</h3>
      <ul>
        <li v-for="i in g.items" :key="i.type">
          <button type="button" class="tile" :title="tr('{0}：拖到畫布，或點一下加入', i.name)" @pointerdown="drag.begin($event, { type: i.type }, i.name)" @click="designer.add(createComponent(i.type, designer.keys())); emit('added')">
            <DesignGlyph :type="i.type" /><span>{{ i.name }}</span>
          </button>
        </li>
      </ul>
    </section>
  </div>
</template>

<script setup lang="ts">
const emit = defineEmits<{ added: [] }>();
const designer = inject(designerKey)!;
const session = useSession();
const drag = inject(dragKey)!;
</script>

<style scoped>
.lib { padding: 1rem; }
h3 { margin: 1.1rem 0 0.5rem; font-size: 0.8125rem; font-weight: 550; color: var(--ui-text-muted); }
section:first-child h3 { margin-top: 0; }
.tile { display: flex; align-items: center; gap: 0.75rem; width: 100%; min-height: 2.5rem; padding: 0.25rem 0.5rem; border-radius: var(--ui-radius); font-size: 0.9375rem; color: var(--ui-text); text-align: left; cursor: grab; user-select: none; -webkit-touch-callout: none; }
.tile :deep(.glyph) { flex: none; width: 2rem; height: 1.2rem; color: var(--ui-text-muted); }
@media (hover: hover) { .tile:hover { background: var(--ui-bg-accented); } }
</style>
