<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { apiUrl } from "../lib/api";
import RichTextEditor from "./RichTextEditor.vue";

const loading = ref(false);
const saving = ref(false);
const feedback = ref("");
const query = ref("");
const selectedPrimaryId = ref("");
const selectedSecondaryId = ref("");
const managementData = ref({ categories: [] });

const primaryForm = reactive({
  id: "",
  name: "",
  sortOrder: "",
  description: "",
  logoImageUrl: "",
  homeGroup: "common_disease",
  homeSectionId: "home-section-common",
  functionDescriptionEnabled: false,
  functionDescriptionHtml: "",
  active: true
});

const primaryHomeGroups = [
  { value: "viscera", label: "五脏六腑" },
  { value: "common_disease", label: "常见病症" },
  { value: "nodule_polyp", label: "结节息肉" }
];

const functionFontSizes = ["14px", "16px", "18px", "20px", "24px"];

const primaryDialog = reactive({
  open: false,
  mode: "create"
});

const secondaryForm = reactive({
  id: "",
  name: "",
  sortOrder: "",
  description: "",
  logoImageUrl: "",
  tongueImageUrl: "",
  tongueDescription: "",
  tongueImageIsUniqueDiagnosis: false,
  active: true
});

const secondaryDialog = reactive({
  open: false,
  mode: "create"
});

const commonForm = reactive({
  id: "",
  secondaryCategoryId: "",
  name: "",
  sortOrder: "",
  remark: "",
  isUniqueDiagnosis: false,
  active: true
});

const commonDialog = reactive({
  open: false,
  mode: "create"
});

const symptomForm = reactive({
  id: "",
  secondaryCategoryId: "",
  name: "",
  sortOrder: "",
  remark: "",
  active: true
});

const symptomDialog = reactive({
  open: false,
  mode: "create"
});

const solutionForm = reactive({
  id: "",
  productId: "",
  imageUrl: "",
  name: "",
  description: "",
  days: "",
  price: "",
  tagsText: "",
  sortOrder: "",
  active: true
});

const solutionDialog = reactive({
  open: false,
  mode: "create"
});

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

function clearFeedback() {
  feedback.value = "";
}

function formatCurrency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function normalizeCategories(rawCategories) {
  return (rawCategories || []).map((category) => ({
    id: category.id || category.Id,
    name: category.name || category.Name,
    sortOrder: Number(category.sortOrder || category.SortOrder || 0),
    description: category.description || category.Description || "",
    logoImageUrl: category.logoImageUrl || category.LogoImageUrl || "",
    homeGroup: normalizePrimaryHomeGroup(category.homeGroup || category.HomeGroup),
    homeSectionId: category.homeSectionId || category.HomeSectionId || "",
    functionDescriptionEnabled: typeof (category.functionDescriptionEnabled ?? category.FunctionDescriptionEnabled) === "boolean"
      ? (category.functionDescriptionEnabled ?? category.FunctionDescriptionEnabled)
      : false,
    functionDescriptionHtml: category.functionDescriptionHtml || category.FunctionDescriptionHtml || "",
    active: typeof (category.active ?? category.Active) === "boolean" ? (category.active ?? category.Active) : true,
    children: (category.children || category.Children || []).map((child) => ({
      id: child.id || child.Id,
      name: child.name || child.Name,
      sortOrder: Number(child.sortOrder || child.SortOrder || 0),
      description: child.description || child.Description || "",
      logoImageUrl: child.logoImageUrl || child.LogoImageUrl || "",
      tongueImageUrl: child.tongueImageUrl || child.TongueImageUrl || "",
      tongueDescription: child.tongueDescription || child.TongueDescription || "",
      tongueImageIsUniqueDiagnosis: Boolean(child.tongueImageIsUniqueDiagnosis ?? child.TongueImageIsUniqueDiagnosis),
      active: typeof (child.active ?? child.Active) === "boolean" ? (child.active ?? child.Active) : true,
      commonSymptoms: (child.commonSymptoms || child.CommonSymptoms || []).map((symptom) => ({
        id: symptom.id || symptom.Id,
        secondaryCategoryId: symptom.secondaryCategoryId || symptom.SecondaryCategoryId,
        name: symptom.name || symptom.Name,
        active: typeof (symptom.active ?? symptom.Active) === "boolean" ? (symptom.active ?? symptom.Active) : true,
        sortOrder: Number(symptom.sortOrder || symptom.SortOrder || 0),
        remark: symptom.remark || symptom.Remark || "",
        isUniqueDiagnosis: Boolean(symptom.isUniqueDiagnosis ?? symptom.IsUniqueDiagnosis)
      })),
      extraSymptoms: (child.extraSymptoms || child.ExtraSymptoms || []).map((symptom) => ({
        id: symptom.id || symptom.Id,
        secondaryCategoryId: symptom.secondaryCategoryId || symptom.SecondaryCategoryId,
        name: symptom.name || symptom.Name,
        active: typeof (symptom.active ?? symptom.Active) === "boolean" ? (symptom.active ?? symptom.Active) : true,
        sortOrder: Number(symptom.sortOrder || symptom.SortOrder || 0),
        remark: symptom.remark || symptom.Remark || ""
      })),
      teaSolutions: (child.teaSolutions || child.TeaSolutions || []).map((solution) => ({
        id: solution.id || solution.Id,
        secondaryCategoryId: solution.secondaryCategoryId || solution.SecondaryCategoryId,
        productId: solution.productId || solution.ProductId,
        imageUrl: solution.imageUrl || solution.ImageUrl || "",
        name: solution.name || solution.Name || "",
        description: solution.description || solution.Description || "",
        days: Number(solution.days ?? solution.Days ?? 0),
        price: Number(solution.price ?? solution.Price ?? 0),
        tags: solution.tags || solution.Tags || [],
        sortOrder: Number(solution.sortOrder ?? solution.SortOrder ?? 0),
        active: typeof (solution.active ?? solution.Active) === "boolean" ? (solution.active ?? solution.Active) : true
      }))
    }))
  }));
}

function normalizeHomeCategorySections(rawSections) {
  return (rawSections || []).map((section) => ({
    id: section.id || section.Id || "",
    code: section.code || section.Code || "",
    title: section.title || section.Title || "",
    subtitle: section.subtitle || section.Subtitle || "",
    moreLabel: section.moreLabel || section.MoreLabel || "查看更多",
    routeType: section.routeType || section.RouteType || "search",
    sortOrder: Number(section.sortOrder || section.SortOrder || 0),
    active: typeof (section.active ?? section.Active) === "boolean" ? (section.active ?? section.Active) : true
  })).filter((section) => section.id);
}

function normalizeTeaProductOptions(options) {
  return (options || []).map((item) => ({
    id: item.id || item.Id,
    name: item.name || item.Name || "",
    price: Number(item.price ?? item.Price ?? 0),
    primaryCategoryId: item.primaryCategoryId || item.PrimaryCategoryId || "",
    secondaryCategoryId: item.secondaryCategoryId || item.SecondaryCategoryId || ""
  })).filter((item) => item.id);
}

function resolveLogoImageUrl(value) {
  if (!value) return "";
  if (/^(https?:|data:)/i.test(value)) return value;
  return apiUrl(value);
}

function normalizePrimaryHomeGroup(value) {
  if (value === "viscera" || value === "common_disease" || value === "nodule_polyp") return value;
  return "common_disease";
}

function primaryHomeGroupLabel(value) {
  return primaryHomeGroups.find((item) => item.value === normalizePrimaryHomeGroup(value))?.label || "常见病症";
}

function homeSectionLabel(value, fallbackHomeGroup) {
  return homeCategorySections.value.find((item) => item.id === value)?.title || primaryHomeGroupLabel(fallbackHomeGroup);
}

const categories = computed(() => managementData.value.categories || []);
const homeCategorySections = computed(() => managementData.value.homeCategorySections || []);
const anyDialogOpen = computed(() => primaryDialog.open || secondaryDialog.open || commonDialog.open || symptomDialog.open || solutionDialog.open);

const selectedPrimary = computed(() => {
  return categories.value.find((item) => item.id === selectedPrimaryId.value) || categories.value[0] || null;
});

const secondaryCategories = computed(() => selectedPrimary.value?.children || []);

const selectedSecondary = computed(() => {
  return secondaryCategories.value.find((item) => item.id === selectedSecondaryId.value) || secondaryCategories.value[0] || null;
});

const commonSymptoms = computed(() => selectedSecondary.value?.commonSymptoms || []);
const extraSymptoms = computed(() => selectedSecondary.value?.extraSymptoms || []);
const teaSolutions = computed(() => selectedSecondary.value?.teaSolutions || []);
const teaProductOptions = computed(() => (managementData.value.teaProductOptions || [])
  .filter((item) => !selectedSecondary.value || item.secondaryCategoryId === selectedSecondary.value.id));
const functionDescriptionPreviewHtml = computed(() => sanitizeFunctionDescriptionHtml(primaryForm.functionDescriptionHtml));

