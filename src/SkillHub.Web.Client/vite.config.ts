import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

// research R11：建置輸出到 SkillHub.Web/wwwroot，由同一個 .NET 程序提供
export default defineConfig({
  plugins: [react()],
  build: {
    outDir: "../SkillHub.Web/wwwroot",
    emptyOutDir: true,
  },
  server: {
    proxy: { "/api": "http://localhost:5199" },
  },
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: ["./src/test-setup.ts"],
    testTimeout: 20000,
  },
});
