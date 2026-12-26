<template>
  <div class="hand mt-5">
    <div class="acts">
      <button v-for="a in actions" :key="a.id" type="button" class="btn-ink btn-ink--ghost btn-ink--sm" :aria-pressed="open === a.id" @click="toggle(a.id)">{{ a.name }}</button>
    </div>
    <form v-if="open" class="box" @submit.prevent="send">
      <template v-if="open === 'transfer'">
        <p class="note">{{ tr("轉出去之後，只有對方能處理這一關。") }}</p>
        <div class="f"><span>{{ tr("轉給誰") }}</span><PersonPicker v-model="person" /></div>
      </template>
      <template v-else-if="open === 'ask'">
        <p class="note">{{ tr("對方只給意見。全部回覆之後會回到你這裡，由你決定。") }}</p>
        <div class="f">
          <span>{{ tr("請誰加簽") }}</span>
          <span v-for="p in people" :key="p.id" class="person">{{ p.name }}<button type="button" class="tool" :aria-label="tr('移除{0}', p.name)" @click="people = people.filter((x) => x.id !== p.id)">{{ tr("移除") }}</button></span>
          <PersonPicker :key="people.length" :model-value="null" :placeholder="tr('加一個人')" @update:model-value="add" />
        </div>
      </template>
      <template v-else>
        <label class="f"><span>{{ tr("退回到") }}</span>
          <select v-model="to" class="input input--sm"><option value="">{{ tr("申請人（修改後重新送出）") }}</option><option v-for="t in node.returnTo" :key="t.nodeId" :value="t.nodeId">{{ t.name }}</option></select>
        </label>
        <p class="note">{{ to ? tr("那一關和它後面的都要重新處理。") : tr("申請人改好重新送出後，會從第一關開始走。") }}</p>
      </template>
      <label class="f"><span>{{ open === "ask" ? tr("請他們看什麼") : tr("原因") }}</span><textarea v-model.trim="reason" class="input" rows="2" maxlength="500" required /></label>
      <CaseAttach v-if="open === 'ask'" v-model="files" v-model:busy="uploading" />
      <div class="flex flex-wrap gap-2"><button type="submit" class="btn-ink btn-ink--sm" :disabled="busy || uploading || !ready">{{ actions.find((a) => a.id === open)?.name }}</button><button type="button" class="tool" @click="open = null">{{ tr("取消") }}</button></div>
    </form>
  </div>
</template>

<script setup lang="ts">
// 不直接處理這一關時的三個選擇：轉給別人、加簽、退回。
import type { CaseNode, FileValue } from "~/types/bpm";
import type { RefValue } from "~/kit/define";
type Action = "transfer" | "ask" | "return";
const props = defineProps<{ node: CaseNode; busy: boolean }>();
const emit = defineEmits<{ send: [path: string, done: string, body: unknown] }>();
const pending = computed(() => props.node.signers.some((s) => s.state === "asked"));
const actions = computed(() => ([
  { id: "transfer", name: tr("轉給別人"), on: props.node.canTransfer && !pending.value },
  { id: "ask", name: tr("加簽"), on: props.node.canManage },
  { id: "return", name: tr("退回"), on: props.node.canManage },
] as { id: Action; name: string; on: boolean }[]).filter((a) => a.on));
const open = ref<Action | null>(null);
const person = ref<RefValue | null>(null);
const people = ref<RefValue[]>([]);
const to = ref("");
const reason = ref("");
const files = ref<FileValue[]>([]);
const uploading = ref(false);
const ready = computed(() => !!reason.value && (open.value !== "transfer" || !!person.value) && (open.value !== "ask" || people.value.length > 0));
function toggle(id: Action) { open.value = open.value === id ? null : id; person.value = null; people.value = []; files.value = []; uploading.value = false; to.value = ""; reason.value = ""; }
function add(p?: RefValue | null) { if (p && people.value.every((x) => x.id !== p.id)) people.value = [...people.value, { id: p.id, name: p.name }]; }
function send() {
  if (open.value === "transfer") emit("send", "transfer", tr("轉給{0}了", person.value!.name), { personId: person.value!.id, reason: reason.value });
  else if (open.value === "ask") emit("send", "signers", tr("已經請他們加簽"), { people: people.value.map((p) => p.id), reason: reason.value, files: files.value.map((f) => f.id) });
  else emit("send", "return", tr("已退回"), { to: to.value || null, reason: reason.value });
}
// 送出成功後案件會重新讀取，表單就收起來
watch(() => props.node, (now, before) => { if (now.signers.length !== before.signers.length) open.value = null; });
</script>

<style scoped>
.hand { padding-top: 1.1rem; border-top: 1px solid var(--ui-border); }
.acts { display: flex; flex-wrap: wrap; gap: 0.5rem; }
.acts [aria-pressed="true"] { border-color: var(--ui-primary); color: var(--ui-primary); }
.box { display: grid; gap: 0.75rem; max-width: 32rem; margin-top: 0.5rem; padding-top: 0.5rem; }
.box textarea { height: auto; padding-block: 0.5rem; }
.person { display: flex; align-items: center; color: var(--ui-text-highlighted); }
</style>