async function refresh() {
  loading.value = true;
  try {
    const result = await api(
      `/api/admin/extra-symptoms?query=${encodeURIComponent(query.value.trim())}`
    );

    managementData.value = {
      categories: normalizeCategories(result.categories || result.Categories || []),
      homeCategorySections: normalizeHomeCategorySections(result.homeCategorySections || result.HomeCategorySections || []),
      teaProductOptions: normalizeTeaProductOptions(result.teaProductOptions || result.TeaProductOptions || [])
    };

    if (!selectedPrimaryId.value && categories.value[0]) {
      selectedPrimaryId.value = categories.value[0].id;
    }

    if (!selectedSecondaryId.value && secondaryCategories.value[0]) {
      selectedSecondaryId.value = secondaryCategories.value[0].id;
    }

    if (selectedPrimaryId.value && !categories.value.some((item) => item.id === selectedPrimaryId.value)) {
      selectedPrimaryId.value = categories.value[0]?.id || "";
    }

    if (selectedSecondaryId.value && !secondaryCategories.value.some((item) => item.id === selectedSecondaryId.value)) {
      selectedSecondaryId.value = secondaryCategories.value[0]?.id || "";
    }
  } finally {
    loading.value = false;
  }
}

function resetPrimaryForm() {
  primaryForm.id = "";
  primaryForm.name = "";
  primaryForm.sortOrder = "";
  primaryForm.description = "";
  primaryForm.logoImageUrl = "";
  primaryForm.homeGroup = "common_disease";
  primaryForm.homeSectionId = homeCategorySections.value[0]?.id || "home-section-common";
  primaryForm.functionDescriptionEnabled = false;
  primaryForm.functionDescriptionHtml = "";
  primaryForm.active = true;
}

function fillPrimaryForm(category) {
  primaryForm.id = category.id;
  primaryForm.name = category.name;
  primaryForm.sortOrder = String(category.sortOrder || "");
  primaryForm.description = category.description || "";
  primaryForm.logoImageUrl = category.logoImageUrl || "";
  primaryForm.homeGroup = normalizePrimaryHomeGroup(category.homeGroup);
  primaryForm.homeSectionId = category.homeSectionId || homeCategorySections.value[0]?.id || "home-section-common";
  primaryForm.functionDescriptionEnabled = category.functionDescriptionEnabled;
  primaryForm.functionDescriptionHtml = category.functionDescriptionHtml || "";
  primaryForm.active = category.active;
}

function openPrimaryCreateDialog() {
  clearFeedback();
  resetPrimaryForm();
  primaryDialog.mode = "create";
  primaryDialog.open = true;
}

function openPrimaryEditDialog(category) {
  clearFeedback();
  fillPrimaryForm(category);
  primaryDialog.mode = "edit";
  primaryDialog.open = true;
}

function closePrimaryDialog() {
  if (saving.value) return;
  primaryDialog.open = false;
  resetPrimaryForm();
}

function sanitizeFunctionDescriptionHtml(html) {
  if (!html) return "";

  const template = document.createElement("template");
  template.innerHTML = html;
  const allowedFontSizes = new Set(functionFontSizes);

  const walk = (node) => {
    if (node.nodeType === Node.TEXT_NODE) return;

    if (node.nodeType !== Node.ELEMENT_NODE) {
      node.remove();
      return;
    }

    const tag = node.tagName.toLowerCase();
    if (!["p", "br", "strong", "b", "span"].includes(tag)) {
      const text = document.createTextNode(node.textContent || "");
      node.replaceWith(text);
      return;
    }

    const originalFontSize = node.style?.fontSize || "";
    const originalFontWeight = node.style?.fontWeight || "";
    [...node.attributes].forEach((attribute) => node.removeAttribute(attribute.name));
    if (tag === "span") {
      const size = originalFontSize;
      const weight = originalFontWeight;
      if (allowedFontSizes.has(size)) node.style.fontSize = size;
      if (["600", "700", "800", "bold"].includes(weight)) node.style.fontWeight = weight === "bold" ? "700" : weight;
    }

    [...node.childNodes].forEach(walk);
  };

  [...template.content.childNodes].forEach(walk);
  return template.innerHTML.slice(0, 2000);
}

async function uploadAdminImageFile(file, type, label) {
  if (!file) return;

  if (!file.type.startsWith("image/")) {
    throw new Error(`请选择图片格式的${label}。`);
  }

  if (file.size > 5 * 1024 * 1024) {
    throw new Error(`${label}图片不能超过 5MB。`);
  }

  const formData = new FormData();
  formData.append("file", file);
  formData.append("type", type);

  const response = await fetch(apiUrl("/api/storage/admin/image"), {
    method: "POST",
    body: formData
  });
  const data = await response.json().catch(() => ({}));
  if (!response.ok) {
    throw new Error(data.message || data.Message || data.detail || data.title || `${label}上传失败`);
  }

  return data.url || data.Url || "";
}

async function handlePrimaryLogoChange(event) {
  const file = event.target.files?.[0];
  if (!file) return;

  saving.value = true;
  try {
    primaryForm.logoImageUrl = await uploadAdminImageFile(file, "category-logo", "Logo");
    if (primaryForm.id) {
      await api(`/api/admin/primary-categories/${primaryForm.id}`, {
        method: "PUT",
        body: JSON.stringify(buildPrimaryCategoryPayload())
      });
      await refresh();
      setFeedback("Logo 已上传并保存。");
    } else {
      setFeedback("Logo 已上传，请保存调理大类。");
    }
  } catch (error) {
    setFeedback(error.message || "Logo 上传失败，请稍后再试。");
  } finally {
    saving.value = false;
    event.target.value = "";
  }
}

function clearPrimaryLogo() {
  primaryForm.logoImageUrl = "";
}

function buildPrimaryCategoryPayload() {
  return {
    name: primaryForm.name,
    sortOrder: primaryForm.sortOrder ? Number(primaryForm.sortOrder) : null,
    description: primaryForm.description,
    logoImageUrl: primaryForm.logoImageUrl,
    homeGroup: primaryForm.homeGroup,
    homeSectionId: primaryForm.homeSectionId,
    functionDescriptionEnabled: primaryForm.functionDescriptionEnabled,
    functionDescriptionHtml: sanitizeFunctionDescriptionHtml(primaryForm.functionDescriptionHtml),
    active: primaryForm.active
  };
}

function resetSecondaryForm() {
  secondaryForm.id = "";
  secondaryForm.name = "";
  secondaryForm.sortOrder = "";
  secondaryForm.description = "";
  secondaryForm.logoImageUrl = "";
  secondaryForm.tongueImageUrl = "";
  secondaryForm.tongueDescription = "";
  secondaryForm.tongueImageIsUniqueDiagnosis = false;
  secondaryForm.active = true;
}

function fillSecondaryForm(child) {
  secondaryForm.id = child.id;
  secondaryForm.name = child.name;
  secondaryForm.sortOrder = String(child.sortOrder || "");
  secondaryForm.description = child.description || "";
  secondaryForm.logoImageUrl = child.logoImageUrl || "";
  secondaryForm.tongueImageUrl = child.tongueImageUrl || "";
  secondaryForm.tongueDescription = child.tongueDescription || "";
  secondaryForm.tongueImageIsUniqueDiagnosis = child.tongueImageIsUniqueDiagnosis;
  secondaryForm.active = child.active;
}

function handleSecondaryTongueImageChange(event) {
  const file = event.target.files?.[0];
  if (!file) return;

  saving.value = true;
  uploadAdminImageFile(file, "tongue-image", "舌象照片")
    .then((url) => {
      secondaryForm.tongueImageUrl = url;
      setFeedback("舌象照片已上传。");
    })
    .catch((error) => {
      setFeedback(error.message || "舌象照片上传失败，请稍后再试。");
    })
    .finally(() => {
      saving.value = false;
      event.target.value = "";
    });
}

function handleSecondaryLogoImageChange(event) {
  const file = event.target.files?.[0];
  if (!file) return;

  saving.value = true;
  uploadAdminImageFile(file, "secondary-category-logo", "二级分类图标")
    .then((url) => {
      secondaryForm.logoImageUrl = url;
      setFeedback("二级分类图标已上传。");
    })
    .catch((error) => {
      setFeedback(error.message || "二级分类图标上传失败，请稍后再试。");
    })
    .finally(() => {
      saving.value = false;
      event.target.value = "";
    });
}

function openSecondaryCreateDialog() {
  clearFeedback();
  resetSecondaryForm();
  secondaryDialog.mode = "create";
  secondaryDialog.open = true;
}

function openSecondaryEditDialog(child) {
  clearFeedback();
  fillSecondaryForm(child);
  secondaryDialog.mode = "edit";
  secondaryDialog.open = true;
}

function closeSecondaryDialog() {
  if (saving.value) return;
  secondaryDialog.open = false;
  resetSecondaryForm();
}

