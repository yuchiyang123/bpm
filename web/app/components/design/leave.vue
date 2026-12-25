<template>
  <section v-if="session.me?.features.includes('leave') || leave" data-ref="leave">
    <h2 class="t-h2">{{ tr("請假額度") }}</h2>
    <p class="note">{{ tr("設定之後，送出時會檢查並先保留額度；核准才正式扣掉，駁回或撤回就退還。") }}</p>
    <div class="seg mt-3" role="radiogroup" :aria-label="tr('這張表單的用途')">
      <button v-for="a in ACTIONS" :key="a[0]" type="button" role="radio" class="tool" :aria-checked="(leave?.action ?? '') === a[0]" @click="choose(a[0])">{{ a[1] }}</button>
    </div>
    <div v-if="leave" class="grid2">
      <template v-if="leave.action === 'request'">
        <label class="f"><span>{{ tr("假別") }}</span><select v-model="leave.typeKey" class="input input--sm"><option v-for="c in of('leavetype')" :key="c.id" :value="c.key">{{ c.label }}</option></select></label>
        <label class="f"><span>{{ tr("期間") }}</span><select v-model="leave.periodKey" class="input input--sm"><option v-for="c in of('period', 'daterange')" :key="c.id" :value="c.key">{{ c.label }}</option></select></label>
        <label class="f"><span>{{ tr("證明文件") }}</span><select class="input input--sm" :value="leave.proofKey ?? ''" @change="leave!.proofKey = ($event.target as HTMLSelectElement).value || null"><option value="">{{ tr("不檢查") }}</option><option v-for="c in of('file')" :key="c.id" :value="c.key">{{ c.label }}</option></select></label>
      </template>
      <label v-else class="f"><span>{{ tr("要取消的假") }}</span><select v-model="leave.recordKey" class="input input--sm"><option v-for="c in of('leaverecord')" :key="c.id" :value="c.key">{{ c.label }}</option></select></label>
      <label class="f"><span>{{ tr("走到哪一關算核准") }}</span><select v-model="leave.approvedNodeId" class="input input--sm"><option v-for="n in stages" :key="n.id" :value="n.id">{{ n.stageName }}</option></select></label>
    </div>
  </section>
</template>

<script setup lang="ts">
const designer = inject(designerKey)!;
const session = useSession();
const ACTIONS = [["", tr("和請假無關")], ["request", tr("請假單")], ["cancel", tr("銷假單")]] as const;
const leave = computed(() => designer.draft.binding.leave);
const of = (...types: string[]) => inputsOf(designer.draft.schema).filter((c) => types.includes(c.type) && filledBy(c, null));
const stages = computed(() => designer.flow?.nodes.filter((n) => n.type === 1) ?? []);
function choose(action: "" | "request" | "cancel") {
  const first = (...types: string[]) => of(...types)[0]?.key ?? null;
  designer.draft.binding.leave = !action ? null
    : action === "request" ? { action, typeKey: first("leavetype"), periodKey: first("period", "daterange"), proofKey: first("file"), approvedNodeId: null }
      : { action, recordKey: first("leaverecord"), approvedNodeId: null };
}
</script>

<style scoped>
.grid2 { display: grid; grid-template-columns: repeat(auto-fill, minmax(13rem, 1fr)); gap: 0.75rem 1rem; margin-top: 1rem; }
</style>
