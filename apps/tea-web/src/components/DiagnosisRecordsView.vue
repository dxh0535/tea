<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { apiUrl } from "../lib/api";
import PaginationBar from "./PaginationBar.vue";

const admin = ref(JSON.parse(localStorage.getItem("tea-admin") || "null"));
const diagnosisData = ref(null);
const feedback = ref("");
const loading = ref(false);
const search = ref("");
const startDate = ref("");
const endDate = ref("");
const directionFilter = ref("all");
const statusFilter = ref("all");
const selectedRecordId = ref("");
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

const directionOptions = computed(() =>
  [...primaryCategoryMap.value.entries()].map(([id, name]) => ({ id, name }))
);

const diagnosisRecords = computed(() =>
  sessions.value
    .filter((item) => item.diagnosis || item.Diagnosis)
    .map((item) => {
      const session = item.session || item.Session || {};
      const member = item.member || item.Member || {};
      const diagnosis = item.diagnosis || item.Diagnosis || {};
      const submittedSymptoms = diagnosis.submittedSymptoms || diagnosis.SubmittedSymptoms || [];
      const mediaAssets = item.mediaAssets || item.MediaAssets || [];
      const plan = item.plan || item.Plan || null;
      const payment = item.payment || item.Payment || null;
      const fulfillment = item.fulfillment || item.Fulfillment || null;

      return {
        id: diagnosis.id || diagnosis.Id || session.id || session.Id,
        sessionId: session.id || session.Id || "",
        memberName: member.name || member.Name || "--",
        memberPhone: member.phone || member.Phone || "--",
        memberGender: member.gender || member.Gender || "",
        memberBirthday: member.birthday || member.Birthday || "",
        sessionNo: session.sessionNo || session.SessionNo || "--",
        sessionStatus: session.status || session.Status || "",
        primaryCategoryId: diagnosis.primaryCategoryId || diagnosis.PrimaryCategoryId || "",
        secondaryCategoryId: diagnosis.secondaryCategoryId || diagnosis.SecondaryCategoryId || "",
        extraSymptoms: diagnosis.extraSymptoms || diagnosis.ExtraSymptoms || "",
        otherIssues: diagnosis.otherIssues || diagnosis.OtherIssues || "",
        consultantNotes: diagnosis.consultantNotes || diagnosis.ConsultantNotes || "",
        updatedAt: diagnosis.updatedAt || diagnosis.UpdatedAt || session.queuedAt || session.QueuedAt || "",
        submittedSymptoms,
        mediaAssets,
        plan,
        payment,
        fulfillment
      };
    })
    .filter((record) => {
      if (directionFilter.value !== "all" && record.primaryCategoryId !== directionFilter.value) return false;
      if (statusFilter.value !== "all" && recordStatusKey(record) !== statusFilter.value) return false;
      return true;
    })
    .sort((left, right) => String(right.updatedAt).localeCompare(String(left.updatedAt)))
);

const selectedRecord = computed(() =>
  diagnosisRecords.value.find((item) => item.id === selectedRecordId.value) || diagnosisRecords.value[0] || null
);

const statusTabs = computed(() => [
  { key: "all", label: "全部", count: Number(pagination.value.totalCount || diagnosisRecords.value.length) },
  { key: "pending_pay", label: "待支付", count: diagnosisRecords.value.filter((item) => recordStatusKey(item) === "pending_pay").length },
  { key: "in_progress", label: "调理中", count: diagnosisRecords.value.filter((item) => recordStatusKey(item) === "in_progress").length },
  { key: "completed", label: "已完成", count: diagnosisRecords.value.filter((item) => recordStatusKey(item) === "completed").length },
  { key: "no_plan", label: "未生成方案", count: diagnosisRecords.value.filter((item) => recordStatusKey(item) === "no_plan").length },
  { key: "cancelled", label: "已取消", count: diagnosisRecords.value.filter((item) => recordStatusKey(item) === "cancelled").length }
]);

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
    if (feedback.value === message) feedback.value = "";
  }, 3000);
}