function resetCommonForm() {
  commonForm.id = "";
  commonForm.secondaryCategoryId = "";
  commonForm.name = "";
  commonForm.sortOrder = "";
  commonForm.remark = "";
  commonForm.isUniqueDiagnosis = false;
  commonForm.active = true;
}

function fillCommonForm(symptom) {
  commonForm.id = symptom.id;
  commonForm.secondaryCategoryId = symptom.secondaryCategoryId;
  commonForm.name = symptom.name;
  commonForm.sortOrder = String(symptom.sortOrder || "");
  commonForm.remark = symptom.remark || "";
  commonForm.isUniqueDiagnosis = symptom.isUniqueDiagnosis;
  commonForm.active = symptom.active;
}

function openCommonCreateDialog() {
  clearFeedback();
  resetCommonForm();
  commonForm.secondaryCategoryId = selectedSecondary.value?.id || "";
  commonDialog.mode = "create";
  commonDialog.open = true;
}

function openCommonEditDialog(symptom) {
  clearFeedback();
  fillCommonForm(symptom);
  commonDialog.mode = "edit";
  commonDialog.open = true;
}

function closeCommonDialog() {
  if (saving.value) return;
  commonDialog.open = false;
  resetCommonForm();
}

function resetSymptomForm() {
  symptomForm.id = "";
  symptomForm.secondaryCategoryId = "";
  symptomForm.name = "";
  symptomForm.sortOrder = "";
  symptomForm.remark = "";
  symptomForm.active = true;
}

function fillSymptomForm(symptom) {
  symptomForm.id = symptom.id;
  symptomForm.secondaryCategoryId = symptom.secondaryCategoryId;
  symptomForm.name = symptom.name;
  symptomForm.sortOrder = String(symptom.sortOrder || "");
  symptomForm.remark = symptom.remark || "";
  symptomForm.active = symptom.active;
}

function openSymptomCreateDialog() {
  clearFeedback();
  resetSymptomForm();
  symptomForm.secondaryCategoryId = selectedSecondary.value?.id || "";
  symptomDialog.mode = "create";
  symptomDialog.open = true;
}

function openSymptomEditDialog(symptom) {
  clearFeedback();
  fillSymptomForm(symptom);
  symptomDialog.mode = "edit";
  symptomDialog.open = true;
}

function closeSymptomDialog() {
  if (saving.value) return;
  symptomDialog.open = false;
  resetSymptomForm();
}

function resetSolutionForm() {
  solutionForm.id = "";
  solutionForm.productId = teaProductOptions.value[0]?.id || "";
  solutionForm.imageUrl = "";
  solutionForm.name = "";
  solutionForm.description = "";
  solutionForm.days = "";
  solutionForm.price = "";
  solutionForm.tagsText = "";
  solutionForm.sortOrder = "";
  solutionForm.active = true;
}

function fillSolutionForm(solution) {
  solutionForm.id = solution.id;
  solutionForm.productId = solution.productId || teaProductOptions.value[0]?.id || "";
  solutionForm.imageUrl = solution.imageUrl || "";
  solutionForm.name = solution.name || "";
  solutionForm.description = solution.description || "";
  solutionForm.days = String(solution.days || "");
  solutionForm.price = String(solution.price ?? "");
  solutionForm.tagsText = (solution.tags || []).join("、");
  solutionForm.sortOrder = String(solution.sortOrder || "");
  solutionForm.active = solution.active;
}

function openSolutionCreateDialog() {
  clearFeedback();
  resetSolutionForm();
  solutionDialog.mode = "create";
  solutionDialog.open = true;
}

function openSolutionEditDialog(solution) {
  clearFeedback();
  fillSolutionForm(solution);
  solutionDialog.mode = "edit";
  solutionDialog.open = true;
}

function closeSolutionDialog() {
  if (saving.value) return;
  solutionDialog.open = false;
  resetSolutionForm();
}

function buildSolutionPayload() {
  return {
    productId: solutionForm.productId,
    imageUrl: solutionForm.imageUrl,
    name: solutionForm.name,
    description: solutionForm.description,
    days: solutionForm.days ? Number(solutionForm.days) : null,
    price: solutionForm.price !== "" ? Number(solutionForm.price) : null,
    tags: solutionForm.tagsText
      .split(/[、，,\s/|]+/g)
      .map((item) => item.trim())
      .filter(Boolean),
    sortOrder: solutionForm.sortOrder ? Number(solutionForm.sortOrder) : null,
    active: solutionForm.active
  };
}

function solutionProductName(solution) {
  return teaProductOptions.value.find((item) => item.id === solution.productId)?.name || solution.productId || "未绑定";
}

async function handleSolutionImageChange(event) {
  const file = event.target.files?.[0];
  if (!file) return;

  saving.value = true;
  try {
    solutionForm.imageUrl = await uploadAdminImageFile(file, "tea-solution", "解决方案图片");
    setFeedback("解决方案图片已上传。");
  } catch (error) {
    setFeedback(error.message || "解决方案图片上传失败，请稍后再试。");
  } finally {
    saving.value = false;
    event.target.value = "";
  }
}

async function savePrimaryCategory() {
  if (!primaryForm.name.trim()) {
    setFeedback("请填写调理大类名称。");
    return;
  }

  saving.value = true;
  try {
    if (primaryForm.id) {
      await api(`/api/admin/primary-categories/${primaryForm.id}`, {
        method: "PUT",
        body: JSON.stringify(buildPrimaryCategoryPayload())
      });
      setFeedback("调理大类已更新。");
    } else {
      await api("/api/admin/primary-categories", {
        method: "POST",
        body: JSON.stringify(buildPrimaryCategoryPayload())
      });
      setFeedback("调理大类已新增。");
    }

    resetPrimaryForm();
    primaryDialog.open = false;
    await refresh();
  } finally {
    saving.value = false;
  }
}

async function togglePrimaryCategory(category) {
  saving.value = true;
  try {
    await api(`/api/admin/primary-categories/${category.id}/toggle`, {
      method: "POST",
      body: JSON.stringify({ active: !category.active })
    });
    await refresh();
    setFeedback(category.active ? "调理大类已停用。" : "调理大类已启用。");
  } finally {
    saving.value = false;
  }
}

async function deletePrimaryCategory(category) {
  saving.value = true;
  try {
    await api(`/api/admin/primary-categories/${category.id}`, { method: "DELETE" });
    if (selectedPrimaryId.value === category.id) {
      selectedPrimaryId.value = "";
      selectedSecondaryId.value = "";
    }
    resetPrimaryForm();
    primaryDialog.open = false;
    resetSecondaryForm();
    resetCommonForm();
    resetSymptomForm();
    resetSolutionForm();
    commonDialog.open = false;
    symptomDialog.open = false;
    solutionDialog.open = false;
    await refresh();
    setFeedback("调理大类已删除。");
  } finally {
    saving.value = false;
  }
}

async function saveSecondaryCategory() {
  if (!selectedPrimary.value) {
    setFeedback("请先选择调理大类。");
    return;
  }

  if (!secondaryForm.name.trim()) {
    setFeedback("请填写二级分类名称。");
    return;
  }

  saving.value = true;
  try {
    if (secondaryForm.id) {
      await api(`/api/admin/secondary-categories/${secondaryForm.id}`, {
        method: "PUT",
        body: JSON.stringify({
          primaryCategoryId: selectedPrimary.value.id,
          name: secondaryForm.name,
          sortOrder: secondaryForm.sortOrder ? Number(secondaryForm.sortOrder) : null,
          description: secondaryForm.description,
          logoImageUrl: secondaryForm.logoImageUrl,
          tongueImageUrl: secondaryForm.tongueImageUrl,
          tongueDescription: secondaryForm.tongueDescription,
          tongueImageIsUniqueDiagnosis: secondaryForm.tongueImageIsUniqueDiagnosis,
          active: secondaryForm.active
        })
      });
      setFeedback("二级分类已更新。");
    } else {
      await api(`/api/admin/primary-categories/${selectedPrimary.value.id}/secondary-categories`, {
        method: "POST",
        body: JSON.stringify({
          primaryCategoryId: selectedPrimary.value.id,
          name: secondaryForm.name,
          sortOrder: secondaryForm.sortOrder ? Number(secondaryForm.sortOrder) : null,
          description: secondaryForm.description,
          logoImageUrl: secondaryForm.logoImageUrl,
          tongueImageUrl: secondaryForm.tongueImageUrl,
          tongueDescription: secondaryForm.tongueDescription,
          tongueImageIsUniqueDiagnosis: secondaryForm.tongueImageIsUniqueDiagnosis,
          active: secondaryForm.active
        })
      });
      setFeedback("二级分类已新增。");
    }

    resetSecondaryForm();
    secondaryDialog.open = false;
    await refresh();
  } finally {
    saving.value = false;
  }
}

