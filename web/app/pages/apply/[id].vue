<template>
  <div class="container-site page">
    <div v-if="form" class="sheet">
      <h1 class="t-h1">{{ form.name }}</h1>
      <p class="t-lead mt-3">{{ form.description }}</p>
      <FormRenderer :schema="form.schema" :values="values" :server-errors="serverErrors" :calc="draftId ? { caseId: draftId } : { formId: form.formId }" class="mt-10" @submit="save(true)" @draft="save(false)" @reset="reset">
        <template #default="{ submit, hasSubmit }">
          <div class="mt-8 flex flex-wrap gap-2">
            <button v-if="!hasSubmit" type="button" class="btn-ink" :disabled="busy" @click="submit">{{ tr("送出申請") }}</button>
            <button v-if="!hasSubmit" type="button" class="btn-ink btn-ink--ghost" :disabled="busy" @click="save(false)">{{ tr("存草稿") }}</button>
            <UiConfirm v-if="draftId" :title="tr('刪除這份草稿？')" :description="tr('刪掉之後不能復原。')" :action="tr('刪除草稿')" @confirm="remove"><button type="button" class="tool">{{ tr("刪除草稿") }}</button></UiConfirm>
          </div>
        </template>
      </FormRenderer>
    </div>
    <p v-else-if="problem" class="t-lead">{{ problem }}</p>
  </div>
</template>

<script setup lang="ts">
// /apply/{表單 id}、/apply/{表單 id}?from={案件}（帶入舊案內容）、/apply/draft?id={草稿}
import type { ApplyForm, CaseDetail, FormValues } from "~/types/bpm";
const session = useSession();
const notice = useNotice();
const route = useRoute();
const form = ref<{ formId: number; name: string; description: string; schema: ApplyForm["schema"] } | null>(null);
const values = ref<FormValues>({});
const serverErrors = ref<Record<string, string>>({});
const draftId = ref<number | null>(null);
const busy = ref(false);
const problem = ref("");
useHead({ title: () => form.value?.name ?? tr("申請") });

const reset = () => (values.value = initialValues(form.value!.schema));
onMounted(async () => {
  try {
    if (route.params.id === "draft") {
      const c = await session.api<CaseDetail>(`/cases/${Number(route.query.id)}`);
      if (c.status !== "draft") return void navigateTo(`/cases/${c.id}`, { replace: true });
      draftId.value = c.id;
      form.value = { formId: c.formId, name: c.formName, description: "", schema: c.schema };
      values.value = initialValues(c.schema, c.data);
    } else {
      form.value = await session.api<ApplyForm>(`/apply/${Number(route.params.id)}`);
      reset();
      if (route.query.from) {
        const old = await session.api<CaseDetail>(`/cases/${Number(route.query.from)}`);
        const types = new Map(inputsOf(old.schema).map((c) => [c.key, c.type])); // 表單改版後換了元件的，值的格式不同，不帶
        // 附件屬於舊案件，不能沿用；其他申請人填的欄位照抄
        const keep = inputsOf(form.value.schema).filter((c) => !["file", "leaverecord"].includes(c.type) && types.get(c.key) === c.type && !isCalculated(c) && filledBy(c, null) && old.data[c.key] != null);
        for (const c of keep) values.value[c.key] = old.data[c.key];
      }
    }
  } catch (e) { problem.value = (e as Error).message; }
});

async function save(submit: boolean) {
  if (busy.value) return;
  busy.value = true;
  try {
    const { id } = draftId.value
      ? await session.api<{ id: number }>(`/cases/${draftId.value}/draft`, { method: "PUT", body: { values: values.value, submit } })
      : await session.api<{ id: number }>("/cases", { method: "POST", body: { formId: form.value!.formId, values: values.value, submit } });
    notice.ok(submit ? tr("已送出申請") : tr("草稿存好了"));
    if (submit) await navigateTo(`/cases/${id}`);
    else { draftId.value = id; window.history.replaceState(window.history.state, "", `/apply/draft?id=${id}`); }
  } catch (e) {
    if (e instanceof ApiError && e.errors) serverErrors.value = e.errors;
    notice.fail(e);
  } finally { busy.value = false; }
}
async function remove() {
  try { await session.api(`/cases/${draftId.value}/draft`, { method: "DELETE" }); notice.ok(tr("草稿刪掉了")); await navigateTo("/"); } catch (e) { notice.fail(e); }
}
</script>

<style scoped>
.sheet { max-width: 52rem; margin-inline: auto; }
</style>
