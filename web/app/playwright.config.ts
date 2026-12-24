import { defineConfig } from "@playwright/test";

export default defineConfig({
  testDir: "test",
  fullyParallel: true,
  use: { baseURL: "http://localhost:5174", viewport: { width: 1366, height: 650 } },
  webServer: { command: "node build.mjs serve", port: 5174, env: { PORT: "5174" } },
});