async function toggleSecondaryCategory(child) {
  saving.value = true;
  try {
    await api(`/api/admin/secondary-categories/${child.id}/toggle`, {
      method: "POST",
      body: JSON.stringify({ active: !child.active })
    });
    await refresh();
    setFeedback(child.active ? "二级分类已停用。" : "二级分类已启用。");
  } finally {
    saving.value = false;
  }
}

async function deleteSecondaryCategory(child) {
  saving.value = true;
  try {
    await api(`/api/admin/secondary-categories/${child.id}`, { method: "DELETE" });
    if (selectedSecondaryId.value === child.id) {
      selectedSecondaryId.value = "";
    }
    resetSecondaryForm();
    resetCommonForm();
    resetSymptomForm();
    commonDialog.open = false;
    symptomDialog.open = false;
    await refresh();
    setFeedback("二级分类已删除。");
  } catch (error) {
    setFeedback(error.message || "删除二级分类失败。");
  } finally {
    saving.value = false;
  }
}

async function saveCommonSymptom() {
  if (!selectedSecondary.value) {
    setFeedback("请先选择二级分类。");
    return;
  }

  if (!commonForm.name.trim()) {
    setFeedback("请填写常见症状名称。");
    return;
  }

  saving.value = true;
  try {
    const payload = {
      secondaryCategoryId: selectedSecondary.value.id,
      name: commonForm.name,
      sortOrder: commonForm.sortOrder ? Number(commonForm.sortOrder) : null,
      remark: commonForm.remark,
      isUniqueDiagnosis: commonForm.isUniqueDiagnosis,
      active: commonForm.active
    };

    if (commonForm.id) {
      await api(`/api/admin/common-symptoms/${commonForm.id}`, {
        method: "PUT",
        body: JSON.stringify(payload)
      });
      setFeedback("常见症状已更新。");
    } else {
      await api(`/api/admin/secondary-categories/${selectedSecondary.value.id}/common-symptoms`, {
        method: "POST",
        body: JSON.stringify(payload)
      });
      setFeedback("常见症状已新增。");
    }

    resetCommonForm();
    commonDialog.open = false;
    await refresh();
  } finally {
    saving.value = false;
  }
}

async function toggleCommonSymptom(symptom) {
  saving.value = true;
  try {
    await api(`/api/admin/common-symptoms/${symptom.id}/toggle`, {
      method: "POST",
      body: JSON.stringify({ active: !symptom.active })
    });
    await refresh();
    setFeedback(symptom.active ? "常见症状已停用。" : "常见症状已启用。");
  } finally {
    saving.value = false;
  }
}

async function deleteCommonSymptom(symptom) {
  saving.value = true;
  try {
    await api(`/api/admin/common-symptoms/${symptom.id}`, { method: "DELETE" });
    await refresh();
    setFeedback("常见症状已删除。");
  } finally {
    saving.value = false;
  }
}

async function saveExtraSymptom() {
  if (!selectedSecondary.value) {
    setFeedback("请先选择二级分类。");
    return;
  }

  if (!symptomForm.name.trim()) {
    setFeedback("请填写附加症状名称。");
    return;
  }

  saving.value = true;
  try {
    const payload = {
      secondaryCategoryId: selectedSecondary.value.id,
      name: symptomForm.name,
      sortOrder: symptomForm.sortOrder ? Number(symptomForm.sortOrder) : null,
      remark: symptomForm.remark,
      active: symptomForm.active
    };

    if (symptomForm.id) {
      await api(`/api/admin/extra-symptoms/${symptomForm.id}`, {
        method: "PUT",
        body: JSON.stringify(payload)
      });
      setFeedback("附加症状已更新。");
    } else {
      await api(`/api/admin/secondary-categories/${selectedSecondary.value.id}/extra-symptoms`, {
        method: "POST",
        body: JSON.stringify(payload)
      });
      setFeedback("附加症状已新增。");
    }

    resetSymptomForm();
    symptomDialog.open = false;
    await refresh();
  } finally {
    saving.value = false;
  }
}

async function toggleSymptom(symptom) {
  saving.value = true;
  try {
    await api(`/api/admin/extra-symptoms/${symptom.id}/toggle`, {
      method: "POST",
      body: JSON.stringify({ active: !symptom.active })
    });
    await refresh();
    setFeedback(symptom.active ? "附加症状已停用。" : "附加症状已启用。");
  } finally {
    saving.value = false;
  }
}

async function deleteSymptom(symptom) {
  saving.value = true;
  try {
    await api(`/api/admin/extra-symptoms/${symptom.id}`, { method: "DELETE" });
    await refresh();
    setFeedback("附加症状已删除。");
  } catch (error) {
    setFeedback(error.message || "删除附加症状失败。");
  } finally {
    saving.value = false;
  }
}

async function saveTeaSolution() {
  if (!selectedSecondary.value) {
    setFeedback("请先选择二级分类。");
    return;
  }

  if (!solutionForm.name.trim()) {
    setFeedback("请填写解决方案名称。");
    return;
  }

  if (!solutionForm.productId) {
    setFeedback("请选择对应主产品。");
    return;
  }

  saving.value = true;
  try {
    const payload = buildSolutionPayload();
    if (solutionForm.id) {
      await api(`/api/admin/tea-solutions/${solutionForm.id}`, {
        method: "PUT",
        body: JSON.stringify(payload)
      });
      setFeedback("解决方案已更新。");
    } else {
      await api(`/api/admin/secondary-categories/${selectedSecondary.value.id}/tea-solutions`, {
        method: "POST",
        body: JSON.stringify(payload)
      });
      setFeedback("解决方案已新增。");
    }

    resetSolutionForm();
    solutionDialog.open = false;
    await refresh();
  } finally {
    saving.value = false;
  }
}

async function toggleTeaSolution(solution) {
  saving.value = true;
  try {
    await api(`/api/admin/tea-solutions/${solution.id}/toggle`, {
      method: "POST",
      body: JSON.stringify({ active: !solution.active })
    });
    await refresh();
    setFeedback(solution.active ? "解决方案已停用。" : "解决方案已启用。");
  } finally {
    saving.value = false;
  }
}

async function deleteTeaSolution(solution) {
  saving.value = true;
  try {
    await api(`/api/admin/tea-solutions/${solution.id}`, { method: "DELETE" });
    await refresh();
    setFeedback("解决方案已删除。");
  } finally {
    saving.value = false;
  }
}

watch(selectedPrimaryId, (value) => {
  if (!value) return;
  if (!categories.value.some((item) => item.id === value)) {
    selectedPrimaryId.value = categories.value[0]?.id || "";
    return;
  }
  if (!secondaryCategories.value.some((item) => item.id === selectedSecondaryId.value)) {
    selectedSecondaryId.value = secondaryCategories.value[0]?.id || "";
  }
});

watch(selectedSecondaryId, () => {
  resetCommonForm();
  resetSymptomForm();
  resetSolutionForm();
  commonDialog.open = false;
  symptomDialog.open = false;
  solutionDialog.open = false;
});

onMounted(refresh);
</script>

