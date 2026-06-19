<script>
import { computed } from "vue";

export default {
  name: "WellnessClassDetailPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const article = computed(() => props.ctx.wellnessClassDetail?.article || null);
    const relatedSolutions = computed(() => props.ctx.wellnessClassDetail?.relatedSolutions || []);
    const recommendations = computed(() => props.ctx.wellnessClassDetail?.recommendations || []);

    function back() {
      props.ctx.navigate("/wellness-classroom");
    }

    function formatDate(value) {
      if (!value) return "";
      const date = new Date(value);
      if (Number.isNaN(date.getTime())) return "";
      return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
    }

    function formatViews(count) {
      const value = Math.max(0, Number(count || 0));
      if (value >= 10000) return `${(value / 10000).toFixed(value >= 100000 ? 0 : 1)}万人观看`;
      return `${value || 0}人观看`;
    }

    function solutionCover(solution) {
      return solution.imageUrl || "";
    }

    function openSolution(solution) {
      if (!solution?.productId || !solution?.id) return;
      props.ctx.navigate(`/tea-products/${solution.productId}?solutionId=${solution.id}`);
    }

    function openArticle(item) {
      if (!item?.id) return;
      props.ctx.navigate(`/wellness-classroom/${item.id}`);
    }

    return {
      ...props.ctx,
      article,
      relatedSolutions,
      recommendations,
      back,
      formatDate,
      formatViews,
      solutionCover,
      openSolution,
      openArticle
    };
  }
};
</script>

<template>
  <main class="wellness-detail-page">
    <header class="wellness-detail-topbar">
      <button type="button" aria-label="返回" @click="back">‹</button>
      <div>
        <button type="button">↗ 分享</button>
        <button type="button">♡ 收藏</button>
      </div>
    </header>

    <div v-if="wellnessClassDetailLoading" class="wellness-detail-empty">课堂详情加载中...</div>
    <template v-else-if="article">
      <section class="wellness-video-card">
        <video
          v-if="article.videoUrl"
          :src="article.videoUrl"
          :poster="article.coverImageUrl"
          controls
          playsinline
        ></video>
        <img v-else-if="article.coverImageUrl" :src="article.coverImageUrl" :alt="article.title" />
        <span v-else>{{ article.primaryCategoryName?.slice(0, 1) || "课" }}</span>
      </section>

      <section class="wellness-detail-title-card">
        <h1>{{ article.title }}</h1>
        <p>
          <span>{{ article.secondaryCategoryName || article.primaryCategoryName || "养生课堂" }}</span>
          <em>{{ formatViews(article.viewCount) }}</em>
          <em>{{ formatDate(article.publishedAt) }}</em>
        </p>
        <strong>{{ article.summary }}</strong>
      </section>

      <section v-if="article.tags?.length" class="wellness-detail-card">
        <h2>视频要点</h2>
        <ul class="wellness-point-list">
          <li v-for="tag in article.tags" :key="tag">{{ tag }}</li>
        </ul>
      </section>

      <section v-if="article.contentHtml" class="wellness-detail-card wellness-article-content">
        <h2>图文内容</h2>
        <div v-html="article.contentHtml"></div>
      </section>

      <section v-if="relatedSolutions.length" class="wellness-detail-card">
        <h2>相关方案推荐</h2>
        <article v-for="solution in relatedSolutions" :key="solution.id" class="wellness-solution-card" @click="openSolution(solution)">
          <img v-if="solutionCover(solution)" :src="solutionCover(solution)" :alt="solution.name" />
          <span v-else>{{ solution.name.slice(0, 1) }}</span>
          <div>
            <h3>{{ solution.name }}</h3>
            <p>{{ solution.description || "根据当前症状定制调理方案" }}</p>
            <strong>{{ formatCurrency(solution.price) }}</strong>
          </div>
          <button type="button">查看方案</button>
        </article>
      </section>

      <section v-if="recommendations.length" class="wellness-detail-card">
        <h2>你可能还想看</h2>
        <div class="wellness-more-list">
          <article v-for="item in recommendations" :key="item.id" @click="openArticle(item)">
            <img v-if="item.coverImageUrl" :src="item.coverImageUrl" :alt="item.title" />
            <span v-else>{{ item.primaryCategoryName?.slice(0, 1) || "课" }}</span>
            <div>
              <h3>{{ item.title }}</h3>
              <p>{{ item.primaryCategoryName || "养生课堂" }} · {{ formatViews(item.viewCount) }}</p>
            </div>
          </article>
        </div>
      </section>
    </template>
    <div v-else class="wellness-detail-empty">课堂不存在或已下架</div>
  </main>
</template>
