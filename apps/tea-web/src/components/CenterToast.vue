<script setup>
defineProps({
  message: { type: String, default: "" }
});
</script>

<template>
  <transition name="toast-fade">
    <div v-if="message" class="floating-toast">{{ message }}</div>
  </transition>
</template>

<style scoped>
.floating-toast {
  position: fixed;
  top: 50%;
  left: 50%;
  transform: translate(-50%, -50%);
  z-index: 80;
  min-width: 220px;
  max-width: min(460px, calc(100vw - 40px));
  padding: 16px 22px;
  border-radius: 18px;
  background: rgba(15, 23, 42, 0.88);
  color: #ffffff;
  text-align: center;
  font-size: 15px;
  font-weight: 800;
  letter-spacing: 0.01em;
  box-shadow: 0 20px 40px rgba(15, 23, 42, 0.24);
  pointer-events: none;
}

.toast-fade-enter-active,
.toast-fade-leave-active {
  transition: opacity 0.24s ease, transform 0.24s ease;
}

.toast-fade-enter-from,
.toast-fade-leave-to {
  opacity: 0;
  transform: translate(-50%, calc(-50% + 10px));
}
</style>
