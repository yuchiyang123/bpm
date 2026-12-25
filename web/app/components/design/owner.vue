<template>
  <div>
    <div class="seg" role="radiogroup" :aria-label="tr('由誰填')">
      <button type="button" role="radio" class="tool" :aria-checked="!open" @click="open = false; model = undefined">{{ tr("申請人") }}</button>
      <button type="button" role="radio" class="tool" :aria-checked="open" :disabled="!stages.length" @click="open = true">{{ tr("關卡") }}</button>
    </div>
    <p v-if="!stages.length" class="note mt-2">{{ tr("連動流程之後才能指定關卡。") }}</p>
    <div v-if="open" class="list">
      <label v-for="s in stages" :key="s.id"><input type="checkbox" :checked="model?.includes(s.id)" @change="toggle(s.id)">{{ s.stageName }}</label>
    </div>
    <p v-if="open && !model?.length" class="note mt-1">{{ tr("勾選負責填的關卡；還沒勾之前仍由申請人填。") }}</p>
  </div>
</template>

<script setup lang="ts">
const model = defineModel<string[] | undefined>();
const designer = inject(designerKey)!;
const stages = computed(() => designer.flow?.nodes.filter((n) => n.type === 1).toSorted((a, b) => a.positionY - b.positionY || a.positionX - b.positionX) ?? []);
const open = ref(!!model.value?.length);
watch(model, (v) => { if (v?.length) open.value = true; });
function toggle(id: string) {
  const next = model.value?.includes(id) ? model.value.filter((x) => x !== id) : [...(model.value ?? []), id];
  model.value = next.length ? next : undefined;
  // 有欄位要填的關卡一定要停下來等人
  const s = designer.draft.binding.stages[id];
  if (s && next.includes(id)) s.mode = "manual";
}
</script>

<style scoped>
.list { display: grid; max-height: 14rem; margin-top: 0.5rem; padding: 0.3rem; overflow-y: auto; border: 1px solid var(--ui-border); border-radius: 8px; }
label { display: flex; align-items: center; gap: 0.5rem; min-height: 2.1rem; padding: 0 0.4rem; font-size: 0.9375rem; cursor: pointer; }
input { width: 1.05rem; height: 1.05rem; accent-color: var(--ui-text-highlighted); }
</style>
