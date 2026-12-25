import type { CalcResult, DayPart, FormSchema, FormValues } from "~/types/bpm";

/** 請後端算的時候，要用哪一份表單：已發布的、設計中的，或某個案件（加上關卡）。 */
export type CalcSource = { formId?: number; draftId?: number; caseId?: number; nodeId?: string | null };

/** 欄位一改就請後端重算計算欄位，寫回 values，並收下提醒與每日明細。送出時後端會再算一次，這裡只負責顯示。 */
export function useCalc(options: { schema: () => FormSchema; values: () => FormValues; source: () => CalcSource | undefined; before?: () => Promise<unknown> }) {
  const session = useSession();
  const notes = ref<Record<string, string>>({});
  const parts = ref<Record<string, DayPart[]>>({});
  const mine = computed(() => inputsOf(options.schema()).filter((c) => filledBy(c, options.source()?.nodeId ?? null)));
  const keys = computed(() => new Set(mine.value.filter(isCalculated).map((c) => c.key)));
  // 假別要顯示剩餘額度、代理人要看有沒有請假，這些也由後端回答
  const needed = computed(() => !!options.source() && mine.value.some((c) => c.props?.calc || c.type === "leavetype" || c.props?.busyDuring));
  const input = computed(() => (needed.value ? JSON.stringify(Object.entries(options.values()).filter(([k]) => !keys.value.has(k))) : ""));

  let ticket = 0;
  async function run() {
    const turn = ++ticket;
    if (!needed.value) return;
    try {
      await options.before?.();
      const r = await session.api<CalcResult>("/calc", { method: "POST", body: { ...options.source(), values: options.values() } });
      if (turn !== ticket) return; // 等待時又改了，用後面那次的結果
      const values = options.values();
      for (const [k, v] of Object.entries(r.values)) if (JSON.stringify(values[k] ?? null) !== JSON.stringify(v ?? null)) values[k] = v ?? null;
      notes.value = r.notes;
      parts.value = r.parts;
    } catch (e) {
      if (turn !== ticket) return;
      parts.value = {};
      notes.value = Object.fromEntries([...keys.value].map((k) => [k, tr("暫時算不出來：{0}", (e as Error).message)]));
    }
  }
  const soon = useDebounceFn(run, 200);
  watch(input, soon);
  onMounted(run);

  // 天數和時數常用同一段期間，明細只在期間欄位下面列一次
  const days = computed(() => Object.fromEntries(mine.value.flatMap((c) => (c.props?.calc?.from && parts.value[c.key] ? [[c.props.calc.from, parts.value[c.key]!]] : []))));
  return { notes: computed(() => notes.value), days, run };
}
