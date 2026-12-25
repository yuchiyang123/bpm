import type { ComponentType } from "~/types/bpm";
import type { Designer, DropTarget } from "./useDesigner";

type Payload = { type: ComponentType } | { id: string };
type Line = { x: number; y: number; w: number; h: number };

/**
 * 拖曳元件。用 pointer 事件自己做，滑鼠、觸控、筆都一樣：
 * 滑鼠移動 5px 開始；手指在元件庫要按住 0.2 秒（不然是捲動），在把手上直接開始。
 */
export function createDrag(designer: Designer) {
  const state = reactive({
    active: false, label: "", x: 0, y: 0, tilt: 0, id: null as string | null,
    target: null as DropTarget | null, line: null as Line | null, box: null as Line | null,
  });
  let stop: (() => void) | null = null;

  function begin(e: PointerEvent, payload: Payload, label: string, options: { immediate?: boolean } = {}) {
    if (e.button !== 0 || stop) return;
    const touch = e.pointerType !== "mouse" && !options.immediate;
    const start = { x: e.clientX, y: e.clientY };
    let hold: ReturnType<typeof setTimeout> | undefined;
    let frame = 0;

    const activate = () => {
      Object.assign(state, { active: true, label, x: start.x, y: start.y, tilt: 0, id: "id" in payload ? payload.id : null });
      document.documentElement.classList.add("is-dragging");
      autoscroll();
    };
    const move = (ev: PointerEvent) => {
      if (ev.pointerId !== e.pointerId) return;
      const far = Math.hypot(ev.clientX - start.x, ev.clientY - start.y);
      if (!state.active) {
        if (touch) { if (far > 8) end(); return; }
        if (far < 5) return;
        activate();
      }
      state.tilt = Math.max(-8, Math.min(8, state.tilt * 0.7 + (ev.clientX - state.x) * 0.5));
      state.x = ev.clientX;
      state.y = ev.clientY;
      aim();
    };
    const up = (ev: PointerEvent) => {
      if (ev.pointerId !== e.pointerId) return;
      const t = state.target;
      const was = state.active;
      end();
      if (!was) return;
      window.addEventListener("click", swallow, { capture: true, once: true });
      setTimeout(() => window.removeEventListener("click", swallow, true), 0);
      if (!t) return;
      if ("id" in payload) designer.move(payload.id, t);
      else designer.add(createComponent(payload.type, designer.keys()), t);
    };
    const swallow = (ev: Event) => { ev.stopPropagation(); ev.preventDefault(); };
    const key = (ev: KeyboardEvent) => { if (ev.key === "Escape") { ev.stopPropagation(); end(); } };
    const block = (ev: TouchEvent) => { if (state.active) ev.preventDefault(); };
    const cancel = (ev: PointerEvent) => { if (ev.pointerId === e.pointerId) end(); };
    const autoscroll = () => {
      const box = document.querySelector<HTMLElement>("[data-canvas-scroll]");
      if (box && state.active) {
        const r = box.getBoundingClientRect();
        const inside = state.x > r.left && state.x < r.right;
        const pull = inside ? (state.y < r.top + 60 ? state.y - r.top - 60 : state.y > r.bottom - 60 ? state.y - r.bottom + 60 : 0) : 0;
        if (pull) { box.scrollTop += Math.max(-14, Math.min(14, pull / 4)); aim(); }
      }
      frame = requestAnimationFrame(autoscroll);
    };
    function end() {
      clearTimeout(hold);
      cancelAnimationFrame(frame);
      window.removeEventListener("pointermove", move);
      window.removeEventListener("pointerup", up);
      window.removeEventListener("pointercancel", cancel);
      window.removeEventListener("keydown", key, true);
      window.removeEventListener("touchmove", block);
      document.documentElement.classList.remove("is-dragging");
      Object.assign(state, { active: false, id: null, target: null, line: null, box: null });
      stop = null;
    }
    stop = end;
    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", up);
    window.addEventListener("pointercancel", cancel);
    window.addEventListener("keydown", key, true);
    window.addEventListener("touchmove", block, { passive: false });
    if (touch) hold = setTimeout(() => { activate(); navigator.vibrate?.(8); }, 200);
  }

  /** 從游標位置算出會放到哪裡，以及提示線畫在哪。 */
  function aim() {
    const { x, y } = state;
    const slotEl = document.elementsFromPoint(x, y).map((el) => el.closest<HTMLElement>("[data-slot]")).find((el) => el && !el.closest(`[data-item="${state.id}"]`));
    // 放在畫布的空白處：加到最後面
    const canvas = slotEl ? null : document.elementFromPoint(x, y)?.closest("[data-canvas-scroll]");
    const root = canvas?.querySelector<HTMLElement>('[data-slot][data-parent=""]');
    if (root) {
      const r = root.getBoundingClientRect();
      const count = root.querySelectorAll(":scope > [data-item]").length;
      return void Object.assign(state, { target: { parentId: null, slot: 0, index: y < r.top ? 0 : count }, line: { x: r.left + 8, y: y < r.top ? r.top : r.bottom - 5, w: r.width - 16, h: 3 }, box: { x: r.left, y: r.top, w: r.width, h: r.height } });
    }
    if (!slotEl) return void Object.assign(state, { target: null, line: null, box: null });
    const at = { parentId: slotEl.dataset.parent || null, slot: Number(slotEl.dataset.slot) };
    const slotBox = slotEl.getBoundingClientRect();
    state.box = { x: slotBox.left, y: slotBox.top, w: slotBox.width, h: slotBox.height };

    const items = [...slotEl.querySelectorAll<HTMLElement>(":scope > [data-item]")].map((el, index) => ({ id: el.dataset.item!, index, box: el.classList.contains("is-container"), r: el.getBoundingClientRect() }));
    if (!items.length) return void Object.assign(state, { target: { ...at, index: 0 }, line: null });

    const distance = (r: DOMRect) => Math.hypot(Math.max(r.left - x, 0, x - r.right), Math.max(r.top - y, 0, y - r.bottom) * 3);
    const near = items.reduce((a, b) => (distance(b.r) < distance(a.r) ? b : a));
    const { r } = near;
    const inside = distance(r) === 0;
    const rowMates = items.filter((i) => i.r.top < r.bottom - 4 && i.r.bottom > r.top + 4).length;
    const relX = (x - r.left) / r.width;

    // 游標在左右四分之一：放到旁邊並平分寬度；已經同排的左右移動只換順序
    const beside = !near.box && near.id !== state.id && slotBox.width > 420 && (inside ? relX < 0.25 || relX > 0.75 : y > r.top && y < r.bottom);
    if (beside) {
      const right = relX > 0.5;
      const mates = rowMates > 1 && items.some((i) => i.id === state.id && Math.abs(i.r.top - r.top) < 4);
      state.target = { ...at, index: near.index + (right ? 1 : 0), ...(inside && !mates && rowMates < 4 ? { side: right ? "right" : "left", refId: near.id } as const : {}) };
      state.line = { x: right ? r.right + 6 : r.left - 9, y: r.top, w: 3, h: r.height };
      return;
    }
    const after = y > r.top + r.height / 2;
    state.target = { ...at, index: near.index + (after ? 1 : 0) };
    state.line = { x: slotBox.left + 8, y: after ? r.bottom + 5 : r.top - 8, w: slotBox.width - 16, h: 3 };
  }

  onScopeDispose(() => stop?.());
  return { state, begin };
}
export type Drag = ReturnType<typeof createDrag>;
export const dragKey: InjectionKey<Drag> = Symbol("drag");
