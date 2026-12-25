<template>
  <div>
    <div class="seg" role="radiogroup" :aria-label="tr('誰看得到內容')">
      <button type="button" role="radio" class="tool" :aria-checked="!model" @click="model = undefined">{{ tr("看得到案件的人") }}</button>
      <button type="button" role="radio" class="tool" :aria-checked="!!model" @click="model ??= { applicant: false, stages: [], roles: [] }">{{ tr("指定的人") }}</button>
    </div>
    <template v-if="model">
      <div class="list mt-2">
        <label><input v-model="model.applicant" type="checkbox">{{ tr("申請人") }}</label>
        <label v-for="s in stages" :key="s.id"><input type="checkbox" :checked="model.stages.includes(s.id)" @change="toggle('stages', s.id)">{{ tr("處理「{0}」的人", s.stageName) }}</label>
        <label v-for="r in roles" :key="r.id"><input type="checkbox" :checked="model.roles.includes(r.id)" @change="toggle('roles', r.id)">{{ tr("{0}（角色）", r.name) }}</label>
      </div>
      <p v-if="gone.length" class="error-text mt-1">{{ tr("有 {0} 個關卡已經不在流程裡。", gone.length) }}<button type="button" class="link-ink" @click="model.stages = model.stages.filter((s) => !gone.includes(s))">{{ tr("清掉") }}</button></p>
      <p class="note mt-1">{{ tr("填的人自己一定看得到。沒勾到申請人，申請人就看不到，就算他剛好是上面的角色。其他人連有這一欄都不會知道。這裡只管內容，原本看不到案件的人不會因此看得到。") }}</p>
    </template>
    <p v-else-if="parent" class="note mt-1">{{ tr("放在「{0}」裡，會先照它的設定。", parent.label || COMPONENT_NAMES[parent.type]) }}</p>
  </div>
</template>

<script setup lang="ts">
// 欄位或整個區塊的內容給誰看。真正的把關在後端，這裡只是設定。
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ self: FormComponent }>();
const model = defineModel<FormComponent["readers"]>();
const designer = inject(designerKey)!;
const roles = useRoles();
const stages = computed(() => designer.flow?.nodes.filter((n) => n.type === 1).toSorted((a, b) => a.positionY - b.positionY || a.positionX - b.positionX) ?? []);
const gone = computed(() => model.value?.stages.filter((s) => stages.value.every((n) => n.id !== s)) ?? []);
const parent = computed(() => flatten(designer.draft.schema.components).find((x) => x.readers && x.id !== props.self.id && flatten([x]).some((c) => c.id === props.self.id)));
function toggle(key: "stages" | "roles", id: string) {
  const list = model.value![key];
  model.value![key] = list.includes(id) ? list.filter((x) => x !== id) : [...list, id];
}
</script>

<style scoped>
.list { display: grid; max-height: 15rem; padding: 0.3rem; overflow-y: auto; border: 1px solid var(--ui-border); border-radius: 8px; }
label { display: flex; align-items: center; gap: 0.5rem; min-height: 2.1rem; padding: 0 0.4rem; font-size: 0.9375rem; cursor: pointer; }
input { width: 1.05rem; height: 1.05rem; accent-color: var(--ui-text-highlighted); }
.link-ink { cursor: pointer; }
</style>
