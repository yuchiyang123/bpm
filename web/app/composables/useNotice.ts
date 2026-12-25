/** 畫面角落的簡短回饋。 */
export function useNotice() {
  const toast = useToast();
  return {
    ok: (title: string, description?: string) => toast.add({ title, description, color: "neutral", duration: 3000 }),
    fail: (e: unknown) => toast.add({ title: e instanceof Error ? e.message : String(e), color: "error", duration: 6000 }),
  };
}
