<template>
  <TransitionGroup tag="div" name="flip" class="slot" :class="{ 'is-empty': !list.length }" :data-slot="slot" :data-parent="parentId ?? ''" :data-hint="parentId ? tr('拖元件進來') : tr('從左邊把元件拖進來，或點一下加入')">
    <div v-for="c in list" :key="c.id" class="item" :class="{ 'is-selected': designer.selectedId === c.id, 'is-container': isContainer(c), 'is-moving': drag.state.id === c.id, 'has-issue': issueIds.has(c.id) }" :style="{ '--w': c.width }" :data-item="c.id" tabindex="0" role="group" :aria-label="tr('{0}：{1}', COMPONENT_NAMES[c.type], designer.nameOf(c))" @pointerdown.stop="grab($event, c)" @click.stop="pick(c, $event)" @focus="designer.selectedId = c.id" @keydown="key($event, c)">
      <div class="tag">
        <button type="button" class="grip" tabindex="-1" :aria-label="tr('拖曳{0}', designer.nameOf(c))" @pointerdown.stop="designer.selectedId = c.id; drag.begin($event, { id: c.id }, designer.nameOf(c), { immediate: true })"><i /><i /><i /><i /><i /><i /></button>
        <span class="tag-name">{{ COMPONENT_NAMES[c.type] }}</span>
        <button type="button" class="tag-do" tabindex="-1" @click.stop="designer.duplicate(c.id)">{{ tr("複製") }}</button>
        <button type="button" class="tag-do" tabindex="-1" @click.stop="designer.remove(c.id)">{{ tr("刪除") }}</button>
      </div>
      <template v-if="c.type === 'section'">
        <p class="t-h3 box-title">{{ c.label || tr("（沒有標題的區塊）") }}<DesignMarks :c="c" /></p>
        <DesignSlot :list="c.slots![0]!" :parent-id="c.id" :slot="0" />
      </template>
      <div v-else-if="c.type === 'columns'" class="cols" :style="{ '--n': c.slots!.length }">
        <DesignSlot v-for="(s, i) in c.slots" :key="i" :list="s" :parent-id="c.id" :slot="i" />
      </div>
      <!-- 畫布上只是樣子，不能真的填 -->
      <div v-else class="face" inert>
        <component :is="fieldView(c.type)" v-if="!isInput(c)" :c="c" />
        <FormField v-else :c="c" :model-value="defaultValue(c)" preview />
        <DesignMarks :c="c" />
      </div>
      <span v-if="designer.selectedId === c.id" class="sizer" aria-hidden="true" @pointerdown.stop.prevent="resize($event, c)" @click.stop />
    </div>
  </TransitionGroup>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
import { fieldView } from "~/kit/views";
defineProps<{ list: FormComponent[]; parentId: string | null; slot: number }>();
const designer = inject(designerKey)!;
const drag = inject(dragKey)!;
const issueIds = computed(() => new Set(designer.issues?.filter((i) => i.target === "form" && i.level === "error").map((i) => i.ref)));

const pick = (c: FormComponent, e: MouseEvent) => {
  designer.selectedId = c.id;
  (e.currentTarget as HTMLElement).focus({ preventScroll: true });
};
const grab = (e: PointerEvent, c: FormComponent) => { if (e.pointerType === "mouse") drag.begin(e, { id: c.id }, designer.nameOf(c)); };

async function key(e: KeyboardEvent, c: FormComponent) {
  if (e.target !== e.currentTarget) return;
  const mod = e.ctrlKey || e.metaKey;
  const order = [...document.querySelectorAll<HTMLElement>("[data-item]")];
  const refocus = async (id: string | null) => { await nextTick(); document.querySelector<HTMLElement>(`[data-item="${id}"]`)?.focus(); };
  if ((e.key === "ArrowDown" || e.key === "ArrowUp") && e.altKey) { designer.nudge(c.id, e.key === "ArrowDown" ? 1 : -1); refocus(c.id); }
  else if (e.key === "ArrowDown" || e.key === "ArrowUp") order[order.indexOf(e.currentTarget as HTMLElement) + (e.key === "ArrowDown" ? 1 : -1)]?.focus();
  else if ((e.key === "ArrowLeft" || e.key === "ArrowRight") && e.altKey) c.width = step(c.width, e.key === "ArrowRight" ? 1 : -1);
  else if (e.key === "Delete" || e.key === "Backspace") { designer.remove(c.id); refocus(designer.selectedId); }
  else if (mod && e.key.toLowerCase() === "d") { designer.duplicate(c.id); refocus(designer.selectedId); }
  else return;
  e.preventDefault();
  e.stopPropagation();
}

