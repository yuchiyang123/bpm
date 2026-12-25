import type { FlowBinding, FormComponent, FormDetail, FormSchema, Issue } from "~/types/bpm";

export type SlotRef = { parentId: string | null; slot: number };
export type DropTarget = SlotRef & { index: number; side?: "left" | "right"; refId?: string };
type Draft = { name: string; description: string; schema: FormSchema; binding: FlowBinding };

const HISTORY = 100;

/** 一份正在設計的表單：內容、選取、復原／重做、自動儲存、發布前檢查。 */
export function createDesigner(detail: FormDetail, session: ReturnType<typeof useSession>, notice: ReturnType<typeof useNotice>) {
  const draft = ref<Draft>({ name: detail.name, description: detail.description, schema: detail.schema, binding: detail.binding });
  // 屬性面板直接綁 props 和 rules；先補齊，選取元件時才不會被當成修改
  for (const c of flatten(draft.value.schema.components)) { c.props ??= {}; c.rules ??= {}; }
  const flow = shallowRef(detail.flow);
  const analysis = shallowRef(detail.analysis);
  const publishedNumber = ref(detail.publishedNumber);
  const hasUnpublished = ref(detail.hasUnpublished);
  const issues = ref<Issue[] | null>(null);
  const selectedId = ref<string | null>(null);
  const announce = ref("");

  // ── 樹的查找與搬移 ──
  const listOf = (at: SlotRef): FormComponent[] | undefined => (at.parentId ? find(at.parentId)?.slots?.[at.slot] : draft.value.schema.components);
  function locate(id: string, list = draft.value.schema.components, at: SlotRef = { parentId: null, slot: 0 }): (SlotRef & { list: FormComponent[]; index: number }) | null {
    for (const [index, c] of list.entries()) {
      if (c.id === id) return { ...at, list, index };
      for (const [slot, kids] of (c.slots ?? []).entries()) {
        const hit = locate(id, kids, { parentId: c.id, slot });
        if (hit) return hit;
      }
    }
    return null;
  }
  const find = (id: string) => { const at = locate(id); return at ? at.list[at.index]! : null; };
  const selected = computed(() => (selectedId.value ? find(selectedId.value) : null));
  const keys = () => new Set(inputsOf(draft.value.schema).map((c) => c.key));
  const nameOf = (c: FormComponent) => c.label || COMPONENT_NAMES[c.type];

  function place(c: FormComponent, t: DropTarget) {
    const list = listOf(t);
    if (!list) return;
    list.splice(Math.min(t.index, list.length), 0, c);
    // 放在某個元件旁邊：和它同一排的一起平分寬度
    const ref = t.side && t.refId ? list.find((x) => x.id === t.refId) : null;
    if (ref) {
      const row = rowOf(list.filter((x) => x !== c), ref);
      const width = [12, 12, 6, 4, 3][Math.min(row.length + 1, 4)]!;
      for (const x of [...row.slice(0, 3), c]) x.width = width;
    }
  }
  /** 照 12 欄格線排下來，和 ref 落在同一排的元件。 */
  function rowOf(list: FormComponent[], ref: FormComponent) {
    let used = 0;
    let row: FormComponent[] = [];
    for (const x of list) {
      if (used + x.width > 12) { if (row.includes(ref)) return row; row = []; used = 0; }
      row.push(x);
      used += x.width;
    }
    return row;
  }
  function add(c: FormComponent, target?: DropTarget) {
    flush();
    let t = target;
    if (!t) {
      // 沒指定位置：放在選取的元件後面；選到空的容器就放進去
      const s = selected.value;
      const at = s && locate(s.id);
      t = s?.slots && s.slots.every((x) => !x.length) ? { parentId: s.id, slot: 0, index: 0 }
        : at ? { parentId: at.parentId, slot: at.slot, index: at.index + 1 } : { parentId: null, slot: 0, index: draft.value.schema.components.length };
    }
    place(c, t);
    selectedId.value = c.id;
    announce.value = `已加入${nameOf(c)}`;
  }
  function move(id: string, t: DropTarget) {
    const from = locate(id);
    if (!from || (t.parentId && (t.parentId === id || flatten([from.list[from.index]!]).some((x) => x.id === t.parentId)))) return;
    const same = from.parentId === t.parentId && from.slot === t.slot;
    if (same && !t.side && (t.index === from.index || t.index === from.index + 1)) return;
    flush();
    const [c] = from.list.splice(from.index, 1);
    place(c!, { ...t, index: same && t.index > from.index ? t.index - 1 : t.index });
    announce.value = `${nameOf(c!)}已移動`;
  }
  /** 鍵盤移動：到頭了就離開容器，旁邊是容器就走進去。 */
  function nudge(id: string, step: -1 | 1) {
    const at = locate(id);
    if (!at) return;
    const beside = at.list[at.index + step];
    if (beside?.slots) {
      const slot = step > 0 ? 0 : beside.slots.length - 1;
      return move(id, { parentId: beside.id, slot, index: step > 0 ? 0 : beside.slots[slot]!.length });
    }
    if (beside) return move(id, { parentId: at.parentId, slot: at.slot, index: at.index + (step > 0 ? 2 : -1) });
    if (!at.parentId) return;
    const parent = locate(at.parentId)!;
    const box = parent.list[parent.index]!;
    const nextSlot = at.slot + step;
    if (box.slots![nextSlot]) return move(id, { parentId: box.id, slot: nextSlot, index: step > 0 ? 0 : box.slots![nextSlot]!.length });
    move(id, { parentId: parent.parentId, slot: parent.slot, index: parent.index + (step > 0 ? 1 : 0) });
  }
  function duplicate(id: string) {
    const at = locate(id);
    if (!at) return;
    flush();
    const copy = cloneComponent(at.list[at.index]!, keys());
    at.list.splice(at.index + 1, 0, copy);
    selectedId.value = copy.id;
    announce.value = `已複製${nameOf(copy)}`;
  }
  function remove(id: string) {
    const at = locate(id);
    if (!at) return;
    flush();
    const [c] = at.list.splice(at.index, 1);
    const next = at.list[at.index] ?? at.list[at.index - 1];
    selectedId.value = next?.id ?? at.parentId;
    announce.value = `已刪除${nameOf(c!)}`;
  }
  /** 改欄位代號時，用到它的條件、對應、合計一起改。 */
  function renameKey(c: FormComponent, next: string) {
    const old = c.key;
    if (old === next) return;
    const others = inputsOf(draft.value.schema).some((x) => x !== c && x.key === old);
    c.key = next;
    if (others || !old) return; // 代號原本就重複，分不出別人指的是誰
    const { schema, binding } = draft.value;
    if (schema.titleKey === old) schema.titleKey = next;
    for (const k of Object.keys(binding.fieldMap)) if (binding.fieldMap[k] === old) binding.fieldMap[k] = next;
    const fix = (g?: FormComponent["visibleWhen"]) => { g?.leaves?.forEach((l) => { if (l.field === old) l.field = next; }); g?.groups?.forEach(fix); };
    for (const x of flatten(schema.components)) {
      fix(x.visibleWhen);
      if (x.props?.setField === old) x.props.setField = next;
      if (x.props?.sumFrom?.startsWith(`${old}.`)) x.props.sumFrom = next + x.props.sumFrom.slice(old.length);
    }
  }

  // ── 復原／重做：整份快照。連續打字 400ms 內算同一步 ──
  const undoStack = ref<string[]>([]);
  const redoStack = ref<string[]>([]);
  let snapshot = JSON.stringify(draft.value);
  function flush() {
    const now = JSON.stringify(draft.value);
    if (now === snapshot) return;
    undoStack.value = [...undoStack.value.slice(1 - HISTORY), snapshot];
    redoStack.value = [];
    snapshot = now;
  }
  const flushSoon = useDebounceFn(flush, 400);
  function travel(from: Ref<string[]>, to: Ref<string[]>) {
    flush();
    const target = from.value.at(-1);
    if (!target) return;
    from.value = from.value.slice(0, -1);
    to.value = [...to.value, snapshot];
    snapshot = target;
    draft.value = JSON.parse(target);
    if (selectedId.value && !find(selectedId.value)) selectedId.value = null;
  }
  const undo = () => { travel(undoStack, redoStack); announce.value = "已復原"; };
  const redo = () => { travel(redoStack, undoStack); announce.value = "已重做"; };

  // ── 自動儲存：一次只送一個，送的途中又改了就再送一次 ──
  const saveState = ref<"saved" | "dirty" | "saving" | "error">("saved");
  let revision = detail.revision;
  let saved = snapshot;
  let running: Promise<boolean> | null = null;
  let blocked = false;
  async function save(): Promise<boolean> {
    if (running) { await running; return save(); }
    const body = JSON.stringify(draft.value);
    if (body === saved) return !blocked;
    if (blocked) return false;
    saveState.value = "saving";
    running = (async () => {
      try {
        const r = await session.api<{ revision: number }>(`/forms/${detail.id}`, { method: "PUT", body: { ...JSON.parse(body), revision } });
        revision = r.revision;
        saved = body;
        hasUnpublished.value = true;
        saveState.value = JSON.stringify(draft.value) === saved ? "saved" : "dirty";
        return true;
      } catch (e) {
        saveState.value = "error";
        if (e instanceof ApiError && e.status === 409) blocked = true; // 別的視窗改過，不能硬蓋
        notice.fail(e);
        return false;
      }
    })();
    const ok = await running;
    running = null;
    return ok;
  }
  const saveSoon = useDebounceFn(async () => { if (await save()) await check(); }, 900);
  watch(draft, () => {
    if (JSON.stringify(draft.value) !== saved) { saveState.value = "dirty"; saveSoon(); }
    flushSoon();
  }, { deep: true });

  async function check() {
    try { issues.value = await session.api<Issue[]>(`/forms/${detail.id}/check`); } catch { /* 下次存檔再試 */ }
  }
  async function linkFlow(versionId: number, refresh = false) {
    flush();
    if (!(await save())) return;
    const d = await session.api<FormDetail>(`/forms/${detail.id}/flow`, { method: "POST", body: { versionId, refresh, revision } });
    revision = d.revision;
    [flow.value, analysis.value] = [d.flow, d.analysis];
    draft.value.binding = d.binding;
    saved = JSON.stringify(draft.value);
    flush();
    hasUnpublished.value = true;
    saveState.value = "saved";
    await check();
  }
  async function publish() {
    if (!(await save())) return;
    await check();
    const r = await session.api<{ number: number }>(`/forms/${detail.id}/publish`, { method: "POST" });
    publishedNumber.value = r.number;
    hasUnpublished.value = false;
    notice.ok(`第 ${r.number} 版已發布`, "新的申請會用這一版，進行中的案件不受影響。");
  }

  return reactive({
    id: detail.id, draft, flow, analysis, issues, selectedId, selected, announce, publishedNumber, hasUnpublished, saveState,
    canUndo: computed(() => undoStack.value.length > 0), canRedo: computed(() => redoStack.value.length > 0),
    locate, find, keys, nameOf, add, move, nudge, duplicate, remove, renameKey, flush, undo, redo, save, check, linkFlow, publish,
  });
}
export type Designer = ReturnType<typeof createDesigner>;
export const designerKey: InjectionKey<Designer> = Symbol("designer");
