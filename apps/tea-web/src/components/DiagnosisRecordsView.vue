<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../lib/api";
import PaginationBar from "./PaginationBar.vue";

const admin = ref(JSON.parse(localStorage.getItem("tea-admin") || "null"));
const diagnosisData = ref(null);
const feedback = ref("");
const search = ref("");
const pagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const sessions = computed(() => diagnosisData.value?.records || diagnosisData.value?.Records || []);
const categories = computed(() => diagnosisData.value?.categories || diagnosisData.value?.Categories || []);

const primaryCategoryMap = computed(() => {
  const map = new Map();
  categories.value.forEach((item) => map.set(item.id || item.Id, item.name || item.Name));
  return map;
});

const secondaryCategoryMap = computed(() => {
  const map = new Map();
  categories.value.forEach((item) => {
    (item.children || item.Children || []).forEach((child) => {
      map.set(child.id || child.Id, child.name || child.Name);
    });
  });
  return map;
});

const diagnosisRecords = computed(() =>
  sessions.value
    .filter((item) => item.diagnosis || item.Diagnosis)
    .map((item) => {
      const session = item.session || item.Session || {};
      const member = item.member || item.Member || {};
      const diagnosis = item.diagnosis || item.Diagnosis || {};
      const submittedSymptoms = diagnosis.submittedSymptoms || diagnosis.SubmittedSymptoms || [];
      const mediaAssets = item.mediaAssets || item.MediaAssets || [];

      return {
        id: diagnosis.id || diagnosis.Id || session.id || session.Id,
        memberName: member.name || member.Name || "--",
        memberPhone: member.phone || member.Phone || "--",
        sessionNo: session.sessionNo || session.SessionNo || "--",
        primaryCategoryId: diagnosis.primaryCategoryId || diagnosis.PrimaryCategoryId || "",
        secondaryCategoryId: diagnosis.secondaryCategoryId || diagnosis.SecondaryCategoryId || "",
        extraSymptoms: diagnosis.extraSymptoms || diagnosis.ExtraSymptoms || "",
        otherIssues: diagnosis.otherIssues || diagnosis.OtherIssues || "",
        consultantNotes: diagnosis.consultantNotes || diagnosis.ConsultantNotes || "",
        updatedAt: diagnosis.updatedAt || diagnosis.UpdatedAt || "",
        submittedSymptoms,
        mediaAssets,
        plan: item.plan || item.Plan || null,
        payment: item.payment || item.Payment || null,
        fulfillment: item.fulfillment || item.Fulfillment || null
      };
    })
    .sort((left, right) => String(right.updatedAt).localeCompare(String(left.updatedAt)))
);

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: { "Content-Type": "application/json" },
    ...options
  });
  const data = await response.json();
  if (!response.ok) {
    throw new Error(data.message || data.Message || "请求失败");
  }
  return data;
}

function setFeedback(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) {
      feedback.value = "";
    }
  }, 3000);
}

async function refresh() {
  if (!admin.value) return;
  try {
    const params = new URLSearchParams({
      page: String(pagination.value.page || 1),
      pageSize: String(pagination.value.pageSize || 20)
    });
    if (search.value.trim()) {
      params.set("query", search.value.trim());
    }
    diagnosisData.value = await api(`/api/admin/diagnosis-records?${params}`);
    pagination.value = {
      page: Number(diagnosisData.value?.pagination?.page || diagnosisData.value?.Pagination?.Page || pagination.value.page || 1),
      pageSize: Number(diagnosisData.value?.pagination?.pageSize || diagnosisData.value?.Pagination?.PageSize || pagination.value.pageSize || 20),
      totalCount: Number(diagnosisData.value?.pagination?.totalCount || diagnosisData.value?.Pagination?.TotalCount || 0),
      totalPages: Number(diagnosisData.value?.pagination?.totalPages || diagnosisData.value?.Pagination?.TotalPages || 0)
    };
  } catch (err) {
    setFeedback(err instanceof Error ? err.message : "加载失败");
  }
}

function handleSearch() {
  pagination.value.page = 1;
  refresh();
}

function changePage(page) {
  pagination.value.page = page;
  refresh();
}

function changePageSize(pageSize) {
  pagination.value.page = 1;
  pagination.value.pageSize = pageSize;
  refresh();
}

function formatDateTime(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  return date.toLocaleString("zh-CN", { hour12: false });
}

