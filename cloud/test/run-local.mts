/**
 * Mở web như đang truy cập từ xa, chạy trọn trên máy này: cổng, D1 và nơi nhận bản sao đều là bản thử, không cần tài khoản Cloudflare.
 * Mở http://127.0.0.1:8787 là coi như đã xác nhận email chủ cửa hàng.
 * API cần chạy với ReportCopy__Url=http://127.0.0.1:8788 và ReportCopy__Key như dòng in ra bên dưới.
 */
import { createServer, request as forward } from "node:http";
import { INGEST_KEY, startLocalCloud } from "./local-cloud.mts";

const shopUrl = process.env.HARDWAREHUB_URL ?? "http://127.0.0.1:5180";
const port = Number(process.env.PORT ?? 8787);
const ingestPort = Number(process.env.INGEST_PORT ?? 8788);
const owner = "chu@example.com";

const cloud = await startLocalCloud({ shopUrl, owners: owner, ingestPort });
const token = await cloud.identity(owner);

// Đóng vai Cloudflare Access: gắn danh tính vào mọi yêu cầu
const access = createServer((request, response) => {
  const onward = forward(cloud.gateway + request.url, { method: request.method, headers: { ...request.headers, "cf-access-jwt-assertion": token } }, (answer) => {
    response.writeHead(answer.statusCode ?? 502, answer.headers);
    answer.pipe(response);
  });
  onward.on("error", () => response.writeHead(502).end());
  request.pipe(onward);
}).listen(port, "127.0.0.1", () => {
  console.log(`Web từ xa:       http://127.0.0.1:${port}`);
  console.log(`Nhận bản sao:    ReportCopy__Url=${cloud.ingest} ReportCopy__Key=${INGEST_KEY}`);
  console.log(`Máy cửa hàng:    ${shopUrl}`);
});

for (const signal of ["SIGINT", "SIGTERM"] as const) {
  process.once(signal, () => {
    access.close();
    access.closeAllConnections();
    void cloud.stop().then(() => process.exit(0));
  });
}
