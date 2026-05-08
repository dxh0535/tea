import { defineConfig } from "vite";
import vue from "@vitejs/plugin-vue";

export default defineConfig({
  plugins: [vue()],
  server: {
    port: Number(process.env.PORT || 5175),
    proxy: {
      "/api": process.env.API_TARGET || "http://localhost:5188",
      "/storage": process.env.API_TARGET || "http://localhost:5188"
    }
  }
});