function formatCurrency(value) {
  const amount = Number(value || 0);
  return `¥${amount.toFixed(2)}`;
}

function splitSymptoms(value) {
  if (!value) return [];
  return String(value)
    .split(/[、,，\n]/)
    .map((item) => item.trim())
    .filter(Boolean);
}

function primaryNameById(id) {
  return primaryCategoryMap.value.get(id) || "未定调理大类";
}

function secondaryNameById(id) {
  return secondaryCategoryMap.value.get(id) || "未定二级症候";
}

function symptomGroups(record) {
  const groups = record.submittedSymptoms
    .map((item, index) => ({
      id: `${record.id}-group-${index}`,
      primaryName: item.primaryName || item.PrimaryName || primaryNameById(record.primaryCategoryId),
      secondaryName: item.secondaryName || item.SecondaryName || secondaryNameById(record.secondaryCategoryId),
      symptoms: (item.symptoms || item.Symptoms || []).filter(Boolean)
    }))
    .filter((item) => item.secondaryName || item.symptoms.length);

  if (groups.length) {
    return groups;
  }

  return [
    {
      id: `${record.id}-default`,
      primaryName: primaryNameById(record.primaryCategoryId),
      secondaryName: secondaryNameById(record.secondaryCategoryId),
      symptoms: splitSymptoms(record.extraSymptoms)
    }
  ];
}

function createDemoImage(title, subtitle, colors) {
  const svg = `
    <svg xmlns="http://www.w3.org/2000/svg" width="720" height="540" viewBox="0 0 720 540">
      <defs>
        <linearGradient id="g" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0%" stop-color="${colors[0]}"/>
          <stop offset="100%" stop-color="${colors[1]}"/>
        </linearGradient>
      </defs>
      <rect width="720" height="540" rx="36" fill="url(#g)"/>
      <circle cx="560" cy="120" r="104" fill="rgba(255,255,255,0.18)"/>
      <circle cx="170" cy="390" r="138" fill="rgba(255,255,255,0.12)"/>
      <text x="56" y="92" fill="#ffffff" font-size="40" font-family="Microsoft YaHei, Arial, sans-serif" font-weight="700">${title}</text>
      <text x="56" y="148" fill="#ecfeff" font-size="24" font-family="Microsoft YaHei, Arial, sans-serif">${subtitle}</text>
    </svg>
  `;
  return `data:image/svg+xml;charset=UTF-8,${encodeURIComponent(svg)}`;
}

function demoImages(record) {
  const secondary = secondaryNameById(record.secondaryCategoryId);
  return [
    {
      id: `${record.id}-demo-tongue`,
      url: createDemoImage("舌象采集图", secondary, ["#0f766e", "#14b8a6"]),
      title: "舌象采集图",
      interpretation: "舌苔偏厚，中部色泽略深，结合当前二级症候，建议重点观察湿滞与脾胃运化状态。"
    },
    {
      id: `${record.id}-demo-face`,
      url: createDemoImage("面诊观察图", record.memberName, ["#1d4ed8", "#38bdf8"]),
      title: "面诊观察图",
      interpretation: "面部气色略疲，眼周与唇色可作为辅助判断信息，建议与附加症状综合分析。"
    },
    {
      id: `${record.id}-demo-detail`,
      url: createDemoImage("局部特征图", record.sessionNo, ["#7c3aed", "#ec4899"]),
      title: "局部特征图",
      interpretation: "局部纹理与肤色变化可作为阶段性复诊对比依据，适合留档追踪前后改善情况。"
    }
  ];
}

function diagnosisImages(record) {
  const images = record.mediaAssets
    .filter((asset) => {
      const type = String(asset.type || asset.Type || "").toLowerCase();
      const url = asset.storageUrl || asset.StorageUrl || "";
      return Boolean(url) && ["screenshot", "image", "tongue", "face", "capture"].includes(type);
    })
    .map((asset, index) => ({
      id: asset.id || asset.Id || `${record.id}-image-${index}`,
      url: asset.storageUrl || asset.StorageUrl || "",
      title: asset.title || asset.Title || asset.typeLabel || asset.TypeLabel || `诊断图片 ${index + 1}`,
      interpretation:
        asset.interpretation ||
        asset.Interpretation ||
        asset.description ||
        asset.Description ||
        asset.notes ||
        asset.Notes ||
        "待补充图片解读"
    }));

  return images.length ? images : demoImages(record);
}

