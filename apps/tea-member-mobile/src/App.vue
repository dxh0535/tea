<script setup>
import { useMemberAppContext } from "./composables/useMemberAppContext";
import "./styles/app.css";
import LoginPage from "./pages/LoginPage.vue";
import RegisterPage from "./pages/RegisterPage.vue";
import WechatBindPage from "./pages/WechatBindPage.vue";
import OnlineChatPage from "./pages/OnlineChatPage.vue";
import PlanPaymentPage from "./pages/PlanPaymentPage.vue";
import TherapyDiaryPage from "./pages/TherapyDiaryPage.vue";
import ProfilePage from "./pages/ProfilePage.vue";
import AddressSettingsPage from "./pages/AddressSettingsPage.vue";
import WalletPage from "./pages/WalletPage.vue";
import InviteCodePage from "./pages/InviteCodePage.vue";
import RecordsPage from "./pages/RecordsPage.vue";
import RecordDetailPage from "./pages/RecordDetailPage.vue";
import SearchPage from "./pages/SearchPage.vue";
import SearchResultPage from "./pages/SearchResultPage.vue";
import ConstitutionTestPage from "./pages/ConstitutionTestPage.vue";
import MyConstitutionPage from "./pages/MyConstitutionPage.vue";
import VisceraDiagnosisPage from "./pages/VisceraDiagnosisPage.vue";
import NodulePolypPage from "./pages/NodulePolypPage.vue";
import NodulePolypTypePage from "./pages/NodulePolypTypePage.vue";
import NodulePolypTestPage from "./pages/NodulePolypTestPage.vue";
import NodulePolypResultPage from "./pages/NodulePolypResultPage.vue";
import NodulePolypSolutionsPage from "./pages/NodulePolypSolutionsPage.vue";
import CustomerFeedbackDetailPage from "./pages/CustomerFeedbackDetailPage.vue";
import HomePage from "./pages/HomePage.vue";
import SeasonalMallHomePage from "./pages/SeasonalMallHomePage.vue";
import ProductDetailPage from "./pages/ProductDetailPage.vue";
import TeaProductDetailPage from "./pages/TeaProductDetailPage.vue";
import ProductOrderConfirmPage from "./pages/ProductOrderConfirmPage.vue";
import ConsultationPage from "./pages/ConsultationPage.vue";
import WellnessClassroomPage from "./pages/WellnessClassroomPage.vue";
import WellnessClassDetailPage from "./pages/WellnessClassDetailPage.vue";
import ClassroomIndexPage from "./pages/ClassroomIndexPage.vue";
import ClassroomCategoryPage from "./pages/ClassroomCategoryPage.vue";
import ClassroomContentDetailPage from "./pages/ClassroomContentDetailPage.vue";
import ClassroomTopicDetailPage from "./pages/ClassroomTopicDetailPage.vue";
import ClassroomMinePage from "./pages/ClassroomMinePage.vue";

const pageContext = useMemberAppContext();
const {
  bottomNavItems,
  currentBottomTab,
  currentPath,
  feedback,
  member,
  showBottomNav,
  showFloatingOnlineChat,
  navigate,
  switchBottomTab
} = pageContext;
</script>