<template>
  <div class="disease-page">
    <section class="hero-card">
      <div class="hero-copy">
        <div class="hero-kicker">病症管理</div>
        <h2>先管理调理大类，再维护二级分类与附加症状</h2>
        <p>后台按“调理大类 → 二级分类 → 附加症状”的结构维护数据。顾问端会根据当前选择的二级分类实时联动附加症状。</p>
      </div>

      <div class="hero-tools">
        <input v-model="query" placeholder="搜索调理大类、二级分类或附加症状名称" />
        <button class="ghost" :disabled="loading" @click="refresh">{{ loading ? "加载中..." : "刷新数据" }}</button>
      </div>

      <div v-if="feedback && !anyDialogOpen" class="feedback">{{ feedback }}</div>
    </section>

    <section class="primary-card">
      <div class="section-head">
        <div>
          <div class="section-kicker">调理大类管理</div>
          <h3>当前调理大类</h3>
        </div>
        <div class="head-actions">
          <span class="count-chip">{{ categories.length }} 个调理大类</span>
          <button class="primary" :disabled="saving" @click="openPrimaryCreateDialog">新增调理大类</button>
        </div>
      </div>

      <div class="primary-list">
        <article
          v-for="category in categories"
          :key="category.id"
          :class="['primary-item', { active: selectedPrimaryId === category.id }]"
          @click="selectedPrimaryId = category.id"
        >
          <div class="primary-item-head">
            <div class="primary-title-row">
              <div class="primary-logo-preview" :class="{ empty: !category.logoImageUrl }">
                <img v-if="category.logoImageUrl" :src="resolveLogoImageUrl(category.logoImageUrl)" :alt="category.name" />
                <span v-else>{{ category.name.slice(0, 1) }}</span>
              </div>
              <div>
              <div class="primary-name">{{ category.name }}</div>
              <div class="primary-meta">排序 {{ category.sortOrder }} · {{ category.active ? "已启用" : "已停用" }}</div>
              <div v-if="category.description" class="category-description">{{ category.description }}</div>
              <div class="home-group-chip">{{ homeSectionLabel(category.homeSectionId, category.homeGroup) }}</div>
              <div :class="['function-description-status', { enabled: category.functionDescriptionEnabled }]">
                {{ category.functionDescriptionEnabled ? "功能描述已启用" : "未启用功能描述" }}
              </div>
              </div>
            </div>
            <span :class="['status-chip', { inactive: !category.active }]">{{ category.children.length }} 个二级分类</span>
          </div>
          <div class="action-row compact-actions">
            <button class="ghost" :disabled="saving" @click.stop="openPrimaryEditDialog(category)">编辑</button>
            <button class="ghost" :disabled="saving" @click.stop="togglePrimaryCategory(category)">{{ category.active ? "停用" : "启用" }}</button>
            <button class="danger" :disabled="saving" @click.stop="deletePrimaryCategory(category)">删除</button>
          </div>
        </article>
      </div>
    </section>

    <div v-if="primaryDialog.open" class="dialog-mask" @click.self="closePrimaryDialog">
      <section class="dialog-card">
        <div class="dialog-head">
          <div>
            <div class="section-kicker">调理大类管理</div>
            <h3>{{ primaryDialog.mode === "edit" ? "编辑调理大类" : "新增调理大类" }}</h3>
            <p>调理大类用于承载二级分类和附加症状，顾问端会同步使用启用中的分类。</p>
          </div>
          <button class="ghost" :disabled="saving" @click="closePrimaryDialog">关闭</button>
        </div>
        <div v-if="feedback" class="feedback dialog-feedback">{{ feedback }}</div>

        <div class="form-grid compact">
          <label>
            <span>调理大类名称</span>
            <input v-model="primaryForm.name" placeholder="例如：脾胃调理" />
          </label>
          <label>
            <span>排序</span>
            <input v-model="primaryForm.sortOrder" type="number" min="1" placeholder="默认追加到最后" />
          </label>
          <label class="wide">
            <span>一句话描述</span>
            <input v-model="primaryForm.description" maxlength="200" placeholder="可为空，例如：适合脾胃虚弱、消化不佳等调理方向" />
          </label>
          <div class="wide logo-upload-field">
            <div class="field-title">图片 Logo</div>
            <div class="logo-upload-row">
              <div class="primary-logo-preview large" :class="{ empty: !primaryForm.logoImageUrl }">
                <img v-if="primaryForm.logoImageUrl" :src="resolveLogoImageUrl(primaryForm.logoImageUrl)" alt="调理大类 Logo" />
                <span v-else>图</span>
              </div>
              <div class="logo-upload-actions">
                <label class="ghost upload-button">
                  <input type="file" accept="image/*" @change="handlePrimaryLogoChange" />
                  <span>上传 Logo</span>
                </label>
                <button type="button" class="ghost small" :disabled="!primaryForm.logoImageUrl" @click="clearPrimaryLogo">清空 Logo</button>
                <p>支持 PNG/JPG/WebP/GIF，单张不超过 2MB，保存后会员首页会优先展示。</p>
              </div>
            </div>
          </div>
          <div class="wide">
            <div class="field-title">首页分区归属</div>
            <div class="segmented-options">
              <label v-for="section in homeCategorySections" :key="section.id" :class="{ active: primaryForm.homeSectionId === section.id }">
                <input v-model="primaryForm.homeSectionId" type="radio" :value="section.id" />
                <span>{{ section.title }}</span>
              </label>
            </div>
          </div>
          <label class="toggle-row wide">
            <span>启用状态</span>
            <input v-model="primaryForm.active" type="checkbox" />
          </label>
          <label class="toggle-row wide">
            <span>是否启用功能描述</span>
            <input v-model="primaryForm.functionDescriptionEnabled" type="checkbox" />
          </label>
          <div class="wide function-editor">
            <div class="field-title">功能描述</div>
            <RichTextEditor
              v-model="primaryForm.functionDescriptionHtml"
              :height="260"
              mode="default"
              placeholder="可为空，用于会员端展示该调理大类的功能说明..."
            />
            <div class="rich-editor-hint">保存时后端会清洗危险标签，会员端只展示安全 HTML。</div>
            <div class="rich-preview">
              <span>预览</span>
              <div v-if="functionDescriptionPreviewHtml" v-html="functionDescriptionPreviewHtml"></div>
              <p v-else>暂无功能描述。</p>
            </div>
          </div>
        </div>

        <div class="dialog-actions">
          <button class="ghost" :disabled="saving" @click="closePrimaryDialog">取消</button>
          <button class="primary" :disabled="saving" @click="savePrimaryCategory">
            {{ primaryForm.id ? "保存调理大类" : "新增调理大类" }}
          </button>
        </div>
      </section>
    </div>

    <section class="workspace">
      <section class="secondary-panel">
        <div class="section-head">
          <div>
            <div class="section-kicker">二级分类管理</div>
            <h3>{{ selectedPrimary?.name || "请选择调理大类" }}</h3>
          </div>
          <div class="head-actions">
            <span class="count-chip">{{ secondaryCategories.length }} 个二级分类</span>
            <button class="primary" :disabled="saving || !selectedPrimary" @click="openSecondaryCreateDialog">新增二级分类</button>
          </div>
        </div>

        <div class="secondary-list">
          <article
            v-for="child in secondaryCategories"
            :key="child.id"
            :class="['secondary-card', { active: selectedSecondaryId === child.id }]"
            @click="selectedSecondaryId = child.id"
          >
            <div class="secondary-card-head">
            <div>
              <div class="secondary-name">{{ child.name }}</div>
              <div class="secondary-meta">排序 {{ child.sortOrder }} · {{ child.active ? "已启用" : "已停用" }}</div>
              <div v-if="child.description" class="category-description">{{ child.description }}</div>
              <div v-if="child.logoImageUrl" class="category-description">已配置类型图标</div>
              <div v-if="child.tongueImageUrl || child.tongueDescription" class="category-description">已配置舌象提醒</div>
              <div v-if="child.tongueImageIsUniqueDiagnosis" class="diagnosis-flag-chip">舌图选中即确诊</div>
            </div>
              <div class="count-stack">
                <span :class="['status-chip', { inactive: !child.active }]">{{ child.commonSymptoms.length }} 个常见症状</span>
                <span :class="['status-chip', { inactive: !child.active }]">{{ child.extraSymptoms.length }} 个附加症状</span>
              </div>
            </div>
            <div class="action-row compact-actions">
              <button class="ghost" :disabled="saving" @click.stop="openSecondaryEditDialog(child)">编辑</button>
              <button class="ghost" :disabled="saving" @click.stop="toggleSecondaryCategory(child)">{{ child.active ? "停用" : "启用" }}</button>
              <button class="danger" :disabled="saving" @click.stop="deleteSecondaryCategory(child)">删除</button>
            </div>
          </article>

          <div v-if="!secondaryCategories.length" class="empty-state">当前调理大类下暂无二级分类</div>
        </div>
      </section>

      <section class="symptom-panel">
        <div class="section-head">
          <div>
            <div class="section-kicker">常见症状管理</div>
            <h3>{{ selectedSecondary?.name || "请选择二级分类" }}</h3>
            <p>常见症状仅作为顾问端辨证参考提示，不参与提交、推荐匹配或订单计算。</p>
          </div>
          <div class="head-actions">
            <span class="count-chip">{{ commonSymptoms.length }} 条常见症状</span>
            <button class="primary" :disabled="saving || !selectedSecondary" @click="openCommonCreateDialog">新增常见症状</button>
          </div>
        </div>

        <div class="symptom-list">
          <article v-for="symptom in commonSymptoms" :key="symptom.id" class="symptom-card common-card">
            <div class="symptom-head">
              <div>
                <div class="symptom-name">{{ symptom.name }}</div>
                <div class="symptom-meta">排序 {{ symptom.sortOrder }} · {{ symptom.active ? "已启用" : "已停用" }}</div>
              </div>
              <div class="chip-stack">
                <span v-if="symptom.isUniqueDiagnosis" class="diagnosis-flag-chip">选中即确诊</span>
                <span :class="['status-chip', { inactive: !symptom.active }]">{{ symptom.active ? "顾问端展示" : "已停用" }}</span>
              </div>
            </div>
            <div class="symptom-remark">{{ symptom.remark || "暂无备注" }}</div>
            <div class="action-row">
              <button class="ghost" :disabled="saving" @click="openCommonEditDialog(symptom)">编辑</button>
              <button class="ghost" :disabled="saving" @click="toggleCommonSymptom(symptom)">{{ symptom.active ? "停用" : "启用" }}</button>
              <button class="danger" :disabled="saving" @click="deleteCommonSymptom(symptom)">删除</button>
            </div>
          </article>

          <div v-if="!commonSymptoms.length" class="empty-state">当前二级分类下暂无常见症状</div>
        </div>
      </section>

      <section class="symptom-panel">
        <div class="section-head">
          <div>
            <div class="section-kicker">附加症状管理</div>
            <h3>{{ selectedSecondary?.name || "请选择二级分类" }}</h3>
            <p>附加症状跟随当前二级分类维护，顾问端会按这里的配置进行多选联动。</p>
          </div>
          <div class="head-actions">
            <span class="count-chip">{{ extraSymptoms.length }} 条附加症状</span>
            <button class="primary" :disabled="saving || !selectedSecondary" @click="openSymptomCreateDialog">新增附加症状</button>
          </div>
        </div>

        <div class="symptom-list">
          <article v-for="symptom in extraSymptoms" :key="symptom.id" class="symptom-card">
            <div class="symptom-head">
              <div>
                <div class="symptom-name">{{ symptom.name }}</div>
                <div class="symptom-meta">排序 {{ symptom.sortOrder }} · {{ symptom.active ? "已启用" : "已停用" }}</div>
              </div>
              <span :class="['status-chip', { inactive: !symptom.active }]">{{ symptom.active ? "启用中" : "已停用" }}</span>
            </div>
            <div class="symptom-remark">{{ symptom.remark || "暂无备注" }}</div>
            <div class="action-row">
              <button class="ghost" :disabled="saving" @click="openSymptomEditDialog(symptom)">编辑</button>
              <button class="ghost" :disabled="saving" @click="toggleSymptom(symptom)">{{ symptom.active ? "停用" : "启用" }}</button>
              <button class="danger" :disabled="saving" @click="deleteSymptom(symptom)">删除</button>
            </div>
          </article>

          <div v-if="!extraSymptoms.length" class="empty-state">当前二级分类下暂无附加症状</div>
        </div>
      </section>

      <section class="symptom-panel">
        <div class="section-head">
          <div>
            <div class="section-kicker">解决方案模块</div>
            <h3>{{ selectedSecondary?.name || "请选择二级分类" }}</h3>
            <p>会员端搜索详情页展示这里配置的调理方案，点击后进入对应茶饮定制详情页。</p>
          </div>
          <div class="head-actions">
            <span class="count-chip">{{ teaSolutions.length }} 个方案</span>
            <button class="primary" :disabled="saving || !selectedSecondary || !teaProductOptions.length" @click="openSolutionCreateDialog">新增解决方案</button>
          </div>
        </div>

        <div class="symptom-list solution-list">
          <article v-for="solution in teaSolutions" :key="solution.id" class="symptom-card solution-card">
            <div class="solution-row">
              <div class="solution-thumb" :class="{ empty: !solution.imageUrl }">
                <img v-if="solution.imageUrl" :src="resolveLogoImageUrl(solution.imageUrl)" :alt="solution.name" />
                <span v-else>{{ solution.name?.slice(0, 1) || "方" }}</span>
              </div>
              <div class="solution-main">
                <div class="symptom-head">
                  <div>
                    <div class="symptom-name">{{ solution.name }}</div>
                    <div class="symptom-meta">{{ solution.days }} 天 · {{ formatCurrency(solution.price) }} · 排序 {{ solution.sortOrder }}</div>
                  </div>
                  <span :class="['status-chip', { inactive: !solution.active }]">{{ solution.active ? "启用中" : "已停用" }}</span>
                </div>
                <div class="symptom-remark">{{ solution.description || "暂无描述" }}</div>
                <div class="solution-tags">
                  <span v-for="tag in solution.tags" :key="tag">{{ tag }}</span>
                  <em>对应产品：{{ solutionProductName(solution) }}</em>
                </div>
              </div>
            </div>
            <div class="action-row">
              <button class="ghost" :disabled="saving" @click="openSolutionEditDialog(solution)">编辑</button>
              <button class="ghost" :disabled="saving" @click="toggleTeaSolution(solution)">{{ solution.active ? "停用" : "启用" }}</button>
              <button class="danger" :disabled="saving" @click="deleteTeaSolution(solution)">删除</button>
            </div>
          </article>

          <div v-if="!teaSolutions.length" class="empty-state">
            {{ teaProductOptions.length ? "当前二级分类下暂无解决方案" : "当前二级分类下暂无可绑定的药膳茶饮主产品，请先到产品管理创建主品。" }}
          </div>
        </div>
      </section>
    </section>

    <div v-if="commonDialog.open" class="dialog-mask" @click.self="closeCommonDialog">
      <section class="dialog-card">
        <div class="dialog-head">
          <div>
            <div class="section-kicker">常见症状管理</div>
            <h3>{{ commonDialog.mode === "edit" ? "编辑常见症状" : "新增常见症状" }}</h3>
            <p>所属二级分类：{{ selectedSecondary?.name || "未选择" }}</p>
          </div>
          <button class="ghost" :disabled="saving" @click="closeCommonDialog">关闭</button>
        </div>
        <div v-if="feedback" class="feedback dialog-feedback">{{ feedback }}</div>

        <div class="form-grid compact">
          <label>
            <span>常见症状名称</span>
            <input v-model="commonForm.name" placeholder="例如：胃脘隐痛" />
          </label>
          <label>
            <span>排序</span>
            <input v-model="commonForm.sortOrder" type="number" min="1" placeholder="默认追加到最后" />
          </label>
          <label class="wide">
            <span>备注</span>
            <input v-model="commonForm.remark" placeholder="仅后台维护使用，顾问端不直接显示" />
          </label>
          <label class="toggle-row wide">
            <span>选中即确诊</span>
            <input v-model="commonForm.isUniqueDiagnosis" type="checkbox" />
          </label>
          <label class="toggle-row wide">
            <span>启用状态</span>
            <input v-model="commonForm.active" type="checkbox" />
          </label>
        </div>

        <div class="dialog-actions">
          <button class="ghost" :disabled="saving" @click="closeCommonDialog">取消</button>
          <button class="primary" :disabled="saving || !selectedSecondary" @click="saveCommonSymptom">
            {{ commonForm.id ? "保存常见症状" : "新增常见症状" }}
          </button>
        </div>
      </section>
    </div>

    <div v-if="symptomDialog.open" class="dialog-mask" @click.self="closeSymptomDialog">
      <section class="dialog-card">
        <div class="dialog-head">
          <div>
            <div class="section-kicker">附加症状管理</div>
            <h3>{{ symptomDialog.mode === "edit" ? "编辑附加症状" : "新增附加症状" }}</h3>
            <p>所属二级分类：{{ selectedSecondary?.name || "未选择" }}</p>
          </div>
          <button class="ghost" :disabled="saving" @click="closeSymptomDialog">关闭</button>
        </div>
        <div v-if="feedback" class="feedback dialog-feedback">{{ feedback }}</div>

        <div class="form-grid compact">
          <label>
            <span>附加症状名称</span>
            <input v-model="symptomForm.name" placeholder="例如：饭后困倦" />
          </label>
          <label>
            <span>排序</span>
            <input v-model="symptomForm.sortOrder" type="number" min="1" placeholder="默认追加到最后" />
          </label>
          <label class="wide">
            <span>备注</span>
            <input v-model="symptomForm.remark" placeholder="仅后台维护使用，顾问端不直接显示" />
          </label>
          <label class="toggle-row wide">
            <span>启用状态</span>
            <input v-model="symptomForm.active" type="checkbox" />
          </label>
        </div>

        <div class="dialog-actions">
          <button class="ghost" :disabled="saving" @click="closeSymptomDialog">取消</button>
          <button class="primary" :disabled="saving || !selectedSecondary" @click="saveExtraSymptom">
            {{ symptomForm.id ? "保存附加症状" : "新增附加症状" }}
          </button>
        </div>
      </section>
    </div>

    <div v-if="solutionDialog.open" class="dialog-mask" @click.self="closeSolutionDialog">
      <section class="dialog-card">
        <div class="dialog-head">
          <div>
            <div class="section-kicker">解决方案模块</div>
            <h3>{{ solutionDialog.mode === "edit" ? "编辑解决方案" : "新增解决方案" }}</h3>
            <p>所属二级分类：{{ selectedSecondary?.name || "未选择" }}</p>
          </div>
          <button class="ghost" :disabled="saving" @click="closeSolutionDialog">关闭</button>
        </div>
        <div v-if="feedback" class="feedback dialog-feedback">{{ feedback }}</div>

        <div class="form-grid compact">
          <div class="wide logo-upload-field">
            <div class="field-title">解决方案图片</div>
            <div class="logo-upload-row">
              <div class="solution-preview" :class="{ empty: !solutionForm.imageUrl }">
                <img v-if="solutionForm.imageUrl" :src="resolveLogoImageUrl(solutionForm.imageUrl)" alt="解决方案图片" />
                <span v-else>图</span>
              </div>
              <div class="logo-upload-actions">
                <label class="ghost upload-button">
                  <input type="file" accept="image/*" @change="handleSolutionImageChange" />
                  <span>上传图片</span>
                </label>
                <button type="button" class="ghost small" :disabled="!solutionForm.imageUrl" @click="solutionForm.imageUrl = ''">清空图片</button>
                <p>建议使用茶饮或方案展示图，会员端卡片会优先展示。</p>
              </div>
            </div>
          </div>
          <label>
            <span>解决方案名称</span>
            <input v-model="solutionForm.name" placeholder="例如：10天巩固方案" />
          </label>
          <label>
            <span>对应主产品</span>
            <select v-model="solutionForm.productId">
              <option value="">请选择主产品</option>
              <option v-for="product in teaProductOptions" :key="product.id" :value="product.id">
                {{ product.name }} · {{ formatCurrency(product.price) }}
              </option>
            </select>
          </label>
          <label>
            <span>天数</span>
            <input v-model="solutionForm.days" type="number" min="1" max="365" placeholder="例如：10" />
          </label>
          <label>
            <span>解决方案价格</span>
            <input v-model="solutionForm.price" type="number" min="0" step="0.01" placeholder="例如：570" />
          </label>
          <label>
            <span>排序</span>
            <input v-model="solutionForm.sortOrder" type="number" min="1" placeholder="默认追加到最后" />
          </label>
          <label>
            <span>标签</span>
            <input v-model="solutionForm.tagsText" placeholder="例如：推荐方案、主推方案" />
          </label>
          <label class="wide">
            <span>解决方案描述</span>
            <textarea v-model="solutionForm.description" maxlength="300" rows="3" placeholder="说明该周期适合的人群、节奏或阶段目标。"></textarea>
          </label>
          <label class="toggle-row wide">
            <span>启用状态</span>
            <input v-model="solutionForm.active" type="checkbox" />
          </label>
        </div>

        <div class="dialog-actions">
          <button class="ghost" :disabled="saving" @click="closeSolutionDialog">取消</button>
          <button class="primary" :disabled="saving || !selectedSecondary" @click="saveTeaSolution">
            {{ solutionForm.id ? "保存解决方案" : "新增解决方案" }}
          </button>
        </div>
      </section>
    </div>

    <div v-if="secondaryDialog.open" class="dialog-mask" @click.self="closeSecondaryDialog">
      <section class="dialog-card">
        <div class="dialog-head">
          <div>
            <div class="section-kicker">二级分类管理</div>
            <h3>{{ secondaryDialog.mode === "edit" ? "编辑二级分类" : "新增二级分类" }}</h3>
            <p>所属调理大类：{{ selectedPrimary?.name || "未选择" }}</p>
          </div>
          <button class="ghost" :disabled="saving" @click="closeSecondaryDialog">关闭</button>
        </div>
        <div v-if="feedback" class="feedback dialog-feedback">{{ feedback }}</div>

        <div class="form-grid compact">
          <label>
            <span>二级分类名称</span>
            <input v-model="secondaryForm.name" placeholder="例如：脾胃虚弱" />
          </label>
          <label>
            <span>排序</span>
            <input v-model="secondaryForm.sortOrder" type="number" min="1" placeholder="默认追加到最后" />
          </label>
          <label class="wide">
            <span>一句话描述</span>
            <input v-model="secondaryForm.description" maxlength="200" placeholder="可为空，例如：饭后困倦、胃口差、腹胀等常见表现" />
          </label>
          <label class="wide">
            <span>类型图标</span>
            <div class="tongue-upload-box">
              <div v-if="secondaryForm.logoImageUrl" class="tongue-preview">
                <img :src="resolveLogoImageUrl(secondaryForm.logoImageUrl)" alt="类型图标预览" />
                <button class="danger" type="button" @click="secondaryForm.logoImageUrl = ''">删除图标</button>
              </div>
              <label v-else class="tongue-upload-button">
                <input type="file" accept="image/*" @change="handleSecondaryLogoImageChange" />
                <span>上传类型图标</span>
              </label>
            </div>
          </label>
          <label class="wide">
            <span>舌象照片</span>
            <div class="tongue-upload-box">
              <div v-if="secondaryForm.tongueImageUrl" class="tongue-preview">
                <img :src="secondaryForm.tongueImageUrl" alt="舌象照片预览" />
                <button class="danger" type="button" @click="secondaryForm.tongueImageUrl = ''">删除照片</button>
              </div>
              <label v-else class="tongue-upload-button">
                <input type="file" accept="image/*" @change="handleSecondaryTongueImageChange" />
                <span>上传舌象照片</span>
              </label>
            </div>
          </label>
          <label class="toggle-row wide">
            <span>舌图选中即确诊</span>
            <input v-model="secondaryForm.tongueImageIsUniqueDiagnosis" type="checkbox" />
          </label>
          <label class="wide">
            <span>舌象描述</span>
            <textarea v-model="secondaryForm.tongueDescription" maxlength="500" rows="4" placeholder="可为空，例如：舌质淡、苔薄白，提示脾胃虚弱时可重点观察。"></textarea>
          </label>
          <label class="toggle-row wide">
            <span>启用状态</span>
            <input v-model="secondaryForm.active" type="checkbox" />
          </label>
        </div>

        <div class="dialog-actions">
          <button class="ghost" :disabled="saving" @click="closeSecondaryDialog">取消</button>
          <button class="primary" :disabled="saving || !selectedPrimary" @click="saveSecondaryCategory">
            {{ secondaryForm.id ? "保存二级分类" : "新增二级分类" }}
          </button>
        </div>
      </section>
    </div>
  </div>
