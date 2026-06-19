<script>
import { computed } from "vue";

export default {
  name: "HomePage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    function readCtx(key, fallback) {
      const value = props.ctx?.[key];
      return value?.value ?? value ?? fallback;
    }

    function normalizeName(name) {
      return String(name || "").replace(/调理/g, "").trim();
    }

    function shortNoduleName(name) {
      const normalized = normalizeName(name);
      return normalized.replace(/结节|息肉/g, "").trim() || normalized;
    }

    function childDescription(child) {
      return String(child?.description || child?.summary || "").trim();
    }

    function flattenChildren(categories, options = {}) {
      const result = [];
      (categories || []).forEach((category) => {
        (category.children || []).forEach((child) => {
          result.push({
            id: child.id,
            name: child.name,
            displayName: options.shortName ? options.shortName(child.name) : normalizeName(child.name),
            logoImageUrl: child.logoImageUrl,
            description: childDescription(child),
            parentId: category.id,
            parentName: category.name,
            routeType: options.routeType || "search"
          });
        });
      });
      return result.filter((item) => item.id && item.name);
    }

    const homeShellStyle = computed(() => ({}));

    const visceraItems = computed(() => {
      const section = readCtx("homeVisceraSection", { items: [] });
      return flattenChildren(section.items || [], { routeType: "viscera" });
    });

    const commonDiseaseGroups = computed(() => {
      const section = readCtx("homeCommonDiseaseSection", { items: [] });
      return section.items || [];
    });

    const commonItems = computed(() => {
      const groups = commonDiseaseGroups.value.filter((category) => {
        const name = String(category.name || "");
        return /亚健康|常见|高频|症状/.test(name);
      });
      const fallback = groups.length ? groups : commonDiseaseGroups.value.slice(0, 3);
      return flattenChildren(fallback, { routeType: "search" });
    });

    const chronicItems = computed(() => {
      const groups = commonDiseaseGroups.value.filter((category) => {
        const name = String(category.name || "");
        return /慢病|专项|四高|疼痛|女性|男性|疑难/.test(name);
      });
      const fallback = groups.length ? groups : commonDiseaseGroups.value.slice(3);
      return flattenChildren(fallback, { routeType: "search" });
    });

    const noduleSection = computed(() => {
      const categories = readCtx("nodulePolypCategories", []);
      return categories.find((category) => String(category.name || "").includes("结节")) || null;
    });

    const polypSection = computed(() => {
      const categories = readCtx("nodulePolypCategories", []);
      return categories.find((category) => String(category.name || "").includes("息肉")) || null;
    });

    const noduleItems = computed(() =>
      flattenChildren(noduleSection.value ? [noduleSection.value] : [], {
        routeType: "nodule",
        shortName: shortNoduleName
      })
    );

    const polypItems = computed(() =>
      flattenChildren(polypSection.value ? [polypSection.value] : [], {
        routeType: "nodule",
        shortName: shortNoduleName
      })
    );

    const databaseSections = computed(() => {
      const sections = readCtx("homeCategorySections", []);
      return (sections || []).map((section) => ({
        key: section.key || section.code || section.id,
        title: section.title,
        moreLabel: section.moreLabel || "查看更多",
        routeType: section.routeType || "search",
        items: flattenChildren(section.items || [], {
          routeType: section.routeType || "search",
          shortName: section.routeType === "nodule" ? shortNoduleName : undefined
        })
      })).filter((section) => section.key && section.title && section.items.length);
    });

    const fallbackSections = computed(() => [
      {
        key: "viscera",
        title: "脏腑与辨证调理",
        moreLabel: "查看更多",
        items: visceraItems.value
      },
      {
        key: "common",
        title: "常见症状与亚健康",
        moreLabel: "查看更多",
        items: commonItems.value
      },
      {
        key: "chronic",
        title: "慢病与专项调理",
        moreLabel: "查看更多",
        items: chronicItems.value
      },
      {
        key: "nodule",
        title: "结节调理",
        moreLabel: "查看更多",
        items: noduleItems.value
      },
      {
        key: "polyp",
        title: "息肉调理",
        moreLabel: "查看更多",
        items: polypItems.value
      }
    ].filter((section) => section.items.length));

    const encyclopediaSections = computed(() => databaseSections.value.length ? databaseSections.value : fallbackSections.value);

    function openEncyclopediaItem(item) {
      if (!item?.id) return;
      if (item.routeType === "viscera" && item.parentId) {
        props.ctx.navigate?.(`/viscera-diagnosis/${item.parentId}?secondaryId=${encodeURIComponent(item.id)}`);
        return;
      }
      if (item.routeType === "nodule") {
        props.ctx.navigate?.(`/nodule-polyp/${item.id}`);
        return;
      }
      props.ctx.navigate?.(`/search-result/${item.id}`);
    }

    function openSectionMore(section) {
      if (section?.routeType === "nodule" || section?.key === "nodule" || section?.key === "polyp") {
        props.ctx.navigate?.("/nodule-polyp");
        return;
      }
      const first = section?.items?.[0];
      if ((section?.routeType === "viscera" || section?.key === "viscera") && first?.parentId && first?.id) {
        props.ctx.navigate?.(`/viscera-diagnosis/${first.parentId}?secondaryId=${encodeURIComponent(first.id)}`);
        return;
      }
      props.ctx.navigateToSearch?.(section?.title || "");
    }

    return {
      ...props.ctx,
      encyclopediaSections,
      homeShellStyle,
      openEncyclopediaItem,
      openSectionMore
    };
  }
};
</script>

