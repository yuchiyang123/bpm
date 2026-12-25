import type { Role } from "~/types/bpm";

/** 一般角色，不含「申請人的主管」這種看人決定的。設計器裡好幾個地方要用，只讀一次。 */
export function useRoles() {
  const roles = useState<Role[]>("plain-roles", () => []);
  const session = useSession();
  if (!roles.value.length) session.api<Role[]>("/roles").then((r) => (roles.value = r.filter((x) => !x.id.startsWith("@")))).catch(() => { /* 下次打開再讀 */ });
  return roles;
}
