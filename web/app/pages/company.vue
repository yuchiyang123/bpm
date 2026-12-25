<template>
  <div class="container-site page">
    <h1 class="t-h1">公司資料 <span class="t-em">Company</span></h1>
    <p v-if="problem" class="t-lead mt-8">{{ problem }}</p>
    <template v-else-if="company">
      <div class="seg mt-8" role="tablist" aria-label="公司資料分類">
        <button v-for="t in tabs" :key="t.id" type="button" role="tab" class="tool" :aria-selected="tab === t.id" @click="tab = t.id">{{ t.name }}</button>
      </div>
      <section class="mt-8" role="tabpanel">
        <CompanyEmployees v-if="tab === 'employees'" :company="company" />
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
useHead({ title: "公司資料" });
const session = useSession();
const route = useRoute();
const company = ref<Company | null>(null);
const problem = ref("");
const ALL = [
  { id: "employees", name: "員工", need: "" }, { id: "calendar", name: "日曆", need: "calendar" }, { id: "shifts", name: "班別與班表", need: "calendar" },
  { id: "types", name: "假別", need: "leave" }, { id: "balances", name: "額度", need: "leave" }, { id: "import", name: "匯入", need: "import" },
];
// 沒開通的功能不列出來
const tabs = computed(() => ALL.filter((t) => !t.need || session.me?.features.includes(t.need)));
const tab = ref(tabs.value.some((t) => t.id === route.query.tab) ? String(route.query.tab) : "employees");
watch(tab, (t) => window.history.replaceState(window.history.state, "", `/company?tab=${t}`));
async function load() {
  try { company.value = await session.api<Company>("/company"); } catch (e) { problem.value = (e as Error).message; }
}
onMounted(load);
</script>
