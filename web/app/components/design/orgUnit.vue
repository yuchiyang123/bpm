<template>
  <li>
    <div class="unit">
      <label class="ck"><input v-if="unit.name" type="checkbox" :checked="whole" @change="emit('unit', [unit.name], !whole)"><b>{{ unit.name || tr("沒有填部門") }}</b></label>
      <button v-if="unit.people.length" type="button" class="tool" :aria-expanded="showing" :aria-label="tr('{0}的 {1} 個人', unit.name || tr('沒有填部門'), unit.people.length)" @click="open = !showing">{{ tr("{0} 人", unit.people.length) }}<span class="caret" aria-hidden="true" /></button>
      <button v-if="unit.units.length && !searching" type="button" class="tool" @click="emit('unit', below, !allBelow)">{{ allBelow ? tr("連下層一起取消") : tr("連下層一起選") }}</button>
    </div>
    <ul v-if="showing || unit.units.length" class="under">
      <template v-if="showing">
        <li v-for="p in unit.people" :key="p.id"><label class="ck"><input type="checkbox" :checked="whole || picked.people.some((x) => x.id === p.id)" :disabled="whole" @change="emit('person', p)"><span>{{ p.name }}</span><span class="note">{{ [p.title, p.id].filter(Boolean).join(" ") }}</span></label></li>
      </template>
      <DesignOrgUnit v-for="u in unit.units" :key="u.name" :unit="u" :picked="picked" :searching="searching" @unit="(names, on) => emit('unit', names, on)" @person="emit('person', $event)" />
    </ul>
  </li>
</template>

<script setup lang="ts">
// 組織圖的一個部門和它底下的部門。部門一直看得到，人要點「幾人」才展開。
import type { Audience } from "~/types/bpm";
const props = defineProps<{ unit: OrgNode; picked: Audience; searching: boolean }>();
const emit = defineEmits<{ unit: [names: string[], on: boolean]; person: [p: { id: string; name: string }] }>();
const open = ref<boolean>();
watch(() => props.searching, () => (open.value = undefined));
const showing = computed(() => props.unit.people.length > 0 && (open.value ?? props.searching));
const whole = computed(() => !!props.unit.name && props.picked.departments.includes(props.unit.name));
const below = computed(() => unitNames(props.unit));
const allBelow = computed(() => below.value.every((n) => props.picked.departments.includes(n)));
</script>

<style scoped>
.unit { display: flex; flex-wrap: wrap; align-items: center; gap: 0 0.5rem; }
.under { margin-left: 0.5rem; padding-left: 1.1rem; border-left: 1px solid var(--ui-border-accented); }
.caret { display: inline-block; width: 0.4rem; height: 0.4rem; margin-left: 0.4rem; border: solid currentColor; border-width: 0 1.5px 1.5px 0; transform: translateY(-2px) rotate(45deg); }
[aria-expanded="true"] .caret { transform: translateY(1px) rotate(225deg); }
</style>
