<template>
  <div class="container-site page">
    <div class="page-head">
      <h1 class="t-h1">{{ tr("表單設計") }}</h1>
      <button class="btn-ink" :disabled="busy" @click="create">{{ tr("新表單") }}</button>
    </div>
    <p v-if="problem" class="t-lead mt-5">{{ problem }}</p>
    <template v-for="g in groups" v-else :key="String(g.off)">
    <h2 v-if="g.off" class="t-h2 mt-9">{{ tr("已停用") }}</h2>
    <div class="rows mt-4">
      <div class="row row-head line" aria-hidden="true"><span>{{ tr("表單") }}</span><span>{{ tr("版本") }}</span><span class="num">{{ tr("申請件數") }}</span><span>{{ tr("最後修改") }}</span><span /></div>
      <div v-for="f in g.forms" :key="f.id" class="row line">
        <NuxtLink :to="`/forms/${f.id}`" class="min-w-0"><span class="row-title">{{ f.name }}</span><span class="note block">{{ f.category ? `${f.category}・` : "" }}{{ f.flowName ?? tr("還沒選流程") }}</span></NuxtLink>
        <span>{{ f.publishedNumber ? tr("第 {0} 版", f.publishedNumber) : tr("未發布") }}<span v-if="f.publishedNumber && f.hasUnpublished" class="note block">{{ tr("有還沒發布的修改") }}</span></span>
        <span class="t-num num">{{ f.caseCount }}</span>
        <span class="note">{{ f.updatedBy }}・{{ timeAgo(f.updatedAt) }}</span>
        <button class="tool" @click="archive(f)">{{ f.archived ? tr("重新啟用") : tr("停用") }}</button>
      </div>
    </div>
    </template>
    <section v-if="flows.length" class="mt-9">
      <h2 class="t-h2">{{ tr("自己畫的流程") }}</h2>
      <p class="note">{{ tr("在表單的「流程」分頁編輯。沒有表單在用的才能刪。") }}</p>
      <div class="rows mt-4">
        <div v-for="f in flows" :key="f.versionId" class="row flow-line">
          <span class="min-w-0"><span class="row-title">{{ f.name }}</span><span class="note block">{{ f.usedBy.length ? tr("用在 {0}", f.usedBy.join(tr("、"))) : tr("沒有表單在用") }}</span></span>
          <span>{{ f.flowVersion }}</span><span class="note">{{ f.updatedBy }}・{{ timeAgo(f.updatedAt) }}</span>
          <UiConfirm :title="tr('刪除「{0}」？', f.name)" :description="tr('刪掉之後不能復原。已經發布的表單和案件不受影響。')" :action="tr('刪除流程')" @confirm="drop(f)"><button type="button" class="tool" :disabled="f.usedBy.length > 0">{{ tr("刪除") }}</button></UiConfirm>
        </div>
      </div>
    </section>
  </div>
</template>

<script setup lang="ts">
import type { FormDetail, FormSummary, OwnFlow } from "~/types/bpm";
useHead({ title: tr("表單設計") });
const session = useSession();
const notice = useNotice();
const list = ref<FormSummary[]>([]);
const groups = computed(() => [false, true].map((off) => ({ off, forms: list.value.filter((f) => f.archived === off) })).filter((g) => g.forms.length));
const problem = ref("");
const busy = ref(false);
const flows = ref<OwnFlow[]>([]);
const load = async () => { try { [list.value, flows.value] = await Promise.all([session.api<FormSummary[]>("/forms"), session.api<OwnFlow[]>("/flows/own")]); } catch (e) { problem.value = (e as Error).message; } };
async function create() {
  busy.value = true;
  try { const f = await session.api<FormDetail>("/forms", { method: "POST", body: { name: tr("未命名表單") } }); await navigateTo(`/forms/${f.id}`); }
  catch (e) { notice.fail(e); } finally { busy.value = false; }
}
async function drop(f: OwnFlow) {
  try { await session.api(`/flows/own/${f.versionId}`, { method: "DELETE" }); notice.ok(tr("流程刪掉了")); await load(); } catch (e) { notice.fail(e); }
}
async function archive(f: FormSummary) {
  try {
    await session.api(`/forms/${f.id}/archive`, { method: "POST", query: { archived: !f.archived } });
    notice.ok(f.archived ? tr("重新啟用了") : tr("已停用，不能再提出新申請"), f.archived ? undefined : tr("進行中的案件不受影響。"));
    await load();
  } catch (e) { notice.fail(e); }
}
onMounted(load);
</script>

<style scoped>
.line { grid-template-columns: minmax(0, 1fr) 9rem 5rem 11rem 5.5rem; }
.flow-line { grid-template-columns: minmax(0, 1fr) 9rem 11rem 5.5rem; }
.row > .tool { justify-self: end; margin-right: -0.6rem; }
.num { text-align: right; }
a:hover .row-title { color: var(--ui-primary); }
@media (max-width: 800px) { .flow-line { grid-template-columns: 1fr auto; } .line { grid-template-columns: 1fr auto; } .line > .num { display: none; } .line > :nth-child(4) { grid-column: 1; } }
</style>
