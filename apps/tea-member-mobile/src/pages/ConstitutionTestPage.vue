<script>
import { computed, onMounted, reactive, ref } from "vue";

function normalizeScoreMap(map) {
  const source = map || {};
  return {
    PH: Number(source.PH ?? 0),
    QX: Number(source.QX ?? 0),
    YX: Number(source.YX ?? 0),
    YIN: Number(source.YIN ?? 0),
    TS: Number(source.TS ?? 0),
    SR: Number(source.SR ?? 0),
    XY: Number(source.XY ?? 0),
    QY: Number(source.QY ?? 0),
    TB: Number(source.TB ?? 0)
  };
}

const codeAliases = {
  PH: "PH",
  QX: "QX",
  YX: "YX",
  YIN: "YIN",
  TS: "TS",
  SR: "SR",
  XY: "XY",
  QY: "QY",
  TB: "TB"
};

export default {
  name: "ConstitutionTestPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const loading = ref(false);
    const submitting = ref(false);
    const phase = ref("intro");
    const currentStepIndex = ref(0);
    const config = ref(null);
    const baseSubmitResult = ref(null);
    const finalResult = ref(null);
    const baseAnswers = reactive({});
    const confirmAnswers = reactive({});

    const steps = computed(() => config.value?.steps || []);
    const baseQuestions = computed(() => (config.value?.baseQuestions || []).slice().sort((a, b) => a.sortOrder - b.sortOrder));
    const currentStep = computed(() => steps.value[currentStepIndex.value] || null);
    const currentQuestions = computed(() => {
      const step = currentStep.value;
      if (!step) return [];
      return baseQuestions.value.filter((question) => question.stepCode === step.code);
    });
    const confirmGroups = computed(() => baseSubmitResult.value?.confirmQuestions || []);
    const confirmQuestionCount = computed(() => confirmGroups.value.reduce((sum, group) => sum + (group.questions?.length || 0), 0));
    const baseAnsweredCount = computed(() => baseQuestions.value.filter((question) => baseAnswers[question.id]).length);
    const confirmAnsweredCount = computed(() => confirmGroups.value.reduce((sum, group) => {
      return sum + (group.questions || []).filter((question) => confirmAnswers[question.id]).length;
    }, 0));
    const progressPercent = computed(() => {
      if (phase.value === "intro") return 0;
      if (phase.value === "result") return 100;
      const total = baseQuestions.value.length + Math.max(confirmQuestionCount.value, 0);
      const done = baseAnsweredCount.value + confirmAnsweredCount.value;
      return total ? Math.max(6, Math.round((done / total) * 100)) : 6;
    });
    const stepLabel = computed(() => {
      if (phase.value === "confirm") return "第7步 / 精准确认";
      if (phase.value === "result") return "检测结果";
      return `第${currentStepIndex.value + 1}步 / 共6步`;
    });
    const completedLabel = computed(() => {
      if (phase.value === "confirm") return `已完成 ${baseQuestions.value.length}/${baseQuestions.value.length}`;
      if (phase.value === "result") return "已完成";
      return `已完成 ${baseAnsweredCount.value}/${baseQuestions.value.length}`;
    });
    const resultTexts = computed(() => finalResult.value?.resultTexts || {});
    const mainText = computed(() => {
      const main = finalResult.value?.mainConstitution || {};
      return main.resultText || resultTexts.value[main.code] || resultTexts.value.PH || {};
    });
    const scoreRows = computed(() => {
      const map = normalizeScoreMap(finalResult.value?.totalScoreMap);
      return Object.keys(codeAliases).map((code) => {
        const text = resultTexts.value[code] || {};
        return {
          code,
          name: text.name || code,
          score: map[code],
          percent: Math.min(100, Math.round((map[code] / 18) * 100))
        };
      }).sort((a, b) => b.score - a.score);
    });

    async function loadConfig() {
      loading.value = true;
      try {
        config.value = await props.ctx.api("/api/constitution-test/config");
      } catch (error) {
        props.ctx.setFeedback?.(error.message || "体质测试配置加载失败");
      } finally {
        loading.value = false;
      }
    }

    function goBack() {
      if (phase.value === "intro") {
        props.ctx.navigate?.("/");
        return;
      }
      if (phase.value === "base" && currentStepIndex.value > 0) {
        currentStepIndex.value -= 1;
        return;
      }
      if (phase.value === "confirm") {
        phase.value = "base";
        currentStepIndex.value = Math.max(0, steps.value.length - 1);
        return;
      }
      if (phase.value === "result") {
        restart();
        return;
      }
      phase.value = "intro";
    }

    function start() {
      phase.value = "base";
      currentStepIndex.value = 0;
    }

    function selectBase(questionId, optionKey) {
      baseAnswers[questionId] = optionKey;
    }

    function selectConfirm(questionId, answer) {
      confirmAnswers[questionId] = answer ? "YES" : "NO";
    }

    function currentStepComplete() {
      return currentQuestions.value.every((question) => baseAnswers[question.id]);
    }

    async function nextBaseStep() {
      if (!currentStepComplete()) {
        props.ctx.setFeedback?.("请完成当前步骤所有题目");
        return;
      }
      if (currentStepIndex.value < steps.value.length - 1) {
        currentStepIndex.value += 1;
        window.scrollTo({ top: 0, behavior: "smooth" });
        return;
      }
      await submitBase();
    }

    async function submitBase() {
      submitting.value = true;
      try {
        const answers = baseQuestions.value.map((question) => ({
          questionId: question.id,
          optionKey: baseAnswers[question.id]
        }));
        baseSubmitResult.value = await props.ctx.api("/api/constitution-test/base-submit", {
          method: "POST",
          body: JSON.stringify({ memberId: props.ctx.activeMemberId?.(), answers })
        });
        phase.value = "confirm";
        window.scrollTo({ top: 0, behavior: "smooth" });
      } catch (error) {
        props.ctx.setFeedback?.(error.message || "基础测试提交失败");
      } finally {
        submitting.value = false;
      }
    }

    async function submitFinal() {
      if (confirmAnsweredCount.value < confirmQuestionCount.value) {
        props.ctx.setFeedback?.("请完成精准确认题后再查看结果");
        return;
      }
      submitting.value = true;
      try {
        finalResult.value = await props.ctx.api("/api/constitution-test/final-submit", {
          method: "POST",
          body: JSON.stringify({
            memberId: props.ctx.activeMemberId?.(),
            baseAnswers: baseQuestions.value.map((question) => ({
              questionId: question.id,
              optionKey: baseAnswers[question.id]
            })),
            confirmAnswers: confirmGroups.value.flatMap((group) => (group.questions || []).map((question) => ({
              questionId: question.id,
              optionKey: confirmAnswers[question.id],
              answerYes: confirmAnswers[question.id] === "YES"
            })))
          })
        });
        phase.value = "result";
        window.scrollTo({ top: 0, behavior: "smooth" });
      } catch (error) {
        props.ctx.setFeedback?.(error.message || "体质结果生成失败");
      } finally {
        submitting.value = false;
      }
    }

    function restart() {
      Object.keys(baseAnswers).forEach((key) => delete baseAnswers[key]);
      Object.keys(confirmAnswers).forEach((key) => delete confirmAnswers[key]);
      baseSubmitResult.value = null;
      finalResult.value = null;
      currentStepIndex.value = 0;
      phase.value = "intro";
      window.scrollTo({ top: 0, behavior: "smooth" });
    }

    function openPlanEntry() {
      props.ctx.setFeedback?.("体质检测已作为独立模块上线，推荐方案入口后续单独接入。");
    }

    function returnHome() {
      props.ctx.navigate?.("/");
    }

    function viewMyConstitution() {
      props.ctx.navigate?.("/my-constitution");
    }

    onMounted(loadConfig);

    return {
      baseAnswers,
      baseSubmitResult,
      completedLabel,
      config,
      confirmAnswers,
      confirmGroups,
      confirmQuestionCount,
      currentQuestions,
      currentStep,
      currentStepIndex,
      finalResult,
      goBack,
      loading,
      mainText,
      nextBaseStep,
      openPlanEntry,
      phase,
      progressPercent,
      returnHome,
      restart,
      scoreRows,
      selectBase,
      selectConfirm,
      start,
      stepLabel,
      submitFinal,
      submitting,
      viewMyConstitution
    };
  }
};
</script>

