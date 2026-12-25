import type { MyLeave } from "~/types/bpm";

/** 自己能請的假別、剩餘天數，和可以取消的假。 */
export function useMyLeave() {
  const session = useSession();
  const data = ref<MyLeave | null>(null);
  const problem = ref("");
  onMounted(async () => {
    try {
      data.value = await session.api<MyLeave>("/leave/mine");
      if (!data.value.hasEmployee) problem.value = tr("你還沒有員工資料，請人資先建立。");
    } catch (e) { problem.value = (e as Error).message; }
  });
  return { types: computed(() => data.value?.types ?? []), records: computed(() => data.value?.records ?? []), ready: computed(() => !!data.value), problem };
}
