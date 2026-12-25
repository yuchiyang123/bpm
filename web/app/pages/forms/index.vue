<template>
  <div class="container-site page">
    <div class="flex flex-wrap items-end justify-between gap-4">
      <h1 class="t-h1">表單設計 <span class="t-em">Forms</span></h1>
      <button class="btn-ink" :disabled="busy" @click="create">新表單</button>
    </div>
    <p v-if="problem" class="t-lead mt-8">{{ problem }}</p>
    <div v-else class="rows mt-10">
      <div v-for="f in list" :key="f.id" class="row line">
        <NuxtLink :to="`/forms/${f.id}`" class="min-w-0"><span class="row-title link-ink">{{ f.name }}</span><span class="note block">{{ f.category ? `${f.category}・` : "" }}{{ f.flowName ?? "還沒選流程" }}</span></NuxtLink>
        <span>{{ f.archived ? "已停用" : f.publishedNumber ? `第 ${f.publishedNumber} 版` : "未發布" }}<span v-if="f.publishedNumber && f.hasUnpublished" class="note block">有還沒發布的修改</span></span>
        <span class="note">{{ f.caseCount }} 件申請</span>
        <span class="note">{{ f.updatedBy }}・{{ timeAgo(f.updatedAt) }}</span>
        <button class="tool" @click="archive(f)">{{ f.archived ? "重新啟用" : "停用" }}</button>
      </div>
    </div>
    <section v-if="flows.length" class="mt-14">
      <h2 class="t-h2">自己畫的流程</h2>
      <p class="note">在表單的「流程」分頁編輯。沒有表單在用的才能刪。</p>
      <div class="rows mt-4">
        <div v-for="f in flows" :key="f.versionId" class="row flow-line">
          <span class="min-w-0"><span class="row-title">{{ f.name }}</span><span class="note block">{{ f.usedBy.length ? `用在 ${f.usedBy.join("、")}` : "沒有表單在用" }}</span></span>
          <span>{{ f.flowVersion }}</span><span class="note">{{ f.updatedBy }}・{{ timeAgo(f.updatedAt) }}</span>
          <UiConfirm :title="`刪除「${f.name}」？`" description="刪掉之後不能復原。已經發布的表單和案件不受影響。" action="刪除流程" @confirm="drop(f)"><button type="button" class="tool" :disabled="f.usedBy.length > 0">刪除</button></UiConfirm>
        </div>
      </div>
    </section>
  </div>
</template>

<script setup lang="ts">
import type { FormDetail, FormSummary, OwnFlow } from "~/types/bpm";
useHead({ title: "表單設計" });
const session = useSession();
const notice = useNotice();
const list = ref<FormSummary[]>([]);
const problem = ref("");
const busy = ref(false);
const flows = ref<OwnFlow[]>([]);
const load = async () => { try { [list.value, flows.value] = await Promise.all([session.api<FormSummary[]>("/forms"), session.api<OwnFlow[]>("/flows/own")]); } catch (e) { problem.value = (e as Error).message; } };
async function create() {
  busy.value = true;
  try { const f = await session.api<FormDetail>("/forms", { method: "POST", body: { name: "未命名表單" } }); await navigateTo(`/forms/${f.id}`); }
  catch (e) { notice.fail(e); } finally { busy.value = false; }
}
async function drop(f: OwnFlow) {
  try { await session.api(`/flows/own/${f.versionId}`, { method: "DELETE" }); notice.ok("流程刪掉了"); await load(); } catch (e) { notice.fail(e); }
}
async function archive(f: FormSummary) {
  try {
    await session.api(`/forms/${f.id}/archive`, { method: "POST", query: { archived: !f.archived } });
    notice.ok(f.archived ? "重新啟用了" : "已停用，不能再提出新申請", f.archived ? undefined : "進行中的案件不受影響。");
    await load();
  } catch (e) { notice.fail(e); }
}
onMounted(load);
</script>

<style scoped>
.line { grid-template-columns: 1fr 9rem 6rem 11rem auto; }
.flow-line { grid-template-columns: 1fr 9rem 11rem auto; }
@media (max-width: 800px) { .flow-line { grid-template-columns: 1fr auto; } .line { grid-template-columns: 1fr auto; } }
</style>
