import { defineConfig, devices } from "@playwright/test";

/**
 * Chạy trên API đang phục vụ bản web đã build, với một cơ sở dữ liệu thử còn TRỐNG.
 * Kịch bản tự tạo tài khoản và hàng hóa; gặp cơ sở dữ liệu đã có người dùng thì dừng ngay để không đụng dữ liệu thật.
 */
export default defineConfig({
  testDir: "e2e",
  workers: 1,
  // "remote" cần thêm thư mục cloud đã cài thư viện và API bật gửi bản sao (xem đầu tệp remote.spec.ts)
  projects: [
    { name: "admin", testMatch: "admin.spec.ts" },
    { name: "remote", testMatch: "remote.spec.ts" },
  ],
  timeout: 60_000,
  reporter: "list",
  use: {
    baseURL: process.env.HARDWAREHUB_URL ?? "http://127.0.0.1:5180",
    locale: "vi-VN",
    screenshot: "only-on-failure",
    ...devices["Desktop Chrome"],
    // Dùng trình duyệt có sẵn trên máy thay cho bản Playwright tải về
    launchOptions: { executablePath: process.env.CHROMIUM_PATH },
  },
});
