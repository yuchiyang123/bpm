import { FetchError } from "ofetch";
import type { DevUser, Me, Todo } from "~/types/bpm";

const KEY = "bpm:user";

export class ApiError extends Error {
  constructor(message: string, readonly status: number, readonly errors?: Record<string, string>) { super(message); }
}

/** 目前身分與 API 呼叫。之後接 Mini-SSO：把 headers() 換成帶 token，並拿掉 users / switchTo。 */
export const useSession = defineStore("session", () => {
  const me = ref<Me | null>(null);
  const users = ref<DevUser[]>([]);
  const todos = ref<Todo[]>([]);
  const failed = ref("");
  // 每個分頁各自記身分，兩個分頁可以同時扮演不同的人
  const userId = ref(sessionStorage.getItem(KEY) ?? localStorage.getItem(KEY) ?? "applicant");

  const headers = () => ({ "X-Dev-User": userId.value, "X-Lang": lang });

  async function api<T>(url: string, options: { method?: "GET" | "POST" | "PUT" | "DELETE"; body?: unknown; query?: Record<string, unknown> } = {}): Promise<T> {
    try {
      return (await $fetch(`/api${url}`, { ...options, body: options.body as BodyInit, headers: headers(), retry: 0 })) as T;
    } catch (e) {
      const res = e instanceof FetchError ? e.response : undefined;
      throw new ApiError(res?._data?.message ?? (res ? tr("伺服器發生錯誤（{0}）", res.status) : tr("連不到伺服器")), res?.status ?? 0, res?._data?.errors ?? undefined);
    }
  }

  async function refreshTodos() {
    try { todos.value = me.value?.isAuthenticated ? await api<Todo[]>("/todos") : []; } catch { /* 下次換頁再試 */ }
  }

  async function load() {
    try {
      me.value = await api<Me>("/me");
      if (me.value.devSwitch && !users.value.length) users.value = await api<DevUser[]>("/dev/users");
      failed.value = "";
      await refreshTodos();
    } catch (e) { failed.value = (e as Error).message; }
  }

  async function switchTo(id: string) {
    userId.value = id;
    sessionStorage.setItem(KEY, id);
    localStorage.setItem(KEY, id);
    await load();
  }

  const blob = (path: string) => $fetch<Blob>(`/api${path}`, { headers: headers(), responseType: "blob" });
  async function download(path: string, name: string) {
    const a = Object.assign(document.createElement("a"), { href: URL.createObjectURL(await blob(path)), download: name });
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 10_000);
  }

  const title = computed(() => users.value.find((u) => u.id === me.value?.id)?.title ?? "");
  return { me, users, todos, failed, userId, title, api, load, switchTo, refreshTodos, blob, download };
});
