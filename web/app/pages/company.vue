<template>
  <div class="container-site page">
    <h1 class="t-h1">{{ tr("公司資料") }}</h1>
    <p v-if="problem" class="t-lead mt-5">{{ problem }}</p>
    <template v-else-if="company">
      <div class="tabs mt-3" role="tablist" :aria-label="tr('公司資料分類')">
        <button v-for="t in tabs" :key="t.id" type="button" role="tab" class="tab" :aria-selected="tab === t.id" @click="tab = t.id">{{ t.name }}</button>
      </div>
      <section class="mt-5" role="tabpanel">
        <CompanyEmployees v-if="tab === 'employees'" :company="company" />
        <CompanyRoles v-else-if="tab === 'roles'" />
        <CompanyCalendar v-else-if="tab === 'calendar'" :company="company" @changed="load" />
        <CompanyShifts v-else-if="tab === 'shifts'" :company="company" @changed="load" />
        <CompanyLeaveTypes v-else-if="tab === 'types'" :company="company" @changed="load" />
        <CompanyBalances v-else-if="tab === 'balances'" :company="company" />
        <CompanyImport v-else @changed="load" />
      </section>
    </template>
  </div>
</template>

<script setup lang="ts">
import type { Company } from "~/types/bpm";
useHead({ title: tr("公司資料") });
const session = useSession();
const route = useRoute();
const company = ref<Company | null>(null);
const problem = ref("");
const ALL = [
  { id: "employees", name: tr("員工"), need: "" }, { id: "roles", name: tr("角色"), need: "designer" }, { id: "calendar", name: tr("日曆"), need: "calendar" }, { id: "shifts", name: tr("班別與班表"), need: "calendar" },
  { id: "types", name: tr("假別"), need: "leave" }, { id: "balances", name: tr("額度"), need: "leave" }, { id: "import", name: tr("匯入"), need: "import" },
];
// 沒開通的功能不列出來；角色只有流程管理員能設定
const tabs = computed(() => ALL.filter((t) => !t.need || (t.need === "designer" ? session.me?.isDesigner : session.me?.features.includes(t.need))));
const tab = ref(tabs.value.some((t) => t.id === route.query.tab) ? String(route.query.tab) : "employees");
watch(tabs, (list) => { if (!list.some((t) => t.id === tab.value)) tab.value = "employees"; });
watch(tab, (t) => window.history.replaceState(window.history.state, "", `/company?tab=${t}`));
async function load() {
  try { company.value = await session.api<Company>("/company"); } catch (e) { problem.value = (e as Error).message; }
}
onMounted(load);
</script>
