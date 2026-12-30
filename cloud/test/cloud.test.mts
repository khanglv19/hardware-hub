import assert from "node:assert/strict";
import { createServer, type IncomingMessage, type Server, type ServerResponse } from "node:http";
import type { AddressInfo } from "node:net";
import { after, before, test } from "node:test";
import { gzipSync } from "node:zlib";
import { INGEST_KEY, type LocalCloud, startLocalCloud } from "./local-cloud.mts";

const OWNER = "chu@example.com";
const STAFF = "quanly@example.com";

let shop: Server;
let shopPort: number;
let cloud: LocalCloud;
let received: IncomingMessage[] = [];

/** Cửa hàng giả: ghi lại yêu cầu nhận được và trả lời đơn giản. */
function answer(request: IncomingMessage, response: ServerResponse): void {
  received.push(request);
  if (request.url === "/api/v1/loi-duong-truyen") {
    response.writeHead(502, { "Content-Type": "text/html" }).end("Bad gateway");
    return;
  }
  if (request.url === "/api/v1/dang-mo") {
    response.writeHead(503, { "Content-Type": "application/problem+json" }).end(JSON.stringify({ code: "starting" }));
    return;
  }
  if (request.url === "/api/v1/da-nen") {
    response.writeHead(200, { "Content-Type": "application/json", "Content-Encoding": "gzip" }).end(gzipSync(JSON.stringify({ hang: "x".repeat(5000) })));
    return;
  }
  let body = "";
  request.on("data", (chunk: Buffer) => (body += chunk.toString()));
  request.on("end", () => response.writeHead(200, { "Content-Type": "application/json", "Set-Cookie": "hh_session=moi; HttpOnly" }).end(JSON.stringify({ method: request.method, body })));
}

const listen = (port: number) => new Promise<void>((done) => void (shop = createServer(answer)).listen(port, "127.0.0.1", done));

async function visit(path: string, email: string | null, init: RequestInit & { token?: string } = {}): Promise<Response> {
  const headers = new Headers(init.headers);
  const token = init.token ?? (email && (await cloud.identity(email)));
  if (token) headers.set("Cf-Access-Jwt-Assertion", token);
  return fetch(cloud.gateway + path, { ...init, headers });
}

const send = (path: string, body: unknown, key = INGEST_KEY) => fetch(cloud.ingest + path, { method: "PUT", headers: { Authorization: `Bearer ${key}` }, body: JSON.stringify(body) });
const code = async (response: Response) => ((await response.json()) as { code: string }).code;

before(async () => {
  await listen(0);
  shopPort = (shop.address() as AddressInfo).port;
  cloud = await startLocalCloud({ shopUrl: `http://127.0.0.1:${shopPort}`, owners: `Chu@example.com, vo@example.com` });
});

after(async () => {
  await cloud?.stop();
  shop.close();
  shop.closeAllConnections();
});

test("không có danh tính, sai ứng dụng, hết hạn hoặc token giả đều không vào được", async () => {
  received = [];
  const [head, body] = (await cloud.identity(OWNER)).split(".");
  const tokens = [undefined, await cloud.identity(OWNER, { audience: "ung-dung-khac" }), await cloud.identity(OWNER, { expired: true }), `${head}.${body}.AAAA`];
  for (const token of tokens) {
    for (const path of ["/api/v1/session", "/api/copy"]) {
      const response = await visit(path, null, { token });
      assert.equal(response.status, 403);
      assert.equal(await code(response), "access_required");
    }
  }
  assert.equal(received.length, 0);
});

test("chuyển yêu cầu về cửa hàng, đánh dấu từ xa và bỏ thông tin không được mang theo", async () => {
  received = [];
  const response = await visit("/api/v1/purchases?x=%C4%91", STAFF, {
    method: "POST",
    body: '{"a":1}',
    headers: {
      "Content-Type": "application/json", "Idempotency-Key": "k1", "X-HardwareHub-Web": "1", "X-HardwareHub-Remote": "0", "X-Forwarded-For": "1.2.3.4",
      Authorization: "Bearer token-cua-app", Cookie: "CF_Authorization=bi-mat; hh_session=abc; khac=1",
    },
  });
  assert.deepEqual(await response.json(), { method: "POST", body: '{"a":1}' });
  assert.match(response.headers.get("Set-Cookie") ?? "", /^hh_session=moi/);
  const [request] = received;
  assert.equal(request.url, "/api/v1/purchases?x=%C4%91");
  assert.equal(request.headers["idempotency-key"], "k1");
  assert.equal(request.headers["x-hardwarehub-web"], "1");
  assert.equal(request.headers["x-hardwarehub-remote"], "1");
  assert.equal(request.headers.cookie, "hh_session=abc");
  for (const name of ["authorization", "x-forwarded-for", "cf-access-jwt-assertion"]) assert.equal(request.headers[name], undefined);
});

