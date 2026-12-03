import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

const gateway = process.env.ATTENDANCE_GATEWAY ?? "http://localhost:5080";
const forwardToGateway = { target: gateway, changeOrigin: false };

export default defineConfig({
  plugins: [react()],
  html: {
    cspNonce: "CSP_NONCE",
  },
  build: {
    outDir: "../../src/Attendance.Api/wwwroot",
    emptyOutDir: true,
    assetsInlineLimit: 0,
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [
            { name: "react", test: /\/node_modules\/(react|react-dom|scheduler)\//, priority: 3 },
            { name: "mui", test: /\/node_modules\/(@mui|@emotion|stylis)\//, priority: 2 },
            { name: "vendor", test: /\/node_modules\//, priority: 1 },
          ],
        },
      },
    },
  },
  server: {
    strictPort: true,
    proxy: {
      "/api": forwardToGateway,
      "/auth": forwardToGateway,
    },
  },
  test: {
    environment: "jsdom",
    setupFiles: ["./src/test/setup.ts"],
    restoreMocks: true,
    unstubGlobals: true,
    unstubEnvs: true,
    env: { TZ: "America/New_York" },
  },
});
