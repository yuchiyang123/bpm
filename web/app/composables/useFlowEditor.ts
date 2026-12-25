import type { FlowDraft, FlowSnapshot, Issue, StageMode } from "~/types/bpm";

export type StageSettings = Record<string, { mode: StageMode; roleId?: string | null }>;
type State = FlowDraft & { stages: StageSettings };

/** 一張正在畫的流程：內容、每關誰處理、復原／重做、檢查、儲存。按儲存才會寫進資料庫。 */
export function useFlowEditor(start: FlowDraft, stages: StageSettings, versionId: number | null, revision?: number | null) {
  const session = useSession();
  const copy = <T>(x: T): T => JSON.parse(JSON.stringify(x));
  const state = ref<State>(copy({ ...start, stages }));
  const first = JSON.stringify(state.value);
  const issues = ref<Issue[] | null>(null);
  const saving = ref(false);

  const undoStack = ref<string[]>([]);
  const redoStack = ref<string[]>([]);
  let snapshot = first;
  function flush() {
    const now = JSON.stringify(state.value);
    if (now === snapshot) return;
    undoStack.value = [...undoStack.value.slice(-99), snapshot];
    redoStack.value = [];
    snapshot = now;
  }
  function travel(from: Ref<string[]>, to: Ref<string[]>) {
    flush();
    const target = from.value.at(-1);
    if (!target) return;
    from.value = from.value.slice(0, -1);
    to.value = [...to.value, snapshot];
    snapshot = target;
    state.value = JSON.parse(target);
  }
  const body = () => ({ name: state.value.name, nodes: state.value.nodes, edges: state.value.edges, revision });
  let ticket = 0;
  async function check() {
    const turn = ++ticket;
    try { const r = await session.api<Issue[]>("/flows/check", { method: "POST", body: body() }); if (turn === ticket) issues.value = r; } catch { /* 下次修改再試；儲存時會說明原因 */ }
  }
  const flushSoon = useDebounceFn(flush, 400);
  const checkSoon = useDebounceFn(check, 400);
  watch(state, () => { flushSoon(); checkSoon(); }, { deep: true });
  onMounted(check);

  async function save(): Promise<FlowSnapshot> {
    saving.value = true;
    try { return await session.api<FlowSnapshot>(versionId === null ? "/flows/own" : `/flows/own/${versionId}`, { method: versionId === null ? "POST" : "PUT", body: body() }); }
    finally { saving.value = false; }
  }
  return {
    state, issues, saving, save, flush,
    undo: () => travel(undoStack, redoStack), redo: () => travel(redoStack, undoStack),
    canUndo: computed(() => undoStack.value.length > 0), canRedo: computed(() => redoStack.value.length > 0),
    dirty: computed(() => JSON.stringify(state.value) !== first),
  };
}
