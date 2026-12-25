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
ul { display: grid; grid-template-columns: repeat(auto-fill, minmax(5.75rem, 1fr)); gap: 0.4rem; }
.tile { display: flex; flex-direction: column; align-items: center; gap: 0.35rem; width: 100%; padding: 0.7rem 0.25rem 0.5rem; border: 1px solid var(--ui-border); border-radius: 8px; background: var(--ui-bg-elevated); font-size: 0.8125rem; color: var(--ui-text-toned); cursor: grab; user-select: none; -webkit-touch-callout: none; transition: transform var(--duration-spring) var(--ease-spring), border-color var(--duration-micro) ease, box-shadow var(--duration-hover) ease; }
.tile:active { transform: scale(0.95); }
@media (hover: hover) {
  .tile:hover { transform: translateY(-2px) rotate(-1deg); border-color: var(--ui-text-highlighted); color: var(--ui-text-highlighted); box-shadow: var(--shadow-card); }
  .tile:hover :deep(.hot) { stroke: var(--ui-primary); }
}
@media (prefers-reduced-motion: reduce) { .tile { transition: none; } .tile:hover { transform: none; } }
</style>
