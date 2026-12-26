import { log, problem } from "./http";

/** Máy cửa hàng đóng vai địa chỉ này; đường đi thật do dịch vụ VPC và tunnel quyết định. */
const SHOP_ORIGIN = "http://localhost:5180";
const SESSION_COOKIE = "hh_session";
/** Đợi máy cửa hàng trả lời; đọc thì ngắn để sớm chuyển sang bản sao, ghi (nhập Excel, sao lưu) thì dài. */
const READ_TIMEOUT = 15_000;
const WRITE_TIMEOUT = 90_000;

const offline = () => problem(503, "shop_offline", "Máy cửa hàng đang tắt hoặc mất mạng.");

/** Chuyển nguyên yêu cầu về API ở cửa hàng. Quyền và nghiệp vụ do API quyết định. */
export async function forwardToShop(request: Request, shop: Fetcher): Promise<Response> {
  const url = new URL(request.url);
  const timeout = new AbortController();
  const timer = setTimeout(() => timeout.abort(), request.method === "GET" ? READ_TIMEOUT : WRITE_TIMEOUT);
  try {
    const response = await shop.fetch(SHOP_ORIGIN + url.pathname + url.search, {
      method: request.method,
      headers: shopHeaders(request.headers),
      body: request.body,
      redirect: "manual",
      signal: timeout.signal,
    });
    // API luôn trả lỗi dạng ProblemDetails; lỗi 5xx kiểu khác là do đường truyền hoặc tunnel
    if (response.status >= 500 && !response.headers.get("Content-Type")?.startsWith("application/problem+json")) {
      log("shop_unreachable", { status: response.status });
      return offline();
    }
    return response;
  } catch (error) {
    log("shop_unreachable", { error: error instanceof Error ? error.message : String(error) });
    return offline();
  } finally {
    // Chỉ giới hạn lúc chờ trả lời, tải file dài vẫn chạy tiếp
    clearTimeout(timer);
  }
}

function shopHeaders(source: Headers): Headers {
  const headers = new Headers();
  for (const [name, value] of source) {
    // Token dạng Bearer là của app ở quầy, không dùng từ xa. Thông tin đăng nhập Cloudflare không gửi về cửa hàng.
    if (name === "authorization" || name === "cookie" || name === "host" || name.startsWith("cf-") || name.startsWith("x-")) continue;
    headers.set(name, value);
  }
  const web = source.get("X-HardwareHub-Web");
  if (web) headers.set("X-HardwareHub-Web", web);
  const session = source.get("Cookie")?.split(/;\s*/).find((c) => c.startsWith(`${SESSION_COOKIE}=`));
  if (session) headers.set("Cookie", session);
  // API dựa vào đây để chặn những việc chỉ được làm tại cửa hàng
  headers.set("X-HardwareHub-Remote", "1");
  return headers;
}
