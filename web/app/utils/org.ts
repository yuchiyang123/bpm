import type { Audience, OrgUnit, Role } from "~/types/bpm";

export type OrgNode = OrgUnit & { units: OrgNode[] };

/** 把部門接成樹。有搜尋文字時只留符合的部門和人，以及它們的上層。 */
export function orgTree(units: OrgUnit[], search = ""): OrgNode[] {
  const text = search.trim().toLowerCase();
  const has = (...words: string[]) => words.some((w) => w.toLowerCase().includes(text));
  const build = (parent: string | null): OrgNode[] => units.filter((u) => (u.parent ?? null) === parent).flatMap((u) => {
    const below = u.name ? build(u.name) : [];
    const people = !text || has(u.name) ? u.people : u.people.filter((p) => has(p.name, p.id));
    return !text || has(u.name) || people.length || below.length ? [{ ...u, people, units: below }] : [];
  });
  return build(null);
}

/** 這個部門和底下所有部門的名稱。 */
export const unitNames = (u: OrgNode): string[] => [u.name, ...u.units.flatMap(unitNames)];

/** 選了哪些，依部門、角色、人排。 */
export const audienceLabels = (a: Audience, roles: Role[]): { kind: keyof Audience; id: string; name: string }[] => [
  ...a.departments.map((d) => ({ kind: "departments" as const, id: d, name: d })),
  ...a.roles.map((r) => ({ kind: "roles" as const, id: r, name: tr("{0}（角色）", roles.find((x) => x.id === r)?.name ?? r) })),
  ...a.people.map((p) => ({ kind: "people" as const, id: p.id, name: p.name })),
];
