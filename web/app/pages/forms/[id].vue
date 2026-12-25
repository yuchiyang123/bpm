<template>
  <div class="work">
    <p v-if="problem" class="t-lead p-8">{{ problem }}</p>
    <template v-else-if="designer">
      <div class="bar">
        <input v-model="designer.draft.name" class="name" :aria-label="tr('表單名稱')" maxlength="100">
        <div class="tabs" role="tablist" :aria-label="tr('設計步驟')" @keydown="tabKey">
          <button v-for="t in TABS" :key="t.id" role="tab" class="tool" :aria-selected="tab === t.id" :tabindex="tab === t.id ? 0 : -1" :disabled="t.id === 'try' && !designer.flow" @click="tab = t.id">{{ t.name }}</button>
        </div>
        <div class="acts">
          <span class="note save" role="status">{{ SAVE[designer.saveState] }}</span>
          <button class="tool" :disabled="!designer.canUndo" :title="tr('復原（Ctrl Z）')" @click="designer.undo()">{{ tr("復原") }}</button>
          <button class="tool" :disabled="!designer.canRedo" :title="tr('重做（Ctrl Shift Z）')" @click="designer.redo()">{{ tr("重做") }}</button>
          <UDropdownMenu :items="more" :content="{ align: 'end' }"><button class="tool">{{ tr("更多") }}</button></UDropdownMenu>
          <button class="btn-ink btn-ink--sm" @click="openPublish">{{ tr("發布") }}</button>
        </div>
      </div>

      <div v-if="tab === 'design'" class="desk" :data-panel="panel">
        <aside class="side side--left" :aria-label="tr('元件庫')"><DesignLibrary @added="panel = 'none'" /></aside>
        <div class="canvas" data-canvas-scroll @click="designer.selectedId = null">
          <div class="paper"><DesignSlot :list="designer.draft.schema.components" :parent-id="null" :slot="0" /></div>
        </div>
        <aside class="side side--right" :aria-label="tr('屬性')"><DesignProps /></aside>
        <div class="switch">
          <button class="btn-ink btn-ink--sm" @click="panel = panel === 'library' ? 'none' : 'library'">{{ panel === "library" ? tr("收起") : tr("加元件") }}</button>
          <button class="btn-ink btn-ink--ghost btn-ink--sm switch-props" @click="panel = panel === 'props' ? 'none' : 'props'">{{ panel === "props" ? tr("收起") : designer.selected ? tr("設定「{0}」", designer.nameOf(designer.selected)) : tr("表單設定") }}</button>
        </div>
      </div>
      <DesignFlowLink v-else-if="tab === 'flow'" ref="link" @edit="edit" @go="go" />
      <DesignSimulate v-else-if="tab === 'try'" />
      <DesignWords v-else-if="tab === 'words'" />
      <DesignPreview v-else />

      <!-- 拖曳中：跟著手的標籤、放置位置的線 -->
      <Teleport to="body">
        <template v-if="drag!.state.active">
          <div v-if="drag!.state.box" class="drag-box" :style="box(drag!.state.box)" />
          <div v-if="drag!.state.line" class="drag-line" :style="box(drag!.state.line)" />
          <div class="drag-chip" :style="{ transform: `translate(${drag!.state.x + 12}px, ${drag!.state.y + 10}px) rotate(${drag!.state.tilt}deg)` }">{{ drag!.state.label }}</div>
        </template>
      </Teleport>
      <p class="sr-only" aria-live="polite">{{ designer.announce }}</p>

      <UModal v-model:open="publishing" :title="tr('發布這份表單')" :description="designer.publishedNumber ? tr('目前線上是第 {0} 版。發布後新的申請會用新版，進行中的案件照舊版走完。', designer.publishedNumber) : tr('發布後大家就能在工作台看到並申請。')">
        <template #body><DesignIssues :issues="designer.issues" @go="publishing = false; go($event)" /></template>
        <template #footer>
          <div class="flex w-full justify-end gap-2">
            <button class="btn-ink btn-ink--ghost btn-ink--sm" @click="publishing = false">{{ tr("先不要") }}</button>
            <button class="btn-ink btn-ink--sm" :disabled="busy || !designer.issues || errors > 0" @click="publish">{{ errors ? tr("還有 {0} 個要修", errors) : tr("發布") }}</button>
          </div>
        </template>
      </UModal>
      <input ref="file" type="file" accept=".json,application/json" hidden @change="importFile">
    </template>
  </div>
</template>

<script setup lang="ts">
import type { FormDetail, Issue } from "~/types/bpm";
const session = useSession();
const notice = useNotice();
const route = useRoute();
const scope = getCurrentScope()!;
const designer = shallowRef<Designer | null>(null);
const drag = shallowRef<Drag | null>(null);
const problem = ref("");
const busy = ref(false);
const publishing = ref(false);
const panel = ref<"none" | "library" | "props">("none");
const file = useTemplateRef("file");
const link = useTemplateRef<{ scrollTo: (ref: string) => void }>("link");
useHead({ title: () => designer.value?.draft.name ?? tr("表單設計") });