</template>

<style scoped>
.disease-page,
.workspace,
.primary-list,
.secondary-list,
.symptom-list,
.form-grid {
  display: grid;
  gap: 18px;
}

.solution-row {
  display: grid;
  grid-template-columns: 110px minmax(0, 1fr);
  gap: 16px;
  align-items: start;
}

.solution-thumb,
.solution-preview {
  width: 110px;
  aspect-ratio: 4 / 3;
  border-radius: 18px;
  overflow: hidden;
  display: grid;
  place-items: center;
  background: linear-gradient(135deg, #fff7ed, #fed7aa);
  color: #9a3412;
  font-weight: 900;
}

.solution-preview {
  width: 150px;
}

.solution-thumb img,
.solution-preview img {
  width: 100%;
  height: 100%;
  object-fit: cover;
}

.solution-main {
  min-width: 0;
}

.solution-tags {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-top: 10px;
  align-items: center;
}

.solution-tags span {
  border-radius: 999px;
  padding: 5px 10px;
  background: #fff7ed;
  color: #c2410c;
  font-weight: 800;
}

.solution-tags em {
  color: #64748b;
  font-style: normal;
  font-size: 13px;
}

.hero-card,
.primary-card,
.primary-item,
.secondary-panel,
.symptom-panel,
.editor-card,
.secondary-card,
.symptom-card {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.94);
  border: 1px solid rgba(148, 163, 184, 0.14);
  box-shadow: 0 18px 36px rgba(15, 23, 42, 0.08);
}