async function refresh() {
  if (!admin.value) return;
  loading.value = true;
  try {
    const params = new URLSearchParams({
      page: String(pagination.value.page || 1),
      pageSize: String(pagination.value.pageSize || 20)
    });
    if (search.value.trim()) params.set("query", search.value.trim());
    if (startDate.value) params.set("startTime", `${startDate.value}T00:00:00`);
    if (endDate.value) params.set("endTime", `${endDate.value}T23:59:59`);
    diagnosisData.value = await api(`/api/admin/diagnosis-records?${params}`);
    pagination.value = {
      page: Number(diagnosisData.value?.pagination?.page || diagnosisData.value?.Pagination?.Page || pagination.value.page || 1),
      pageSize: Number(diagnosisData.value?.pagination?.pageSize || diagnosisData.value?.Pagination?.PageSize || pagination.value.pageSize || 20),
      totalCount: Number(diagnosisData.value?.pagination?.totalCount || diagnosisData.value?.Pagination?.TotalCount || 0),
      totalPages: Number(diagnosisData.value?.pagination?.totalPages || diagnosisData.value?.Pagination?.TotalPages || 0)
    };
  } catch (err) {
    setFeedback(err instanceof Error ? err.message : "加载失败");
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.value.page = 1;
  refresh();
}

function resetFilters() {
  search.value = "";
  startDate.value = "";
  endDate.value = "";
  directionFilter.value = "all";
  statusFilter.value = "all";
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

function selectRecord(record) {
  selectedRecordId.value = record?.id || "";
}

function formatDateTime(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  const pad = (number) => String(number).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

function formatDate(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  const pad = (number) => String(number).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

function formatCurrency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function maskPhone(value) {
  const text = String(value || "");
  if (text.length < 7) return text || "--";
  return `${text.slice(0, 3)}****${text.slice(-4)}`;
}

function memberAge(record) {
  const birthday = record?.memberBirthday;
  if (!birthday) return "";
  const date = new Date(birthday);
  if (Number.isNaN(date.getTime())) return "";
  const now = new Date();
  let age = now.getFullYear() - date.getFullYear();
  const passedBirthday = now.getMonth() > date.getMonth() ||
    (now.getMonth() === date.getMonth() && now.getDate() >= date.getDate());
  if (!passedBirthday) age -= 1;
  return age > 0 ? `${age}岁` : "";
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
  if (!record) return [];
  const groups = record.submittedSymptoms
    .map((item, index) => ({
      id: `${record.id}-group-${index}`,
      primaryName: item.primaryName || item.PrimaryName || primaryNameById(record.primaryCategoryId),
      secondaryName: item.secondaryName || item.SecondaryName || secondaryNameById(record.secondaryCategoryId),
      symptoms: (item.symptoms || item.Symptoms || []).filter(Boolean)
    }))
    .filter((item) => item.secondaryName || item.symptoms.length);

  if (groups.length) return groups;

  return [
    {
      id: `${record.id}-default`,
      primaryName: primaryNameById(record.primaryCategoryId),
      secondaryName: secondaryNameById(record.secondaryCategoryId),
      symptoms: splitSymptoms(record.extraSymptoms)
    }
  ];
}

function mainSymptomGroup(record) {
  return symptomGroups(record)[0] || { primaryName: "--", secondaryName: "--", symptoms: [] };
}

function diagnosisImages(record) {
  if (!record) return [];
  return record.mediaAssets
    .filter((asset) => {
      const type = String(asset.type || asset.Type || "").toLowerCase();
      const url = asset.storageUrl || asset.StorageUrl || "";
      return Boolean(url) && ["screenshot", "image", "tongue", "face", "capture", "upload_image"].includes(type);
    })
    .map((asset, index) => ({
      id: asset.id || asset.Id || `${record.id}-image-${index}`,
      url: normalizeImageUrl(asset.storageUrl || asset.StorageUrl || ""),
      title: imageTitle(asset, index)
    }));
}

function normalizeImageUrl(value) {
  if (!value) return "";
  if (/^(https?:|data:)/i.test(value)) return value;
  if (value.startsWith("/")) return apiUrl(value);
  return value;
}

function imageTitle(asset, index) {
  const type = String(asset.type || asset.Type || "").toLowerCase();
  if (type.includes("tongue")) return "舌象照片";
  if (type.includes("face")) return "面部照片";
  return `图像资料 ${index + 1}`;
}

function planItems(record) {
  const plan = record?.plan || {};
  return plan.planItems || plan.PlanItems || [];
}

function planDays(record) {
  const plan = record?.plan || {};
  return Number(plan.days || plan.Days || 0);
}

function planTotal(record) {
  const plan = record?.plan || {};
  return Number(plan.totalPrice || plan.TotalPrice || 0);
}

function paymentStatus(record) {
  return record?.payment?.status || record?.payment?.Status || "";
}

function fulfillmentStatus(record) {
  return record?.fulfillment?.status || record?.fulfillment?.Status || "";
}

function recordStatusKey(record) {
  if (!record?.plan) return "no_plan";
  const pay = paymentStatus(record);
  const fulfillment = fulfillmentStatus(record);
  if (pay === "pending") return "pending_pay";
  if (pay === "closed" || pay === "refunded" || fulfillment === "closed") return "cancelled";
  if (fulfillment === "delivered" || fulfillment === "completed") return "completed";
  return "in_progress";
}

function recordStatusLabel(record) {
  return ({
    pending_pay: "待支付",
    in_progress: "调理中",
    completed: "已完成",
    no_plan: "未生成方案",
    cancelled: "已取消"
  }[recordStatusKey(record)] || "未生成方案");
}

function recordStatusTone(record) {
  return recordStatusKey(record);
}

function statusActionLabel(record) {
  const key = recordStatusKey(record);
  if (key === "pending_pay") return "去支付";
  if (key === "in_progress") return "跟踪调理";
  if (key === "completed") return "复诊记录";
  if (key === "no_plan") return "生成方案";
  if (key === "cancelled") return "重新诊断";
  return "查看详情";
}

function showPlaceholderAction(message) {
  setFeedback(message);
}

watch(diagnosisRecords, (records) => {
  if (!records.length) {
    selectedRecordId.value = "";
    return;
  }
  if (!records.some((item) => item.id === selectedRecordId.value)) {
    selectedRecordId.value = records[0].id;
  }
});

onMounted(refresh);
</script>

<template>
  <div class="diagnosis-modern-page">
    <section class="diagnosis-toolbar">
      <div class="diagnosis-search-box">
        <input v-model="search" placeholder="搜索姓名 / 手机号" @keyup.enter="handleSearch" />
        <span>⌕</span>
      </div>
      <button class="plain-tool-button" type="button">▣ 时间筛选</button>
      <button class="orange-tool-button" type="button" @click="showPlaceholderAction('新建诊断功能稍后接入')">＋ 新建诊断</button>
      <div class="admin-mini-profile">
        <span>{{ (admin?.name || admin?.Name || admin?.account || "张店长").slice(0, 1) }}</span>
        <strong>{{ admin?.name || admin?.Name || admin?.account || "张店长" }}</strong>
      </div>
    </section>

    <section class="diagnosis-workbench">
      <main class="diagnosis-list-panel">
        <nav class="diagnosis-status-tabs">
          <button
            v-for="tab in statusTabs"
            :key="tab.key"
            :class="{ active: statusFilter === tab.key }"
            type="button"
            @click="statusFilter = tab.key"
          >
            {{ tab.label }} <span>({{ tab.count }})</span>
          </button>
        </nav>

        <div class="diagnosis-filter-row">
          <label class="date-range">
            <span>诊断时间</span>
            <input v-model="startDate" type="date" />
            <i>-</i>
            <input v-model="endDate" type="date" />
          </label>
          <label>
            <span>调理方向</span>
            <select v-model="directionFilter">
              <option value="all">全部</option>
              <option v-for="item in directionOptions" :key="item.id" :value="item.id">{{ item.name }}</option>
            </select>
          </label>
          <label>
            <span>状态</span>
            <select v-model="statusFilter">
              <option value="all">全部</option>
              <option value="pending_pay">待支付</option>
              <option value="in_progress">调理中</option>
              <option value="completed">已完成</option>
              <option value="no_plan">未生成方案</option>
              <option value="cancelled">已取消</option>
            </select>
          </label>
          <label>
            <span>关键词</span>
            <input v-model="search" placeholder="搜索姓名 / 手机号" @keyup.enter="handleSearch" />
          </label>
          <button class="reset-button" type="button" @click="resetFilters">重置</button>
          <button class="query-button" type="button" :disabled="loading" @click="handleSearch">{{ loading ? "查询中" : "查询" }}</button>
        </div>

        <div v-if="feedback" class="diagnosis-feedback">{{ feedback }}</div>

        <div v-if="diagnosisRecords.length" class="diagnosis-record-list">
          <article
            v-for="item in diagnosisRecords"
            :key="item.id"
            class="diagnosis-record-card"
            :class="{ selected: selectedRecord?.id === item.id }"
            @click="selectRecord(item)"
          >
            <section class="diagnosis-member-cell">
              <div class="member-avatar">{{ item.memberName.slice(0, 1) }}</div>
              <div>
                <h3>{{ item.memberName }} <em v-if="memberAge(item)">{{ item.memberGender }} {{ memberAge(item) }}</em></h3>
                <p>{{ maskPhone(item.memberPhone) }}</p>
                <p>诊断时间：{{ formatDateTime(item.updatedAt) }}</p>
                <p>诊断编号：{{ item.sessionNo }}</p>
              </div>
            </section>

            <section class="diagnosis-direction-cell">
              <span>主调理方向</span>
              <strong><i>{{ mainSymptomGroup(item).primaryName.slice(0, 1) }}</i>{{ mainSymptomGroup(item).secondaryName }}</strong>
              <small>附加症状</small>
              <div>
                <em v-for="symptom in mainSymptomGroup(item).symptoms.slice(0, 3)" :key="`${item.id}-${symptom}`">{{ symptom }}</em>
                <em v-if="!mainSymptomGroup(item).symptoms.length">暂无</em>
              </div>
            </section>

            <section class="diagnosis-plan-cell">
              <span>方案周期</span>
              <strong>{{ planDays(item) || "--" }}天调理</strong>
              <span>方案总价</span>
              <strong>{{ item.plan ? formatCurrency(planTotal(item)) : "--" }}</strong>
            </section>

            <section class="diagnosis-status-cell">
              <span>状态</span>
              <strong :class="recordStatusTone(item)">{{ recordStatusLabel(item) }}</strong>
            </section>

            <section class="diagnosis-card-actions">
              <button type="button" @click.stop="selectRecord(item)">查看详情</button>
              <button type="button" class="primary-action" @click.stop="showPlaceholderAction(`${statusActionLabel(item)}功能稍后接入`)">{{ statusActionLabel(item) }}</button>
              <button type="button" @click.stop="selectRecord(item)">...</button>
            </section>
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
      </main>

      <aside class="diagnosis-detail-panel">
        <template v-if="selectedRecord">
          <section class="current-member-card">
            <div class="panel-mini-title">
              <span>当前选择</span>
              <em>ID: {{ selectedRecord.sessionNo }}</em>
            </div>
            <div class="current-member-row">
              <div class="member-avatar large">{{ selectedRecord.memberName.slice(0, 1) }}</div>
              <div>
                <h3>{{ selectedRecord.memberName }} <em v-if="memberAge(selectedRecord)">{{ selectedRecord.memberGender }} {{ memberAge(selectedRecord) }}</em></h3>
                <p>{{ maskPhone(selectedRecord.memberPhone) }}</p>
              </div>
            </div>
            <p>诊断时间：{{ formatDateTime(selectedRecord.updatedAt) }}</p>
          </section>

          <section class="side-card">
            <div class="side-card-head">
              <h4>图像资料</h4>
              <span>共 {{ diagnosisImages(selectedRecord).length }} 张</span>
            </div>
            <div v-if="diagnosisImages(selectedRecord).length" class="side-image-grid">
              <article v-for="image in diagnosisImages(selectedRecord).slice(0, 2)" :key="image.id">
                <img :src="image.url" :alt="image.title" />
                <span>{{ image.title }}</span>
              </article>
            </div>
            <div v-else class="side-empty">暂无图像资料</div>
          </section>

          <section class="side-card plan-side-card">
            <div class="side-card-head">
              <h4>当前方案（{{ planDays(selectedRecord) || "--" }}天调理）</h4>
              <span :class="recordStatusTone(selectedRecord)">{{ recordStatusLabel(selectedRecord) }}</span>
            </div>
            <div class="plan-side-grid">
              <div>
                <span>方案总价</span>
                <strong>{{ selectedRecord.plan ? formatCurrency(planTotal(selectedRecord)) : "--" }}</strong>
              </div>
              <div>
                <span>方案内容</span>
                <p v-for="(item, index) in planItems(selectedRecord).slice(0, 3)" :key="item.id || item.Id || index">
                  {{ item.productName || item.ProductName || `推荐产品 ${index + 1}` }} ×{{ item.quantity || item.Quantity || 1 }}
                </p>
                <p v-if="!planItems(selectedRecord).length">暂未生成方案</p>
              </div>
            </div>
          </section>

          <section class="side-card progress-card">
            <div class="side-card-head">
              <h4>调理进度</h4>
              <span>第 0 天 / 共 {{ planDays(selectedRecord) || "--" }} 天</span>
            </div>
            <div class="progress-dots">
              <i class="active"></i><i></i><i></i><i></i><i></i><i></i><i></i>
            </div>
            <div class="progress-labels"><span>开始</span><span>结束</span></div>
          </section>

          <section class="side-card note-side-card">
            <div class="side-card-head">
              <h4>备注信息</h4>
              <button type="button">编辑</button>
            </div>
            <p>{{ selectedRecord.consultantNotes || selectedRecord.otherIssues || "无备注信息" }}</p>
          </section>

          <div class="side-actions">
            <button type="button" @click="showPlaceholderAction('增加反馈记录功能稍后接入')">▣ 增加反馈记录</button>
            <button type="button" @click="showPlaceholderAction('打印健康档案功能稍后接入')">⇩ 打印健康档案</button>
          </div>
        </template>
        <div v-else class="side-empty full">请选择一条诊断记录</div>
      </aside>
    </section>
  </div>
</template>

<style scoped>
.diagnosis-modern-page {
  display: grid;
  gap: 16px;
  color: #281f19;
}

.diagnosis-toolbar {
  display: flex;
  justify-content: flex-end;
  align-items: center;
  gap: 16px;
  min-height: 52px;
}

.diagnosis-search-box {
  position: relative;
  width: 290px;
}

.diagnosis-search-box input,
.diagnosis-filter-row input,
.diagnosis-filter-row select {
  width: 100%;
  height: 42px;
  border: 1px solid #eadfd5;
  border-radius: 7px;
  padding: 0 36px 0 12px;
  background: #fff;
  color: #2a211b;
  font-size: 14px;
}

.diagnosis-search-box span {
  position: absolute;
  top: 8px;
  right: 12px;
  color: #8a7b70;
}

.plain-tool-button,
.orange-tool-button,
.reset-button,
.query-button,
.diagnosis-card-actions button,
.side-actions button {
  height: 42px;
  border: 0;
  border-radius: 8px;
  padding: 0 18px;
  font-size: 14px;
  font-weight: 900;
  cursor: pointer;
}

.plain-tool-button,
.reset-button {
  border: 1px solid #eadfd5;
  background: #fff;
  color: #46392f;
}

.orange-tool-button,
.query-button,
.diagnosis-card-actions .primary-action {
  background: linear-gradient(135deg, #ff7a2b, #f45116);
  color: #fff;
  box-shadow: 0 8px 16px rgba(244, 81, 22, 0.18);
}

.admin-mini-profile {
  display: flex;
  align-items: center;
  gap: 8px;
}

.admin-mini-profile span,
.member-avatar {
  display: grid;
  place-items: center;
  width: 40px;
  height: 40px;
  border-radius: 50%;
  background: linear-gradient(135deg, #ffe1cc, #bd7c3b);
  color: #7a350c;
  font-weight: 900;
}

.diagnosis-workbench {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 430px;
  gap: 18px;
  align-items: start;
}

.diagnosis-list-panel,
.diagnosis-detail-panel,
.side-card,
.current-member-card {
  border: 1px solid #f0e2d5;
  border-radius: 14px;
  background: #fff;
  box-shadow: 0 12px 30px rgba(84, 55, 34, 0.06);
}

.diagnosis-status-tabs {
  display: flex;
  gap: 46px;
  height: 64px;
  padding: 0 28px;
  align-items: center;
  border-bottom: 1px solid #f0e7df;
}

.diagnosis-status-tabs button {
  position: relative;
  border: 0;
  background: transparent;
  color: #6b5b50;
  font-size: 15px;
  font-weight: 900;
  cursor: pointer;
}

.diagnosis-status-tabs button.active {
  color: #ff5a1f;
}

.diagnosis-status-tabs button.active::after {
  content: "";
  position: absolute;
  right: 0;
  bottom: -22px;
  left: 0;
  height: 3px;
  border-radius: 999px;
  background: #ff5a1f;
}

.diagnosis-filter-row {
  display: grid;
  grid-template-columns: 260px 180px 160px minmax(200px, 1fr) 78px 82px;
  gap: 14px;
  padding: 18px 28px 20px;
  align-items: center;
}

.diagnosis-filter-row label {
  display: grid;
  grid-template-columns: auto minmax(0, 1fr);
  gap: 9px;
  align-items: center;
  color: #8b7b70;
  font-size: 13px;
  font-weight: 800;
}

.diagnosis-filter-row .date-range {
  grid-template-columns: auto 1fr auto 1fr;
}

.diagnosis-filter-row i {
  color: #a99b91;
  font-style: normal;
}

.diagnosis-feedback {
  margin: 0 28px 14px;
  padding: 10px 12px;
  border-radius: 8px;
  background: #fff7ed;
  color: #c2410c;
  font-weight: 800;
}

.diagnosis-record-list {
  display: grid;
  gap: 12px;
  padding: 0 0 12px;
}

.diagnosis-record-card {
  display: grid;
  grid-template-columns: 1.35fr 1.25fr 0.78fr 0.6fr 112px;
  gap: 18px;
  align-items: center;
  min-height: 146px;
  margin: 0 0;
  padding: 20px 28px;
  border-top: 1px solid #f0e7df;
  background: #fff;
  cursor: pointer;
}

.diagnosis-record-card.selected {
  margin: 0 12px;
  border: 1px solid #ffbc7c;
  border-radius: 10px;
  box-shadow: 0 10px 24px rgba(255, 112, 30, 0.08);
}

.diagnosis-member-cell {
  display: grid;
  grid-template-columns: 48px minmax(0, 1fr);
  gap: 14px;
  align-items: start;
}

.diagnosis-member-cell h3,
.current-member-row h3 {
  margin: 0 0 8px;
  color: #2a211b;
  font-size: 17px;
}

.diagnosis-member-cell h3 em,
.current-member-row h3 em {
  margin-left: 6px;
  padding: 3px 8px;
  border-radius: 999px;
  background: #ffe6e8;
  color: #e65768;
  font-size: 12px;
  font-style: normal;
}

.diagnosis-member-cell p,
.diagnosis-direction-cell span,
.diagnosis-direction-cell small,
.diagnosis-plan-cell span,
.current-member-card p,
.side-card span,
.side-card p {
  margin: 0 0 7px;
  color: #74665b;
  font-size: 13px;
  line-height: 1.55;
}

.diagnosis-direction-cell,
.diagnosis-plan-cell,
.diagnosis-status-cell {
  border-left: 1px solid #f0e7df;
  padding-left: 20px;
}

.diagnosis-direction-cell strong,
.diagnosis-plan-cell strong {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 10px;
  color: #241c17;
  font-size: 15px;
}

.diagnosis-direction-cell strong i {
  display: grid;
  place-items: center;
  width: 28px;
  height: 28px;
  border-radius: 50%;
  background: #dcfce7;
  color: #15803d;
  font-style: normal;
}

.diagnosis-direction-cell div {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}

.diagnosis-direction-cell em {
  padding: 5px 8px;
  border-radius: 999px;
  background: #f8f2ed;
  color: #7a5945;
  font-size: 12px;
  font-style: normal;
}

.diagnosis-status-cell strong,
.side-card-head > span {
  display: inline-flex;
  padding: 7px 10px;
  border-radius: 8px;
  font-size: 13px;
}

.diagnosis-status-cell strong.pending_pay,
.side-card-head > span.pending_pay { background: #fff2d8; color: #ff6a00; }
.diagnosis-status-cell strong.in_progress,
.side-card-head > span.in_progress { background: #dcfce7; color: #16a34a; }
.diagnosis-status-cell strong.completed,
.side-card-head > span.completed { background: #e8f7ed; color: #15803d; }
.diagnosis-status-cell strong.no_plan,
.side-card-head > span.no_plan { background: #fff0e8; color: #ff5a1f; }
.diagnosis-status-cell strong.cancelled,
.side-card-head > span.cancelled { background: #f3f4f6; color: #6b7280; }

.diagnosis-card-actions {
  display: grid;
  gap: 8px;
}

.diagnosis-card-actions button {
  border: 1px solid #eadfd5;
  background: #fff;
  color: #302720;
  box-shadow: none;
}

.diagnosis-detail-panel {
  position: sticky;
  top: 18px;
  display: grid;
  gap: 14px;
  padding: 16px;
}

.current-member-card,
.side-card {
  padding: 16px;
  box-shadow: none;
}

.panel-mini-title,
.side-card-head {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  align-items: center;
  margin-bottom: 14px;
}

.panel-mini-title span,
.side-card h4 {
  margin: 0;
  color: #4b3628;
  font-size: 15px;
  font-weight: 900;
}

.panel-mini-title em {
  color: #8b7b70;
  font-size: 13px;
  font-style: normal;
}

.current-member-row {
  display: grid;
  grid-template-columns: 56px minmax(0, 1fr);
  gap: 14px;
  align-items: center;
  margin-bottom: 12px;
}

.member-avatar.large {
  width: 54px;
  height: 54px;
  font-size: 20px;
}

.side-image-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
}

.side-image-grid article {
  overflow: hidden;
  border: 1px solid #f0e2d5;
  border-radius: 8px;
  background: #fff;
}

.side-image-grid img {
  display: block;
  width: 100%;
  aspect-ratio: 1 / 0.9;
  object-fit: cover;
}

.side-image-grid span {
  display: block;
  padding: 8px;
  text-align: center;
}

.side-empty {
  display: grid;
  place-items: center;
  min-height: 112px;
  border: 1px dashed #e8d9cc;
  border-radius: 10px;
  color: #8b7b70;
}

.side-empty.full {
  min-height: 320px;
}

.plan-side-grid {
  display: grid;
  grid-template-columns: 1fr 1.35fr;
  gap: 14px;
}

.plan-side-grid strong {
  display: block;
  margin-top: 8px;
  color: #241c17;
}

.progress-dots {
  display: flex;
  justify-content: space-between;
  padding: 14px 0;
}

.progress-dots i {
  width: 14px;
  height: 14px;
  border: 2px solid #d8d3ce;
  border-radius: 50%;
}

.progress-dots i.active {
  border-color: #ff6a00;
}

.progress-labels,
.side-actions {
  display: flex;
  justify-content: space-between;
  gap: 14px;
}

.side-card-head button {
  border: 0;
  background: transparent;
  color: #8b7b70;
}

.side-actions button {
  flex: 1;
  border: 1px solid #eadfd5;
  background: #fff;
  color: #4b3628;
}

.empty-box {
  display: grid;
  place-items: center;
  min-height: 160px;
  color: #8a7b70;
}

@media (max-width: 1480px) {
  .diagnosis-workbench {
    grid-template-columns: 1fr;
  }

  .diagnosis-detail-panel {
    position: static;
  }

  .diagnosis-filter-row {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }
}
</style>
