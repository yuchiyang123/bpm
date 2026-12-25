<template>
  <div class="set grid gap-3">
    <label class="f"><span>按下去</span><select v-model="p.action" class="input input--sm"><option value="submit">送出</option><option value="draft">存草稿</option><option value="reset">重設</option><option value="custom">填入一個值</option></select></label>
    <template v-if="p.action === 'custom'">
      <label class="f"><span>填到</span><select v-model="p.setField" class="input input--sm"><option v-for="x in targets" :key="x.id" :value="x.key">{{ x.label }}</option></select></label>
      <label class="f"><span>值</span><input v-model="p.setValue" class="input input--sm"></label>
      <label class="ck"><input v-model="p.thenSubmit" type="checkbox">填完直接送出</label>
    </template>
    <div class="f"><span>樣式</span><div class="seg"><button v-for="v in (['solid', 'outline'] as const)" :key="v" type="button" class="tool" :aria-pressed="(p.variant ?? 'solid') === v" @click="p.variant = v">{{ v === "solid" ? "實心" : "外框" }}</button></div></div>
  </div>
</template>

<script setup lang="ts">
import type { FormComponent } from "~/types/bpm";
const props = defineProps<{ c: FormComponent }>();
const p = computed(() => props.c.props!);
const designer = inject(designerKey)!;
const targets = computed(() => inputsOf(designer.draft.schema).filter((x) => isMappable(x) && !isCalculated(x) && !["employee", "leavetype"].includes(x.type)));
</script>
