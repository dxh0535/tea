import { defineConfig } from "vite";
import vue from "@vitejs/plugin-vue";

export default defineConfig({
  plugins: [vue()],
  server: {
    port: Number(process.env.PORT || 5176),
    host: "0.0.0.0",
    allowedHosts: ["promotion.tea.ipdns.vip", "promo.tea.ipdns.vip"],
    proxy: {
      "/api": process.env.API_TARGET || "http://localhost:5188",
      "/storage": process.env.API_TARGET || "http://localhost:5188"
    }
  },
  preview: {
    host: "0.0.0.0",
    port: Number(process.env.PORT || 5176),
    allowedHosts: ["promotion.tea.ipdns.vip", "promo.tea.ipdns.vip"]
  }
});