const TABS = [{ id: "design", name: tr("設計") }, { id: "flow", name: tr("流程") }, { id: "try", name: tr("試跑") }, { id: "preview", name: tr("預覽") }, { id: "words", name: tr("翻譯") }] as const;
type Tab = (typeof TABS)[number]["id"];
const tab = ref<Tab>(TABS.some((t) => t.id === route.query.tab) ? (route.query.tab as Tab) : "design");
watch(tab, (t) => { panel.value = "none"; window.history.replaceState(window.history.state, "", `${route.path}${t === "design" ? "" : `?tab=${t}`}`); });
const SAVE = { saved: tr("已儲存"), dirty: tr("還沒儲存"), saving: tr("儲存中"), error: tr("儲存失敗") };
const errors = computed(() => designer.value?.issues?.filter((i) => i.level === "error").length ?? 0);

// 子元件用 inject 拿；資料要等載入，所以先放代理，內容載入後才會有人讀
provide(designerKey, new Proxy({} as Designer, { get: (_, k) => Reflect.get(designer.value!, k), set: (_, k, v) => Reflect.set(designer.value!, k, v) }));
provide(dragKey, new Proxy({} as Drag, { get: (_, k) => Reflect.get(drag.value!, k) }));

onMounted(async () => {
  try {
    const detail = await session.api<FormDetail>(`/forms/${Number(route.params.id)}`);
    if (!scope.active) return; // 載入途中就離開了
    scope.run(() => { designer.value = createDesigner(detail, session, notice); drag.value = createDrag(designer.value); });
    designer.value!.check();
  } catch (e) { problem.value = (e as Error).message; }
});
onBeforeUnmount(() => designer.value?.save());
useEventListener(window, "beforeunload", (e) => { if (designer.value && designer.value.saveState !== "saved") { designer.value.save(); e.preventDefault(); } });
useEventListener(window, "keydown", (e) => {
  const d = designer.value;
  if (!d || !(e.ctrlKey || e.metaKey) || publishing.value) return;
  const key = e.key.toLowerCase();
  if (key !== "z" && key !== "y") return;
  // 正在打字時讓瀏覽器復原文字
  if ((e.target as HTMLElement).matches?.("input:not([type=checkbox], [type=radio]), textarea")) return;
  e.preventDefault();
  if (key === "y" || e.shiftKey) d.redo(); else d.undo();
});

const box = (b: { x: number; y: number; w: number; h: number }) => ({ transform: `translate(${b.x}px, ${b.y}px)`, width: `${b.w}px`, height: `${b.h}px` });
const tabKey = (e: KeyboardEvent) => {
  if (e.key !== "ArrowLeft" && e.key !== "ArrowRight") return;
  const list = TABS.filter((t) => t.id !== "try" || designer.value?.flow);
  const next = list[(list.findIndex((t) => t.id === tab.value) + (e.key === "ArrowRight" ? 1 : list.length - 1)) % list.length]!;
  tab.value = next.id;
  nextTick(() => document.querySelector<HTMLElement>('[role="tab"][aria-selected="true"]')?.focus());
};
async function edit(id: string) {
  tab.value = "design";
  await nextTick();
  designer.value!.selectedId = id;
  panel.value = "props";
  document.querySelector(`[data-item="${id}"]`)?.scrollIntoView({ block: "center" });
}
async function go(i: Issue) {
  if (i.target === "form") return i.ref ? edit(i.ref) : void (tab.value = "design");
  tab.value = "flow";
  await nextTick();
  if (i.ref) link.value?.scrollTo(i.ref);
}
async function openPublish() {
  publishing.value = true;
  if (await designer.value!.save()) await designer.value!.check();
}
async function publish() {
  busy.value = true;
  try { await designer.value!.publish(); publishing.value = false; } catch (e) { notice.fail(e); } finally { busy.value = false; }
}

const more = computed(() => [[
  { label: tr("匯出 JSON"), onSelect: exportFile },
  { label: tr("匯入 JSON"), onSelect: () => file.value?.click() },
]]);
function exportFile() {
  const d = designer.value!.draft;
  const blob = new Blob([JSON.stringify({ name: d.name, description: d.description, schema: d.schema }, null, 2)], { type: "application/json" });
  const a = Object.assign(document.createElement("a"), { href: URL.createObjectURL(blob), download: `${d.name}.json` });
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 10_000);
}
async function importFile(e: Event) {
  const input = e.target as HTMLInputElement;
  const picked = input.files?.[0];
  input.value = "";
  if (!picked) return;
  try {
    const schema = parseSchema(await picked.text());
    designer.value!.flush();
    designer.value!.draft.schema = schema;
    designer.value!.selectedId = null;
    notice.ok(tr("匯入了 {0} 個元件", flatten(schema.components).length), tr("原本的內容被取代了，可以按復原找回來。"));
  } catch (err) { notice.fail(err instanceof SyntaxError ? new Error(tr("這個檔案不是正確的 JSON。")) : err); }
}
</script>