const STEPS = [2, 3, 4, 6, 8, 9, 12];
const step = (w: number, by: number) => STEPS[Math.max(0, Math.min(STEPS.length - 1, STEPS.findIndex((s) => s >= w) + by))]!;
/** 拖右邊界改寬度，吸附到格線。 */
function resize(e: PointerEvent, c: FormComponent) {
  const el = (e.currentTarget as HTMLElement).closest<HTMLElement>("[data-item]")!;
  const column = el.parentElement!.clientWidth / 12;
  const left = el.getBoundingClientRect().left;
  const move = (ev: PointerEvent) => {
    const raw = (ev.clientX - left) / column;
    c.width = STEPS.reduce((a, b) => (Math.abs(b - raw) < Math.abs(a - raw) ? b : a));
  };
  const up = () => { window.removeEventListener("pointermove", move); window.removeEventListener("pointerup", up); window.removeEventListener("pointercancel", up); };
  window.addEventListener("pointermove", move);
  window.addEventListener("pointerup", up);
  window.addEventListener("pointercancel", up);
}
</script>

<style scoped>
.slot { position: relative; display: grid; grid-template-columns: repeat(12, minmax(0, 1fr)); align-content: start; gap: 0.6rem; min-height: 4.5rem; padding: 0.5rem; }
.slot.is-empty { border: 1px dashed var(--ui-border-accented); border-radius: 8px; }
.slot.is-empty::after { content: attr(data-hint); grid-column: 1 / -1; align-self: center; justify-self: center; padding: 0.9rem 0; font-size: 0.875rem; color: var(--ui-text-muted); }
.item { position: relative; grid-column: span var(--w); min-width: 0; padding: 0.7rem; border: 1px solid transparent; border-radius: 8px; cursor: grab; }
.item:focus-visible { outline: none; }
.item.is-selected { border-color: var(--ui-text-highlighted); background: var(--ui-bg-elevated); }
.item:focus-visible.is-selected { box-shadow: 0 0 0 1px var(--ui-text-highlighted); }
.item.has-issue { border-color: var(--ui-error); }
.item.is-moving { opacity: 0.35; }
.item.is-container { border-color: var(--ui-border); padding: 0.4rem; }
.item.is-container.is-selected { border-color: var(--ui-text-highlighted); background: transparent; }
.box-title { padding: 0.5rem 0.6rem 0.25rem; }
.cols { display: grid; grid-template-columns: repeat(var(--n), minmax(0, 1fr)); gap: 0.4rem; }
.face { container-type: inline-size; }
.tag { position: absolute; z-index: 5; right: 0.4rem; top: -0.95rem; display: none; align-items: center; height: 1.9rem; border-radius: 6px; background: var(--ui-text-highlighted); color: var(--ui-bg); font-size: 0.8125rem; }
.item.is-selected > .tag { display: flex; }
.tag-name { padding: 0 0.6rem 0 0.1rem; }
.tag-do { height: 100%; padding: 0 0.6rem; border-left: 1px solid color-mix(in srgb, var(--ui-bg) 25%, transparent); cursor: pointer; }
.grip { display: grid; grid-template-columns: repeat(2, 3px); gap: 3px; place-content: center; width: 1.9rem; height: 100%; cursor: grab; touch-action: none; }
.grip i { width: 3px; height: 3px; border-radius: 50%; background: currentColor; }
.sizer { position: absolute; right: -6px; top: 50%; width: 11px; height: 2.25rem; transform: translateY(-50%); border: 1px solid var(--ui-text-highlighted); border-radius: 6px; background: var(--ui-bg-elevated); cursor: ew-resize; touch-action: none; }
@media (hover: hover) { .item:hover:not(.is-selected, .has-issue):not(:has(.item:hover)) { border-color: var(--ui-border-accented); } .tag-do:hover { background: var(--ui-primary); color: #fff; } }
@media (pointer: coarse) { .tag { height: 2.6rem; top: -1.6rem; } .grip { width: 2.75rem; } .tag-do { padding: 0 0.9rem; } }
@container canvas (max-width: 30rem) { .item { grid-column: 1 / -1; } .cols { grid-template-columns: 1fr; } .sizer { display: none; } }
</style>
