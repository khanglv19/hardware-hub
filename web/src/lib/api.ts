const BASE = "/api/v1/";
/** Chỉ có khi web mở qua Cloudflare. */
const COPY = "/api/copy";

/** Lỗi API trả về dạng ProblemDetails: `code` để xử lý, `message` là câu tiếng Việt hiện cho người dùng. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    message: string,
  ) {
    super(message);
  }
}

export type Query = Record<string, string | number | boolean | null | undefined>;

export function url(path: string, query?: Query): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== null && value !== undefined && value !== "") params.set(key, String(value));
  }
  const text = params.toString();
  return BASE + path + (text ? `?${text}` : "");
}

async function send(method: string, address: string, body?: unknown, idempotencyKey?: string): Promise<Response> {
  // Máy chủ chỉ nhận yêu cầu ghi có đầu mục này, trang web khác không gửi được
  // X-Requested-With: hết hạn xác nhận email thì Cloudflare trả 401 thay vì chuyển sang trang khác
  const headers: Record<string, string> = { "X-HardwareHub-Web": "1", "X-Requested-With": "XMLHttpRequest" };
  if (body !== undefined) headers["Content-Type"] = body instanceof Blob ? "application/octet-stream" : "application/json";
  if (idempotencyKey) headers["Idempotency-Key"] = idempotencyKey;

  const content = body === undefined || body instanceof Blob ? body : JSON.stringify(body);

  let response: Response;
  try {
    response = await fetch(address, { method, headers, body: content });
  } catch {
    throw new ApiError(0, "offline", "Không kết nối được máy chủ. Kiểm tra mạng và máy ở cửa hàng rồi thử lại.");
  }
  if (response.ok) return response;

  const problem = (await response.json().catch(() => null)) as { code?: string; detail?: string } | null;
  if (response.status === 401 && !problem?.code) throw new ApiError(401, "access_required", "Lần xác nhận email đã hết hạn. Hãy tải lại trang để xác nhận lại.");
  throw new ApiError(response.status, problem?.code ?? "unexpected", problem?.detail ?? "Máy chủ gặp lỗi. Hãy thử lại sau.");
}

async function read<T>(response: Response): Promise<T> {
  return (response.status === 204 ? undefined : await response.json()) as T;
}

export const api = {
  get: async <T>(path: string, query?: Query) => read<T>(await send("GET", url(path, query))),
  /** Một phần của bản sao báo cáo trên cloud; để trống là danh sách phần và mốc thời gian. */
  copy: async <T>(section = "") => read<T>(await send("GET", COPY + (section && `/${section}`))),
  post: async <T = void>(path: string, body?: unknown, idempotencyKey?: string) =>
    read<T>(await send("POST", url(path), body, idempotencyKey)),
  put: async <T = void>(path: string, body: unknown) => read<T>(await send("PUT", url(path), body)),
  delete: async (path: string) => read<void>(await send("DELETE", url(path))),
  /** Gửi nguyên file trong thân yêu cầu. */
  upload: async <T>(path: string, file: File) => read<T>(await send("POST", url(path), file)),
  /** Tải file về máy với tên do máy chủ đặt. Việc tải có để lại dấu vết (in hóa đơn) thì dùng POST. */
  download: async (path: string, query?: Query, method: "GET" | "POST" = "GET") => {
    const response = await send(method, url(path, query));
    const name = /filename="?([^";]+)"?/.exec(response.headers.get("Content-Disposition") ?? "")?.[1] ?? "hardwarehub";
    const link = document.createElement("a");
    link.href = URL.createObjectURL(await response.blob());
    link.download = name;
    link.click();
    // Trình duyệt cần một nhịp để bắt đầu tải trước khi thu hồi địa chỉ
    setTimeout(() => URL.revokeObjectURL(link.href), 10_000);
  },
};

/** Khóa chống ghi trùng: một khóa cho mỗi lần mở form, gửi lại cùng khóa thì máy chủ không ghi lần hai. */
export function newIdempotencyKey(): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (b) => b.toString(16).padStart(2, "0")).join("");
}

export function errorMessage(error: unknown): string {
  return error instanceof ApiError ? error.message : "Có lỗi ngoài dự kiến. Hãy tải lại trang.";
}