<template>
<div class="phone-shell home-shell home-encyclopedia-shell" :style="homeShellStyle">
  <section class="home-encyclopedia-hero">
    <div class="home-encyclopedia-copy">
      <h1>人体健康百科</h1>
      <p>科学认识身体 · 守护健康生活</p>
    </div>
    <button class="home-encyclopedia-search" type="button" @click="navigateToSearch()">
      <span>搜索症状、疾病、调理方法等</span>
      <svg viewBox="0 0 24 24" aria-hidden="true">
        <path d="M10.5 4a6.5 6.5 0 1 0 4.05 11.58l4.43 4.43 1.42-1.42-4.43-4.43A6.5 6.5 0 0 0 10.5 4Zm0 2a4.5 4.5 0 1 1 0 9 4.5 4.5 0 0 1 0-9Z" />
      </svg>
    </button>
    <div class="home-encyclopedia-body-art" aria-hidden="true"></div>
  </section>

  <button class="home-constitution-entry-card" type="button" @click="navigate('/constitution-test')">
    <span class="home-constitution-figure" aria-hidden="true">
      <i class="home-constitution-aura"></i>
      <i class="home-constitution-person"></i>
      <i class="home-constitution-leaf left"></i>
      <i class="home-constitution-leaf right"></i>
      <i class="home-constitution-orbit orbit-a">气</i>
      <i class="home-constitution-orbit orbit-b">阳</i>
      <i class="home-constitution-orbit orbit-c">湿</i>
      <i class="home-constitution-orbit orbit-d">?</i>
    </span>
    <span class="home-constitution-entry-copy">
      <strong>9种体质检测</strong>
      <b>3分钟了解你的体质类型</b>
      <em>平和质 / 气虚质 / 阳虚质 / 阴虚质 等</em>
      <span class="home-constitution-tags">
        <i>气虚</i>
        <i>湿热</i>
        <i>痰湿</i>
        <i>阳虚</i>
        <i>平和</i>
      </span>
    </span>
    <span class="home-constitution-entry-action">
      立即测试 <i>›</i>
    </span>
  </button>

  <section
    v-for="section in encyclopediaSections"
    :key="section.key"
    :class="['home-encyclopedia-card', `home-encyclopedia-card-${section.key}`]"
  >
    <div class="home-encyclopedia-section-head">
      <h2>{{ section.title }}</h2>
      <button type="button" @click="openSectionMore(section)">
        {{ section.moreLabel }} <span>›</span>
      </button>
    </div>
    <div class="home-encyclopedia-grid">
      <button
        v-for="item in section.items"
        :key="`${section.key}-${item.id}`"
        class="home-encyclopedia-item"
        type="button"
        @click="openEncyclopediaItem(item)"
      >
        <span class="home-encyclopedia-icon" :class="{ empty: !item.logoImageUrl }">
          <img v-if="item.logoImageUrl" :src="item.logoImageUrl" :alt="item.displayName" />
          <b v-else>{{ item.displayName.slice(0, 1) }}</b>
        </span>
        <em>{{ item.displayName }}</em>
      </button>
    </div>
  </section>
</div>
</template>
