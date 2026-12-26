<template>
  <div class="grid gap-2">
    <select class="input input--sm" :value="setting.roleId ?? ''" :disabled="disabled" :required="required" :aria-label="label" @change="emit('change', { roleId: ($event.target as HTMLSelectElement).value || null })">
      <option value="">{{ empty }}</option>
      <option v-for="r in roles" :key="r.id" :value="r.id">{{ r.name }}</option>
    </select>
    <PersonPicker v-if="!disabled && setting.roleId === '@person'" :model-value="person" @update:model-value="emit('change', { personId: $event?.id ?? null, personName: $event?.name ?? null })" />
    <template v-else-if="!disabled && setting.roleId === '@field'">
      <select v-if="pickers.length" class="input input--sm" :value="setting.fieldKey ?? ''" :aria-label="tr('看哪個欄位')" @change="emit('change', { fieldKey: ($event.target as HTMLSelectElement).value || null })">
        <option value="">{{ tr("看哪個欄位") }}</option>
        <option v-for="f in pickers" :key="f.key" :value="f.key">{{ f.label }}</option>
      </select>
      <p v-else class="note">{{ tr("表單還沒有「員工」欄位，先在表單加一個。") }}</p>
    </template>
  </div>
</template>

<script setup lang="ts">
// 選一關由誰處理：角色、申請人的主管、固定的人，或表單裡「員工」欄位選的人。
import type { Role, StageSetting } from "~/types/bpm";
const props = defineProps<{ setting: Partial<StageSetting>; roles: Role[]; pickers: { key: string; label: string }[]; label: string; empty: string; disabled?: boolean; required?: boolean }>();
const emit = defineEmits<{ change: [patch: Partial<StageSetting>] }>();
const person = computed(() => (props.setting.personId ? { id: props.setting.personId, name: props.setting.personName ?? props.setting.personId } : null));
</script>