test("bản sao: gửi, chốt, gửi lại và bỏ phần cũ", async () => {
  assert.equal(await code(await visit("/api/copy", OWNER)), "no_copy");
  assert.equal((await send("/sections/stock", [], "sai-khoa")).status, 401);
  assert.equal((await fetch(`${cloud.ingest}/manifest`)).status, 401);

  const manifest = { asOf: "2026-12-26T20:58:00", storeName: "Cửa hàng thử", sections: ["overview", "sales-2026-12"] };
  assert.equal((await send("/sections/overview", { n: 1 })).status, 204);
  // Chưa đủ phần thì không chốt, bản sao cũ (chưa có) giữ nguyên
  assert.equal((await send("/manifest", manifest)).status, 409);
  assert.equal(await code(await visit("/api/copy", OWNER)), "no_copy");

  await send("/sections/sales-2026-12", { days: ["Đủ dấu"] });
  await send("/sections/sales-2025-12", {});
  for (let i = 0; i < 2; i++) {
    assert.equal((await send("/sections/overview", { n: 2 })).status, 204);
    assert.equal((await send("/manifest", manifest)).status, 204);
  }
  assert.deepEqual(await (await visit("/api/copy", OWNER)).json(), manifest);
  assert.deepEqual(await (await visit("/api/copy/overview", OWNER)).json(), { n: 2 });
  assert.deepEqual(await (await visit("/api/copy/sales-2026-12", OWNER)).json(), { days: ["Đủ dấu"] });
  assert.equal((await visit("/api/copy/sales-2025-12", OWNER)).status, 404);

  assert.equal((await send("/sections/KH%27--", {})).status, 404);
  assert.equal((await send("/manifest", { asOf: 1 })).status, 400);
  assert.equal((await send("/sections/stock", "x".repeat(1_900_000))).status, 413);
});

test("bản sao chỉ chủ cửa hàng xem được, không ai sửa được qua cổng", async () => {
  assert.equal(await code(await visit("/api/copy", STAFF)), "forbidden");
  assert.equal(await code(await visit("/api/copy/overview", STAFF)), "forbidden");
  assert.equal((await visit("/api/copy/overview", OWNER, { method: "PUT", body: "{}" })).status, 405);
});

test("máy cửa hàng tắt thì báo rõ, bản sao vẫn xem được, mở lại thì dùng tiếp", async () => {
  assert.equal(await code(await visit("/api/v1/loi-duong-truyen", STAFF)), "shop_offline");
  assert.equal(await code(await visit("/api/v1/dang-mo", STAFF)), "starting");

  shop.closeAllConnections();
  await new Promise((done) => shop.close(done));
  const response = await visit("/api/v1/session", OWNER);
  assert.equal(response.status, 503);
  assert.equal(await code(response), "shop_offline");
  assert.equal((await visit("/api/copy/overview", OWNER)).status, 200);

  await listen(shopPort);
  assert.equal((await visit("/api/v1/session", OWNER)).status, 200);
});

test("trang tĩnh có đủ đầu mục bảo vệ, trang lạ báo không tìm thấy", async () => {
  const page = await visit("/login/", null);
  assert.equal(page.status, 200);
  assert.match(page.headers.get("Content-Security-Policy") ?? "", /default-src 'self'/);
  assert.equal(page.headers.get("X-Content-Type-Options"), "nosniff");
  assert.equal((await visit("/khong-co/", null)).status, 404);
});

test("dữ liệu cửa hàng đã nén thì tới trình duyệt vẫn nén và đọc được", async () => {
  const response = await visit("/api/v1/da-nen", OWNER, { headers: { "Accept-Encoding": "gzip" } });
  assert.equal(response.headers.get("Content-Encoding"), "gzip");
  assert.equal(((await response.json()) as { hang: string }).hang.length, 5000);
});