<template>
<div class="phone-shell constitution-page" :class="{ 'has-fixed-actions': phase !== 'intro' }">
  <header v-if="phase !== 'intro'" class="ct-topbar">
    <button type="button" aria-label="返回" @click="goBack">‹</button>
    <div>
      <strong>{{ stepLabel }}</strong>
      <span>{{ completedLabel }} · 预计用时：约2分钟</span>
    </div>
    <i></i>
  </header>

  <div v-if="phase !== 'intro'" class="ct-progress" aria-hidden="true">
    <span :style="{ width: `${progressPercent}%` }"></span>
  </div>

  <section v-if="loading" class="ct-empty">体质测试加载中...</section>

  <template v-else-if="phase === 'intro'">
    <section class="ct-hero">
      <h1>9种体质检测</h1>
      <em>了解你的体质类型，获得适合自己的养生建议</em>
      <div class="ct-hero-art" aria-hidden="true">
        <span class="ct-aura"></span>
        <i class="ct-person"></i>
        <b class="ct-bowl"></b>
        <small class="ct-herb left"></small>
        <small class="ct-herb right"></small>
      </div>
    </section>

    <section class="ct-info-grid">
      <article>
        <b>约2分钟</b>
        <span>预计用时</span>
      </article>
      <article>
        <b>共6步<br>+ 精准确认</b>
      </article>
    </section>

    <section class="ct-feature-grid">
      <article><i class="ct-icon body"></i><b>体质测评</b><span>9种体质</span></article>
      <article><i class="ct-icon heat"></i><b>冷热调理</b><span>寒热倾向</span></article>
      <article><i class="ct-icon energy"></i><b>精力与情绪</b><span>日常状态</span></article>
      <article><i class="ct-icon sleep"></i><b>睡眠与皮肤</b><span>细节辨别</span></article>
      <article><i class="ct-icon stool"></i><b>排便与面色</b><span>代谢观察</span></article>
      <article><i class="ct-icon allergy"></i><b>过敏与敏感</b><span>特禀判断</span></article>
    </section>

    <section class="ct-notice">
      <p v-for="item in config?.introNotices || []" :key="item">{{ item }}</p>
    </section>

    <button class="ct-primary" type="button" @click="start">开始检测</button>
  </template>

  <template v-else-if="phase === 'base'">
    <section class="ct-question-head">
      <span>{{ currentStep?.name }}</span>
      <h1>{{ currentQuestions[0]?.stepName || "体质测试" }}</h1>
    </section>

    <section class="ct-question-list">
      <article v-for="question in currentQuestions" :key="question.id" class="ct-question-card">
        <h2>{{ question.sortOrder }}. {{ question.questionText }}</h2>
        <button
          v-for="option in question.options"
          :key="option.optionKey"
          type="button"
          class="ct-option"
          :class="{ active: baseAnswers[question.id] === option.optionKey }"
          @click="selectBase(question.id, option.optionKey)"
        >
          <i></i>
          <span>{{ option.optionKey }}. {{ option.optionText }}</span>
        </button>
      </article>
    </section>

    <footer class="ct-actions">
      <button type="button" class="ghost" @click="goBack">{{ currentStepIndex === 0 ? "返回" : "上一步" }}</button>
      <button type="button" :disabled="submitting" @click="nextBaseStep">{{ currentStepIndex === 5 ? "进入确认" : "下一步" }}</button>
    </footer>
  </template>

  <template v-else-if="phase === 'confirm'">
    <section class="ct-confirm-head">
      <h1>精准确认</h1>
      <p>根据你的初步结果，继续确认以下问题</p>
      <div v-if="baseSubmitResult?.confirmConstitutionCodes?.length">
        <span>初步判断：</span>
        <b v-for="code in baseSubmitResult.confirmConstitutionCodes" :key="code">{{ code }}</b>
      </div>
    </section>

    <section class="ct-confirm-list">
      <article v-for="group in confirmGroups" :key="group.constitutionCode" class="ct-confirm-card">
        <h2>{{ group.constitutionName }}确认</h2>
        <div v-for="question in group.questions" :key="question.id" class="ct-confirm-row">
          <p>{{ question.questionText }}</p>
          <div>
            <button type="button" :class="{ active: confirmAnswers[question.id] === 'YES' }" @click="selectConfirm(question.id, true)">是</button>
            <button type="button" :class="{ active: confirmAnswers[question.id] === 'NO' }" @click="selectConfirm(question.id, false)">否</button>
          </div>
        </div>
      </article>
    </section>

    <footer class="ct-actions">
      <button type="button" class="ghost" @click="goBack">上一步</button>
      <button type="button" :disabled="submitting" @click="submitFinal">查看结果</button>
    </footer>
  </template>

  <template v-else-if="phase === 'result' && finalResult">
    <section class="ct-result-hero">
      <p>你的主体质</p>
      <h1>{{ finalResult.mainConstitution?.name }}</h1>
      <span>{{ mainText.oneSentence }}</span>
      <div>
        <b v-for="item in mainText.keywords || []" :key="item">{{ item }}</b>
      </div>
    </section>

    <section v-if="finalResult.repeatedWithin30Days" class="ct-repeat-tip">
      体质变化通常需要一段时间观察，建议结合近一个月作息、饮食和调理情况参考。
    </section>

    <section class="ct-result-card compact">
      <h2>综合判断</h2>
      <div class="ct-tags-line">
        <span v-if="finalResult.mixedConstitutions?.length">兼夹体质</span>
        <b v-for="item in finalResult.mixedConstitutions" :key="item.code">{{ item.name }}</b>
        <span v-if="finalResult.tendencyConstitutions?.length">倾向体质</span>
        <b v-for="item in finalResult.tendencyConstitutions" :key="item.code">{{ item.name }}</b>
        <em>{{ finalResult.confidenceLevel }} · {{ finalResult.confidenceText }}</em>
      </div>
    </section>

    <section class="ct-result-card">
      <h2>9种体质得分</h2>
      <div class="ct-score-list">
        <article v-for="row in scoreRows" :key="row.code">
          <label>{{ row.name }}</label>
          <div><span :style="{ width: `${row.percent}%` }"></span></div>
          <em>{{ row.score }}</em>
        </article>
      </div>
    </section>

    <section class="ct-result-card">
      <h2>形成原因</h2>
      <p>{{ (mainText.possibleReasons || []).join("、") }}</p>
    </section>

    <section class="ct-result-card">
      <h2>调理方向</h2>
      <p>{{ mainText.adjustDirection }}</p>
    </section>

    <section class="ct-result-card">
      <h2>饮食建议</h2>
      <p>{{ mainText.dietAdvice }}</p>
    </section>

    <section class="ct-plan-entry">
      <h2>推荐产品 / 方案入口</h2>
      <p>当前体质检测为独立模块，暂不自动关联其他方案。</p>
      <button type="button" @click="openPlanEntry">查看推荐入口</button>
    </section>

    <p class="ct-disclaimer">{{ finalResult.disclaimer }}</p>

    <footer class="ct-actions result">
      <button type="button" class="ghost" @click="restart">重新测试</button>
      <button type="button" @click="viewMyConstitution">查看我的体质</button>
    </footer>
  </template>
</div>
</template>
