<script>
import { computed } from "vue";

export default {
  name: "NodulePolypPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const categories = computed(() => props.ctx.nodulePolypCategories?.value || props.ctx.nodulePolypCategories || []);
    const sections = computed(() =>
      categories.value
        .filter((category) => category?.children?.length)
        .map((category) => ({
          ...category,
          title: `${category.name}类型`,
          subtitle: category.name === "息肉" ? "请选择检查报告中的息肉部位" : "请选择检查报告中的结节部位",
          tone: category.name === "息肉" ? "polyp" : "nodule"
        }))
    );

    const descriptions = {
      甲状腺结节: "颈部不适、异物感",
      肺结节: "体检发现、咳嗽胸闷",
      肝结节: "肝区不适、口苦乏力",
      肾结节: "腰酸夜尿、疲劳乏力",
      乳腺结节: "乳房胀痛、月经不调",
      脾结节: "食少腹胀、体检发现",
      胰腺结节: "上腹不适、消化不佳",
      甲状旁腺结节: "血钙异常、骨骼不适",
      淋巴结结节: "颈腋肿大、按压不适",
      胃息肉: "上腹不适、反酸胀满",
      结肠息肉: "腹胀腹痛、排便不畅",
      直肠息肉: "便血便急、排便不尽",
      胆囊息肉: "右上腹胀、恶心嗳气",
      鼻息肉: "鼻塞流涕、嗅觉下降",
      子宫内膜息肉: "月经不调、经量增多",
      宫颈息肉: "白带异常、接触出血",
      膀胱息肉: "血尿尿频、排尿不适",
      喉息肉: "声音嘶哑、咽喉不适",
      肛管息肉: "便血坠胀、排便不适"
    };

    function fallbackTone(name) {
      if (name.includes("肺") || name.includes("鼻") || name.includes("喉")) return "breath";
      if (name.includes("肝") || name.includes("胆")) return "leaf";
      if (name.includes("肾") || name.includes("膀胱")) return "drop";
      if (name.includes("肠") || name.includes("胃") || name.includes("肛")) return "digest";
      if (name.includes("乳") || name.includes("子宫") || name.includes("宫颈")) return "flower";
      if (name.includes("甲状")) return "neck";
      return "cell";
    }

    function itemDescription(name) {
      return descriptions[name] || "体检关注、局部不适、反复困扰";
    }

    function itemIconText(name) {
      const cleanName = String(name || "").replace(/结节|息肉/g, "");
      return cleanName.slice(0, 1) || "调";
    }

    function openType(item) {
      const id = item?.id || "";
      if (!id) return;
      props.ctx.navigate?.(`/nodule-polyp/${id}`);
    }

    function searchCurrent() {
      props.ctx.navigateToSearch?.("结节 息肉");
    }

    return {
      ...props.ctx,
      fallbackTone,
      itemDescription,
      itemIconText,
      openType,
      searchCurrent,
      sections
    };
  }
};
</script>

<template>
<div class="phone-shell nodule-polyp-page np-modern-page">
  <header class="np-modern-toolbar">
    <h1>选择调理类型</h1>
    <button type="button" @click="searchCurrent">全部类型 ›</button>
  </header>

  <div v-if="sections.length" class="np-modern-sections">
    <section
      v-for="section in sections"
      :key="section.id"
      class="np-modern-section"
    >
      <div class="np-modern-section-head">
        <span class="np-modern-badge" :class="`tone-${section.tone}`" aria-hidden="true"></span>
        <h2>{{ section.title }}</h2>
        <p>{{ section.subtitle }}</p>
      </div>

      <div class="np-modern-grid">
        <button
          v-for="item in section.children"
          :key="item.id"
          type="button"
          class="np-modern-type-card"
          @click="openType(item)"
        >
          <span class="np-modern-icon" :class="`tone-${fallbackTone(item.name)}`">
            <img v-if="item.logoImageUrl" :src="item.logoImageUrl" :alt="item.name" />
            <b v-else>{{ itemIconText(item.name) }}</b>
          </span>
          <strong>{{ item.name }}</strong>
          <em>{{ itemDescription(item.name) }}</em>
        </button>
      </div>
    </section>
  </div>
  <div v-else class="empty-box section-empty">当前暂无结节/息肉分类数据。</div>

  <footer class="np-modern-footer">
    <div class="np-modern-proof">
      <span class="np-modern-shield" aria-hidden="true"></span>
      <strong>科学调理 · 标本兼顾 · 安全有效</strong>
      <i></i>
      <p>已帮助 <b>362,158</b> 人调理结节 / 息肉问题</p>
    </div>
    <button type="button" @click="searchCurrent">10秒领取定制方案</button>
  </footer>
</div>
</template>
