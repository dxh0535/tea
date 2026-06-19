<script setup>
import { computed, onBeforeUnmount, shallowRef } from "vue";
import { Editor, Toolbar } from "@wangeditor/editor-for-vue";
import "@wangeditor/editor/dist/css/style.css";

const props = defineProps({
  modelValue: {
    type: String,
    default: ""
  },
  placeholder: {
    type: String,
    default: "请输入内容..."
  },
  height: {
    type: Number,
    default: 360
  },
  mode: {
    type: String,
    default: "default"
  }
});

const emit = defineEmits(["update:modelValue"]);
const editorRef = shallowRef(null);

const valueHtml = computed({
  get: () => props.modelValue || "",
  set: (value) => emit("update:modelValue", value || "")
});

const toolbarConfig = {
  excludeKeys: ["group-video", "insertTable", "fullScreen"]
};

const editorConfig = computed(() => ({
  placeholder: props.placeholder,
  MENU_CONF: {}
}));

function handleCreated(editor) {
  editorRef.value = editor;
}

onBeforeUnmount(() => {
  editorRef.value?.destroy();
  editorRef.value = null;
});
</script>

<template>
  <div class="wang-editor-shell">
    <Toolbar
      class="wang-toolbar"
      :editor="editorRef"
      :default-config="toolbarConfig"
      :mode="mode"
    />
    <Editor
      class="wang-editor"
      :style="{ height: `${height}px` }"
      v-model="valueHtml"
      :default-config="editorConfig"
      :mode="mode"
      @on-created="handleCreated"
    />
  </div>
</template>

<style scoped>
.wang-editor-shell {
  border: 1px solid #ddd7d2;
  border-radius: 10px;
  background: #fff;
  overflow: hidden;
  transition: border-color .18s ease, box-shadow .18s ease;
}

.wang-editor-shell:focus-within {
  border-color: #ff6a1a;
  box-shadow: 0 0 0 3px rgba(255, 106, 26, .08);
}

.wang-toolbar {
  border-bottom: 1px solid #eee2d8;
  background: #fffaf5;
}

.wang-editor {
  overflow-y: hidden;
  background: #fff;
}

:deep(.w-e-text-container [data-slate-editor]) {
  min-height: 100%;
}
</style>