.hero-card,
.primary-card,
.primary-item,
.secondary-panel,
.symptom-panel,
.editor-card,
.secondary-card,
.symptom-card {
  padding: 22px;
}

.hero-card {
  background:
    radial-gradient(circle at top right, rgba(16, 185, 129, 0.08), transparent 30%),
    linear-gradient(160deg, rgba(255, 255, 255, 0.96), rgba(248, 250, 252, 0.96));
}

.hero-kicker,
.section-kicker,
.editor-title {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.hero-card h2,
.section-head h3 {
  margin: 8px 0 10px;
  color: #0f172a;
}

.hero-card h2 {
  font-size: 30px;
}

.hero-card p,
.section-head p,
.primary-meta,
.secondary-meta,
.category-description,
.symptom-meta,
.symptom-remark,
.feedback,
.empty-state {
  color: #64748b;
  line-height: 1.7;
}

.hero-tools {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto;
  gap: 14px;
}

.secondary-panel,
.symptom-panel,
.editor-card,
.primary-item,
.secondary-card,
.symptom-card {
  display: grid;
  gap: 16px;
}

.workspace {
  grid-template-columns: 420px minmax(0, 1fr);
  align-items: start;
}

.secondary-panel {
  grid-row: span 2;
}

.section-head,
.primary-item-head,
.secondary-card-head,
.symptom-head,
.action-row {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.head-actions {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 10px;
  flex-wrap: wrap;
}

.count-stack {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: 8px;
}

.chip-stack {
  display: flex;
  align-items: flex-start;
  justify-content: flex-end;
  gap: 8px;
  flex-wrap: wrap;
}

.diagnosis-flag-chip {
  display: inline-flex;
  align-items: center;
  min-height: 28px;
  width: fit-content;
  padding: 0 10px;
  border-radius: 999px;
  background: #fff7ed;
  color: #ea580c;
  font-size: 12px;
  font-weight: 800;
  border: 1px solid rgba(251, 146, 60, 0.32);
}

.compact-actions {
  justify-content: flex-start;
}

button,
input {
  border-radius: 16px;
}

button {
  border: none;
  cursor: pointer;
  min-height: 46px;
  padding: 0 16px;
  font-size: 15px;
  font-weight: 800;
  transition: 0.2s ease;
}

button:hover {
  transform: translateY(-1px);
}

.ghost,
.danger {
  background: #f8fafc;
  border: 1px solid #dbe2ea;
  color: #334155;
}

.primary {
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
  box-shadow: 0 14px 24px rgba(16, 185, 129, 0.18);
}

.danger {
  color: #b91c1c;
  background: #fef2f2;
  border-color: #fecaca;
}

.primary-list {
  grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
}

.primary-item.active,
.secondary-card.active {
  border-color: rgba(20, 184, 166, 0.34);
  background:
    radial-gradient(circle at right top, rgba(187, 247, 208, 0.5), transparent 34%),
    linear-gradient(145deg, #ffffff 0%, #ecfdf5 100%);
  color: #0f172a;
  box-shadow: 0 16px 30px rgba(20, 184, 166, 0.12);
}

.primary-item.active .primary-meta,
.primary-item.active .category-description,
.secondary-card.active .secondary-meta,
.secondary-card.active .category-description {
  color: #0f766e;
}

.primary-item.active .primary-name,
.secondary-card.active .secondary-name {
  color: #064e3b;
}

.category-description {
  margin-top: 6px;
  max-width: 360px;
}

.primary-title-row {
  display: flex;
  align-items: flex-start;
  gap: 14px;
}

.primary-logo-preview {
  width: 54px;
  height: 54px;
  flex: 0 0 auto;
  display: grid;
  place-items: center;
  overflow: hidden;
  border-radius: 18px;
  border: 1px solid rgba(148, 163, 184, 0.28);
  background: #f8fafc;
  color: #047857;
  font-size: 22px;
  font-weight: 900;
}

.primary-logo-preview.large {
  width: 84px;
  height: 84px;
  border-radius: 24px;
  font-size: 28px;
}

.primary-logo-preview img {
  width: 100%;
  height: 100%;
  object-fit: cover;
}

.primary-logo-preview.empty {
  background: linear-gradient(145deg, #ecfdf5, #f8fafc);
}

.logo-upload-field {
  display: grid;
  gap: 10px;
}

.logo-upload-row {
  display: flex;
  align-items: center;
  gap: 14px;
  padding: 12px;
  border: 1px dashed #cbd5e1;
  border-radius: 20px;
  background: #f8fafc;
}

.logo-upload-actions {
  display: grid;
  gap: 8px;
}

.logo-upload-actions p {
  margin: 0;
  color: #64748b;
  font-size: 13px;
}

.upload-button {
  position: relative;
  overflow: hidden;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-height: 38px;
  padding: 0 14px;
  cursor: pointer;
}

.upload-button input {
  position: absolute;
  inset: 0;
  opacity: 0;
  cursor: pointer;
}

.function-description-status {
  display: inline-flex;
  align-items: center;
  margin-top: 10px;
  min-height: 28px;
  padding: 0 10px;
  border-radius: 999px;
  background: #f1f5f9;
  color: #64748b;
  font-size: 12px;
  font-weight: 800;
}

.function-description-status.enabled {
  background: #dcfce7;
  color: #047857;
}

.primary-item.active .status-chip,
.secondary-card.active .status-chip {
  background: #d1fae5;
  color: #047857;
}

.form-grid {
  grid-template-columns: repeat(2, minmax(0, 1fr));
}

.form-grid.compact {
  gap: 14px;
}

.wide {
  grid-column: 1 / -1;
}

label {
  display: grid;
  gap: 8px;
  color: #334155;
  font-weight: 700;
}

input,
textarea {
  width: 100%;
  min-height: 48px;
  border: 1px solid #dbe2ea;
  background: #ffffff;
  padding: 0 14px;
  font-size: 15px;
  font: inherit;
}

textarea {
  min-height: 112px;
  padding: 14px;
  resize: vertical;
}

.field-title {
  color: #334155;
  font-weight: 800;
}

.function-editor {
  display: grid;
  gap: 12px;
}

.rich-toolbar {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-wrap: wrap;
}

.rich-toolbar select {
  min-height: 42px;
  border: 1px solid #dbe2ea;
  border-radius: 14px;
  background: #ffffff;
  padding: 0 12px;
  color: #0f172a;
  font: inherit;
  font-weight: 800;
}

button.small {
  min-height: 42px;
  padding: 0 14px;
  font-size: 13px;
}

.rich-editor-hint {
  color: #64748b;
  font-size: 13px;
  line-height: 1.7;
}

.rich-preview {
  display: grid;
  gap: 10px;
  border: 1px solid rgba(20, 184, 166, 0.18);
  border-radius: 22px;
  background: #f8fffc;
  padding: 14px;
}

.rich-preview > span {
  color: #0f766e;
  font-size: 13px;
  font-weight: 900;
}

.rich-preview div,
.rich-preview p {
  margin: 0;
  color: #334155;
  line-height: 1.8;
}

.tongue-upload-box {
  display: grid;
  gap: 12px;
}

.tongue-upload-button {
  display: grid;
  min-height: 128px;
  place-items: center;
  border: 1px dashed #99f6e4;
  border-radius: 22px;
  background: #f0fdfa;
  color: #0f766e;
  cursor: pointer;
}

.tongue-upload-button input {
  display: none;
}

.tongue-preview {
  display: flex;
  align-items: center;
  gap: 16px;
  flex-wrap: wrap;
}

.tongue-preview img {
  width: 160px;
  height: 120px;
  object-fit: cover;
  border-radius: 20px;
  border: 1px solid #dbe2ea;
  background: #ffffff;
}

.toggle-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  min-height: 48px;
  border: 1px solid #dbe2ea;
  background: #ffffff;
  padding: 0 14px;
}

.toggle-row input {
  width: 20px;
  min-height: auto;
}

.home-group-chip {
  width: fit-content;
  margin-top: 10px;
  padding: 7px 12px;
  border-radius: 999px;
  background: #eff6ff;
  color: #1d4ed8;
  font-size: 13px;
  font-weight: 900;
}

.segmented-options {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
}

.segmented-options label {
  display: flex;
  align-items: center;
  gap: 10px;
  min-height: 54px;
  padding: 0 16px;
  border: 1px solid #dbe2ea;
  border-radius: 18px;
  background: #ffffff;
  color: #334155;
  font-weight: 900;
  cursor: pointer;
}

.segmented-options label.active {
  border-color: rgba(16, 185, 129, 0.52);
  background: #ecfdf5;
  color: #047857;
}

.segmented-options input {
  width: 18px;
  min-height: auto;
}

.feedback {
  padding: 12px 14px;
  border-radius: 16px;
  background: #ecfdf5;
  color: #047857;
  font-weight: 700;
}

.dialog-feedback {
  margin: -4px 0 12px;
  border: 1px solid rgba(16, 185, 129, 0.22);
  box-shadow: 0 10px 24px rgba(16, 185, 129, 0.08);
}

.count-chip,
.status-chip {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-height: 36px;
  padding: 0 12px;
  border-radius: 999px;
  background: #dcfce7;
  color: #047857;
  font-size: 13px;
  font-weight: 800;
}

.status-chip.inactive {
  background: #fef3c7;
  color: #92400e;
}

.primary-name,
.secondary-name,
.symptom-name {
  font-size: 22px;
  font-weight: 900;
  color: #0f172a;
}

.empty-state {
  padding: 28px;
  text-align: center;
  border-radius: 18px;
  background: #f8fafc;
}

.dialog-mask {
  position: fixed;
  inset: 0;
  z-index: 1000;
  display: grid;
  place-items: center;
  padding: 24px;
  background: rgba(15, 23, 42, 0.42);
  backdrop-filter: blur(6px);
}

.dialog-card {
  width: min(760px, 100%);
  display: grid;
  gap: 18px;
  padding: 24px;
  border-radius: 28px;
  border: 1px solid rgba(148, 163, 184, 0.18);
  background:
    radial-gradient(circle at top right, rgba(16, 185, 129, 0.1), transparent 28%),
    #ffffff;
  box-shadow: 0 28px 70px rgba(15, 23, 42, 0.22);
}

.dialog-head,
.dialog-actions {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 14px;
}

.dialog-head h3 {
  margin: 8px 0 6px;
  color: #0f172a;
  font-size: 26px;
}

.dialog-head p {
  margin: 0;
  color: #64748b;
  line-height: 1.6;
}

.dialog-actions {
  justify-content: flex-end;
}

@media (max-width: 1100px) {
  .workspace {
    grid-template-columns: 1fr;
  }

  .secondary-panel {
    grid-row: auto;
  }
}

@media (max-width: 720px) {
  .hero-tools,
  .form-grid,
  .primary-list {
    grid-template-columns: 1fr;
  }

  .section-head,
  .primary-item-head,
  .secondary-card-head,
  .symptom-head,
  .action-row,
  .dialog-head,
  .dialog-actions {
    flex-direction: column;
    align-items: stretch;
  }

  .head-actions {
    justify-content: flex-start;
  }

  .count-stack {
    align-items: flex-start;
  }
}
</style>