function planItems(record) {
  const plan = record.plan || {};
  return plan.planItems || plan.PlanItems || [];
}

function planDays(record) {
  const plan = record.plan || {};
  return plan.days || plan.Days || 0;
}

function planTotal(record) {
  const plan = record.plan || {};
  return plan.totalPrice || plan.TotalPrice || 0;
}

function planDailyPrice(record) {
  const plan = record.plan || {};
  return plan.dailyPrice || plan.DailyPrice || 0;
}

function planPrecautions(record) {
  const plan = record.plan || {};
  return plan.precautions || plan.Precautions || "";
}

function paymentStatusLabel(record) {
  const status = record.payment?.status || record.payment?.Status;
  return (
    {
      pending: "待支付",
      paid: "已支付",
      closed: "已关闭",
      refunded: "已退款"
    }[status] || "未生成支付单"
  );
}

function fulfillmentStatusLabel(record) {
  const status = record.fulfillment?.status || record.fulfillment?.Status;
  return (
    {
      paid_pending_ship: "待发货",
      shipped: "已发货",
      delivered: "已签收",
      completed: "已完成",
      closed: "已关闭"
    }[status] || "未生成履约单"
  );
}

onMounted(refresh);
</script>

<template>
  <div class="diagnosis-page">
    <section class="toolbar-card">
      <div class="toolbar-head">
        <div>
          <div class="kicker">诊断检索</div>
          <h2>会员诊断记录页</h2>
        </div>
        <span class="badge soft">{{ Number(pagination.totalCount || diagnosisRecords.length) }} 条</span>
      </div>

      <div class="toolbar-row">
        <input v-model="search" placeholder="输入会员姓名、手机号、会话号筛选诊断记录" />
        <button class="primary" @click="handleSearch">搜索</button>
      </div>

      <div v-if="feedback" class="feedback">{{ feedback }}</div>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="kicker">辨证留档</div>
          <h3>会员诊断记录列表</h3>
        </div>
      </div>

      <div v-if="diagnosisRecords.length" class="diagnosis-list">
        <article v-for="item in diagnosisRecords" :key="item.id" class="diagnosis-row">
          <div class="diagnosis-top">
            <div>
              <div class="member-name">{{ item.memberName }}</div>
              <div class="member-meta">{{ item.memberPhone }} · {{ item.sessionNo }}</div>
            </div>
            <div class="diagnosis-time">{{ formatDateTime(item.updatedAt) }}</div>
          </div>

          <div class="diagnosis-content">
            <div class="diagnosis-main">
              <div class="diagnosis-groups">
                <div v-for="group in symptomGroups(item)" :key="group.id" class="symptom-group">
                  <div class="symptom-group-head">
                    <span class="group-label">调理大类</span>
                    <span class="diagnosis-chip accent">{{ group.primaryName }}</span>
                    <span class="group-label">二级症候</span>
                    <span class="diagnosis-chip primary">{{ group.secondaryName }}</span>
                  </div>

                  <div class="symptom-group-body">
                    <div class="diagnosis-label">附加症状</div>
                    <div class="diagnosis-chip-list">
                      <span v-for="symptom in group.symptoms" :key="`${group.id}-${symptom}`" class="diagnosis-chip">
                        {{ symptom }}
                      </span>
                      <span v-if="!group.symptoms.length" class="diagnosis-chip soft">暂无附加症状</span>
                    </div>
                  </div>
                </div>
              </div>

              <div v-if="item.otherIssues" class="diagnosis-note">综合补充：{{ item.otherIssues }}</div>
              <div v-if="item.consultantNotes" class="diagnosis-note">顾问备注：{{ item.consultantNotes }}</div>

              <section class="plan-block">
                <div class="plan-block-head">
                  <div class="diagnosis-label">推荐调理方案</div>
                  <div class="plan-status-list">
                    <span class="diagnosis-chip accent">{{ paymentStatusLabel(item) }}</span>
                    <span class="diagnosis-chip soft">{{ fulfillmentStatusLabel(item) }}</span>
                  </div>
                </div>

                <div v-if="item.plan" class="plan-block-body">
                  <div class="plan-metrics">
                    <div class="plan-metric">
                      <span>调理天数</span>
                      <strong>{{ planDays(item) || "--" }}<template v-if="planDays(item)"> 天</template></strong>
                    </div>
                    <div class="plan-metric">
                      <span>日均价格</span>
                      <strong>{{ formatCurrency(planDailyPrice(item)) }}</strong>
                    </div>
                    <div class="plan-metric">
                      <span>方案总价</span>
                      <strong>{{ formatCurrency(planTotal(item)) }}</strong>
                    </div>
                    <div class="plan-metric">
                      <span>支付情况</span>
                      <strong>{{ paymentStatusLabel(item) }}</strong>
                    </div>
                  </div>

                  <div v-if="planItems(item).length" class="plan-product-list">
                    <article
                      v-for="(planItem, index) in planItems(item)"
                      :key="planItem.id || planItem.Id || `${item.id}-plan-${index}`"
                      class="plan-product-item"
                    >
                      <div class="plan-product-name">{{ planItem.productName || planItem.ProductName || `推荐产品 ${index + 1}` }}</div>
                      <div class="plan-product-meta">
                        <span>数量 {{ planItem.quantity || planItem.Quantity || 1 }}</span>
                        <span v-if="planItem.days || planItem.Days">天数 {{ planItem.days || planItem.Days }}</span>
                        <strong>{{ formatCurrency(planItem.totalPrice || planItem.TotalPrice || planItem.price || planItem.Price || 0) }}</strong>
                      </div>
                    </article>
                  </div>

                  <div v-if="planPrecautions(item)" class="plan-precautions">注意事项：{{ planPrecautions(item) }}</div>
                </div>

                <div v-else class="diagnosis-note plan-empty">当前诊断记录还没有生成推荐调理方案。</div>
              </section>
            </div>

            <aside class="image-section">
              <div class="image-grid">
                <article v-for="image in diagnosisImages(item)" :key="image.id" class="image-card">
                  <div class="image-frame">
                    <img :src="image.url" :alt="image.title" />
                  </div>
                  <div class="image-card-body">
                    <div class="image-title">{{ image.title }}</div>
                    <div class="image-interpretation">{{ image.interpretation }}</div>
                  </div>
                </article>
              </div>
            </aside>
          </div>
        </article>
      </div>

      <div v-else class="empty-box">当前还没有会员诊断记录，顾问提交辨证后会自动显示在这里。</div>

      <PaginationBar
        :page="pagination.page"
        :page-size="pagination.pageSize"
        :total-count="pagination.totalCount"
        :total-pages="pagination.totalPages"
        @change-page="changePage"
        @change-page-size="changePageSize"
      />
    </section>
  </div>