<template>
  <div class="mobile-page">
    <LoginPage v-if="currentPath === '/login'" :ctx="pageContext" />
    <RegisterPage v-else-if="currentPath === '/register'" :ctx="pageContext" />
    <WechatBindPage v-else-if="currentPath === '/wechat-bind'" :ctx="pageContext" />
    <OnlineChatPage v-else-if="currentPath === '/online-chat' && member" :ctx="pageContext" />
    <LoginPage v-else-if="currentPath === '/online-chat'" :ctx="pageContext" />
    <PlanPaymentPage v-else-if="currentPath.startsWith('/plan-payment/')" :ctx="pageContext" />
    <TherapyDiaryPage v-else-if="currentPath === '/therapy-diary' || currentPath === '/customer-feedbacks'" :ctx="pageContext" />
    <ProfilePage v-else-if="currentPath === '/profile'" :ctx="pageContext" />
    <AddressSettingsPage v-else-if="currentPath === '/address-settings'" :ctx="pageContext" />
    <WalletPage v-else-if="currentPath === '/wallet'" :ctx="pageContext" />
    <InviteCodePage v-else-if="currentPath === '/invite-code'" :ctx="pageContext" />
    <RecordsPage v-else-if="currentPath === '/records'" :ctx="pageContext" />
    <RecordDetailPage v-else-if="currentPath.startsWith('/records/')" :ctx="pageContext" />
    <SearchPage v-else-if="currentPath === '/search'" :ctx="pageContext" />
    <ConstitutionTestPage v-else-if="currentPath === '/constitution-test'" :ctx="pageContext" />
    <MyConstitutionPage v-else-if="currentPath === '/my-constitution' || currentPath.startsWith('/my-constitution/')" :ctx="pageContext" />
    <NodulePolypPage v-else-if="currentPath === '/nodule-polyp'" :ctx="pageContext" />
    <NodulePolypSolutionsPage v-else-if="currentPath.startsWith('/nodule-polyp/') && currentPath.endsWith('/solutions')" :ctx="pageContext" />
    <NodulePolypResultPage v-else-if="currentPath.startsWith('/nodule-polyp/') && currentPath.endsWith('/result')" :ctx="pageContext" />
    <NodulePolypTestPage v-else-if="currentPath.startsWith('/nodule-polyp/') && currentPath.endsWith('/test')" :ctx="pageContext" />
    <NodulePolypTypePage v-else-if="currentPath.startsWith('/nodule-polyp/')" :ctx="pageContext" />
    <VisceraDiagnosisPage v-else-if="currentPath.startsWith('/viscera-diagnosis/')" :ctx="pageContext" />
    <SearchResultPage v-else-if="currentPath.startsWith('/search-result/')" :ctx="pageContext" />
    <CustomerFeedbackDetailPage v-else-if="currentPath.startsWith('/customer-feedbacks/')" :ctx="pageContext" />
    <HomePage v-else-if="currentPath === '/'" :ctx="pageContext" />
    <SeasonalMallHomePage v-else-if="currentPath === '/products' || currentPath === '/seasonal-health'" :ctx="pageContext" />
    <ClassroomIndexPage v-else-if="currentPath === '/classroom'" :ctx="pageContext" />
    <ClassroomMinePage v-else-if="currentPath === '/classroom/my'" :ctx="pageContext" />
    <ClassroomCategoryPage v-else-if="currentPath.startsWith('/classroom/category/')" :ctx="pageContext" />
    <ClassroomContentDetailPage v-else-if="currentPath.startsWith('/classroom/contents/')" :ctx="pageContext" />
    <ClassroomTopicDetailPage v-else-if="currentPath.startsWith('/classroom/topics/')" :ctx="pageContext" />
    <WellnessClassroomPage v-else-if="currentPath === '/wellness-classroom'" :ctx="pageContext" />
    <WellnessClassDetailPage v-else-if="currentPath.startsWith('/wellness-classroom/')" :ctx="pageContext" />
    <ProductOrderConfirmPage v-else-if="currentPath.startsWith('/product-checkout/') || currentPath.startsWith('/tea-product-checkout/')" :ctx="pageContext" />
    <TeaProductDetailPage v-else-if="currentPath.startsWith('/tea-products/')" :ctx="pageContext" />
    <ProductDetailPage v-else-if="currentPath.startsWith('/products/')" :ctx="pageContext" />
    <ConsultationPage v-else-if="currentPath === '/consultation'" :ctx="pageContext" />

    <div v-if="feedback" class="feedback-toast">{{ feedback }}</div>

    <nav v-if="showBottomNav" class="app-bottom-nav">
      <div
        v-for="item in bottomNavItems"
        :key="item.key"
        class="app-nav-slot"
        :class="[
          item.slot,
          { 'is-primary-slot': item.isPrimary, 'is-empty-slot': !item.enabled }
        ]"
      >
        <button
          v-if="item.enabled"
          type="button"
          class="app-tab"
          :class="[
            item.isPrimary ? 'app-tab-primary' : 'app-tab-standard',
            { active: currentBottomTab === item.key }
          ]"
          @click="switchBottomTab(item.key)"
        >
          <span class="app-tab-icon-shell" :class="{ 'is-primary-icon': item.isPrimary }">
            <svg v-if="item.icon === 'home'" viewBox="0 0 24 24" aria-hidden="true">
              <path
                d="M4.5 10.2 12 4l7.5 6.2v8.3a1 1 0 0 1-1 1h-4.2v-5.2H9.7v5.2H5.5a1 1 0 0 1-1-1Z"
                fill="none"
                stroke="currentColor"
                stroke-linecap="round"
                stroke-linejoin="round"
                stroke-width="1.8"
              />
            </svg>
            <svg v-else-if="item.icon === 'grid'" viewBox="0 0 24 24" aria-hidden="true">
              <rect x="4.5" y="4.5" width="5.2" height="5.2" rx="1.2" fill="none" stroke="currentColor" stroke-width="1.8" />
              <rect x="14.3" y="4.5" width="5.2" height="5.2" rx="1.2" fill="none" stroke="currentColor" stroke-width="1.8" />
              <rect x="4.5" y="14.3" width="5.2" height="5.2" rx="1.2" fill="none" stroke="currentColor" stroke-width="1.8" />
              <rect x="14.3" y="14.3" width="5.2" height="5.2" rx="1.2" fill="none" stroke="currentColor" stroke-width="1.8" />
            </svg>
            <svg v-else-if="item.icon === 'tea-cup'" viewBox="0 0 24 24" aria-hidden="true">
              <path
                d="M5.1 10.1h13.8c-.25 4.7-2.95 7.2-6.9 7.2s-6.65-2.5-6.9-7.2Z"
                fill="currentColor"
              />
              <path
                d="M4.2 18.2h15.6c.46 0 .82.36.82.82s-.36.82-.82.82H4.2a.82.82 0 0 1-.82-.82c0-.46.36-.82.82-.82Z"
                fill="currentColor"
                opacity="0.88"
              />
              <path
                d="M8.2 8.1c-.9-.84-.9-1.78.02-2.74.7-.73.72-1.36.08-2.05M12 8.1c-.9-.84-.9-1.78.02-2.74.7-.73.72-1.36.08-2.05M15.8 8.1c-.9-.84-.9-1.78.02-2.74.7-.73.72-1.36.08-2.05"
                fill="none"
                stroke="currentColor"
                stroke-linecap="round"
                stroke-width="1.9"
              />
            </svg>
            <svg v-else-if="item.icon === 'diary'" viewBox="0 0 24 24" aria-hidden="true">
              <path d="M7 4.8h9.2a2 2 0 0 1 2 2v12.4H7a2.2 2.2 0 0 1-2.2-2.2V7A2.2 2.2 0 0 1 7 4.8Z" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round" />
              <path d="M8.2 9h6.6M8.2 12.2h5.2M7 19.2V4.8" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" />
            </svg>
            <svg v-else-if="item.icon === 'chat'" viewBox="0 0 24 24" aria-hidden="true">
              <path d="M5 6.2a3 3 0 0 1 3-3h8a3 3 0 0 1 3 3v5.7a3 3 0 0 1-3 3H9.4l-4.1 3.4v-12Z" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round" />
              <path d="M8.4 7.8h7.2M8.4 11h4.8" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" />
            </svg>
            <svg v-else-if="item.icon === 'classroom'" viewBox="0 0 24 24" aria-hidden="true">
              <rect x="4.5" y="5.4" width="15" height="12.8" rx="2.1" fill="none" stroke="currentColor" stroke-width="1.8" />
              <path d="M8 9.4h5.2M8 12.4h8M8 15.4h4.2" fill="none" stroke="currentColor" stroke-linecap="round" stroke-width="1.8" />
              <path d="M16.6 4.2v3.1M7.4 4.2v3.1" fill="none" stroke="currentColor" stroke-linecap="round" stroke-width="1.8" />
            </svg>
            <svg v-else-if="item.icon === 'profile'" viewBox="0 0 24 24" aria-hidden="true">
              <path
                d="M12 12a4.1 4.1 0 1 0-4.1-4.1A4.1 4.1 0 0 0 12 12Zm0 2.3c-4 0-7.2 2.2-7.2 5v.7h14.4v-.7c0-2.8-3.2-5-7.2-5Z"
                fill="none"
                stroke="currentColor"
                stroke-linecap="round"
                stroke-linejoin="round"
                stroke-width="1.8"
              />
            </svg>
          </span>
          <span class="app-tab-label">{{ item.label }}</span>
        </button>
      </div>
    </nav>

    <button
      v-if="showFloatingOnlineChat"
      type="button"
      class="floating-online-chat"
      aria-label="在线咨询"
      @click="navigate('/online-chat')"
    >
      <span>☏</span>
      <em>在线咨询</em>
    </button>
  </div>
</template>