<style scoped>
.work { display: flex; flex-direction: column; height: calc(100svh - var(--shell-header-h)); min-height: 26rem; }
.bar { display: grid; grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr); align-items: center; gap: 0.75rem; padding: 0.5rem var(--gutter); border-bottom: 1px solid var(--ui-border); }
.name { min-width: 0; height: 2.5rem; padding: 0 0.5rem; margin-left: -0.5rem; border: 1px solid transparent; border-radius: var(--ui-radius); background: transparent; font-size: 1.0625rem; font-weight: 650; color: var(--ui-text-highlighted); text-overflow: ellipsis; }
.name:focus { border-color: var(--ui-border-accented); background: var(--ui-bg-elevated); outline: none; }
.tabs { display: flex; gap: 2px; }
.acts { display: flex; align-items: center; justify-content: flex-end; gap: 0.15rem; }
.save { margin-right: 0.5rem; white-space: nowrap; }
.work > :nth-child(2) { flex: 1; min-height: 0; }
.desk { position: relative; display: grid; grid-template-columns: 15rem minmax(0, 1fr) 20rem; grid-template-rows: minmax(0, 1fr); overflow: clip; }
.side { position: relative; overflow-y: auto; min-height: 0; background: var(--ui-bg); }
.side--left { border-right: 1px solid var(--ui-border); }
.side--right { border-left: 1px solid var(--ui-border); }
.canvas { position: relative; overflow-y: auto; min-height: 0; padding: 1.75rem 1.25rem 6rem; background: var(--ui-bg-muted); }
.paper { container: canvas / inline-size; max-width: 52rem; min-height: 60%; margin-inline: auto; padding: 1rem; border: 1px solid var(--ui-border); border-radius: var(--radius-card); background: var(--ui-bg); }
.switch { display: none; }
@media (hover: hover) { .name:hover { border-color: var(--ui-border); } }
@media (max-width: 1100px) { .bar { grid-template-columns: minmax(0, 1fr) auto; } .tabs { grid-row: 2; grid-column: 1 / -1; justify-content: center; } }
/* 窄螢幕：畫布佔滿，元件庫和屬性從下面升起來，一次只有一個 */
@media (max-width: 900px) {
  .desk { grid-template-columns: minmax(0, 1fr); }
  .side { position: absolute; z-index: 10; inset: auto 0 0; height: 62%; padding-bottom: 4rem; border: 0; border-top: 1px solid var(--ui-border-accented); border-radius: var(--radius-card) var(--radius-card) 0 0; box-shadow: var(--shadow-float); transform: translateY(105%); visibility: hidden; transition: transform 300ms var(--ease-out), visibility 0s 300ms; }
  .desk[data-panel="library"] .side--left, .desk[data-panel="props"] .side--right { transform: none; visibility: visible; transition: transform 300ms var(--ease-out); }
  .switch { position: absolute; z-index: 11; inset: auto 0 0.75rem; display: flex; justify-content: center; gap: 0.5rem; padding-inline: 1rem; pointer-events: none; }
  .switch > * { pointer-events: auto; box-shadow: var(--shadow-float); min-height: 2.75rem; }
  .switch-props { min-width: 0; overflow: hidden; background: var(--ui-bg-elevated); }
  .canvas { padding: 1.25rem 0.6rem 6rem; }
  .paper { padding: 0.5rem; }
  .save { display: none; }
}
@media (max-width: 480px) { .acts .tool { padding: 0 0.4rem; } }
</style>

<style>
.drag-box, .drag-line, .drag-chip { position: fixed; left: 0; top: 0; z-index: 60; pointer-events: none; }
.drag-box { border: 1px dashed var(--ui-border-accented); border-radius: 8px; }
.drag-line { border-radius: 2px; background: var(--ui-primary); transition: transform 160ms var(--ease-out), width 160ms var(--ease-out), height 160ms var(--ease-out); }
.drag-chip { padding: 0.5rem 0.9rem; border: 1px solid var(--ui-text-highlighted); border-radius: 8px; background: var(--ui-bg-elevated); color: var(--ui-text-highlighted); font-size: 0.9375rem; font-weight: 600; box-shadow: var(--shadow-float); }
.is-dragging, .is-dragging * { cursor: grabbing !important; user-select: none !important; }
.is-dragging .side { visibility: hidden !important; }
@media (min-width: 901px) { .is-dragging .side { visibility: visible !important; } }
@media (prefers-reduced-motion: reduce) { .drag-line { transition: none; } }
</style>