</template>

<style scoped>
.diagnosis-page {
  display: grid;
  gap: 20px;
}

.toolbar-card,
.panel-card {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.9);
  border: 1px solid rgba(148, 163, 184, 0.16);
  box-shadow: 0 20px 42px rgba(15, 23, 42, 0.08);
  padding: 22px;
}

.toolbar-head,
.panel-head,
.diagnosis-top {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.panel-head {
  margin-bottom: 16px;
}

.kicker {
  font-size: 14px;
  font-weight: 700;
  color: #0f766e;
  letter-spacing: 0.02em;
}

h2,
h3 {
  margin: 6px 0 0;
  color: #0f172a;
  line-height: 1.25;
}

h2 {
  font-size: 30px;
}

h3 {
  font-size: 26px;
}

.badge {
  display: inline-flex;
  align-items: center;
  padding: 7px 12px;
  border-radius: 999px;
  font-size: 14px;
  font-weight: 700;
}

.badge.soft {
  background: #ecfeff;
  color: #0f766e;
}

.toolbar-row {
  display: flex;
  gap: 12px;
  flex-wrap: wrap;
}

input {
  flex: 1;
  min-width: 180px;
  border: 1px solid #dbe2ea;
  border-radius: 16px;
  padding: 12px 14px;
  background: #f8fafc;
  color: #0f172a;
  font-size: 15px;
}

button {
  border: none;
  border-radius: 16px;
  padding: 12px 16px;
  font-weight: 700;
  cursor: pointer;
  font-size: 15px;
}

.primary {
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
}

.feedback {
  margin-top: 14px;
  padding: 12px 14px;
  border-radius: 16px;
  background: #ecfdf5;
  color: #047857;
  font-weight: 700;
  font-size: 15px;
}

.diagnosis-list {
  display: grid;
  gap: 14px;
}

.diagnosis-row {
  display: grid;
  gap: 16px;
  padding: 18px;
  border-radius: 22px;
  border: 1px solid #e2e8f0;
  background: #f8fafc;
}

.member-name {
  font-weight: 800;
  color: #0f172a;
  font-size: 24px;
  line-height: 1.25;
}

.member-meta {
  margin-top: 4px;
  color: #64748b;
  font-size: 15px;
}

.diagnosis-time {
  font-size: 14px;
  font-weight: 700;
  color: #0f766e;
}

.diagnosis-content {
  display: grid;
  grid-template-columns: minmax(260px, 0.78fr) minmax(0, 1.42fr);
  gap: 16px;
  align-items: start;
}

.diagnosis-main,
.image-section,
.symptom-group,
.image-card {
  border-radius: 18px;
  border: 1px solid #e2e8f0;
  background: #ffffff;
}

.diagnosis-main,
.image-section {
  padding: 14px;
}

.diagnosis-main {
  display: grid;
  gap: 12px;
}

.diagnosis-groups {
  display: grid;
  gap: 12px;
}

.symptom-group {
  display: grid;
  gap: 10px;
  padding: 14px;
}

.symptom-group-head,
.symptom-group-body {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.group-label,
.diagnosis-label {
  font-size: 15px;
  font-weight: 700;
  color: #64748b;
}

.image-section {
  display: grid;
  gap: 12px;
  min-height: 100%;
}

.image-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 12px;
}

.image-card {
  overflow: hidden;
}

.image-frame {
  aspect-ratio: 4 / 3;
  background: linear-gradient(135deg, #e2e8f0, #f8fafc);
}

.image-frame img {
  display: block;
  width: 100%;
  height: 100%;
  object-fit: cover;
}

.image-card-body {
  display: grid;
  gap: 6px;
  padding: 12px;
}

.image-title {
  font-size: 16px;
  font-weight: 800;
  color: #0f172a;
  line-height: 1.35;
}

.image-interpretation {
  font-size: 15px;
  line-height: 1.6;
  color: #475569;
}

.diagnosis-chip-list {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.diagnosis-chip {
  display: inline-flex;
  align-items: center;
  min-height: 38px;
  padding: 7px 14px;
  border-radius: 999px;
  background: #ecfeff;
  color: #0f766e;
  font-size: 14px;
  font-weight: 700;
}

.diagnosis-chip.accent {
  background: #dcfce7;
  color: #166534;
}

.diagnosis-chip.primary {
  background: #dbeafe;
  color: #1d4ed8;
}

.diagnosis-chip.soft {
  background: #ffffff;
  color: #475569;
  border: 1px solid #e2e8f0;
}

.plan-block {
  display: grid;
  gap: 12px;
  padding: 14px;
  border-radius: 18px;
  border: 1px solid #e2e8f0;
  background: #ffffff;
}

.plan-block-head,
.plan-status-list,
.plan-product-meta {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.plan-block-head {
  justify-content: space-between;
}

.plan-block-body,
.plan-product-list,
.plan-metrics {
  display: grid;
  gap: 10px;
}

.plan-metrics {
  grid-template-columns: repeat(2, minmax(0, 1fr));
}

.plan-metric,
.plan-product-item {
  display: grid;
  gap: 6px;
  padding: 12px 14px;
  border-radius: 16px;
  border: 1px solid #e2e8f0;
  background: #f8fafc;
}

.plan-metric span,
.plan-product-meta span,
.plan-precautions {
  font-size: 14px;
  color: #64748b;
}

.plan-metric strong,
.plan-product-name,
.plan-product-meta strong {
  color: #0f172a;
  font-size: 16px;
  font-weight: 800;
}

.plan-product-meta {
  justify-content: space-between;
}

.plan-empty {
  margin-top: 0;
}

.diagnosis-note,
.empty-box {
  padding: 14px;
  border-radius: 16px;
  background: #ffffff;
  border: 1px solid #e2e8f0;
  color: #475569;
  line-height: 1.7;
  font-size: 15px;
}

@media (max-width: 1280px) {
  .diagnosis-content {
    grid-template-columns: 1fr;
  }

  .image-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}

@media (max-width: 900px) {
  .toolbar-row,
  .diagnosis-top {
    flex-direction: column;
    align-items: stretch;
  }

  .image-grid {
    grid-template-columns: 1fr;
  }
}
</style>
