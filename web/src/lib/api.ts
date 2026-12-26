const BASE = "/api/v1/";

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
  const headers: Record<string, string> = { "X-HardwareHub-Web": "1" };
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (idempotencyKey) headers["Idempotency-Key"] = idempotencyKey;

  let response: Response;
  try {
    response = await fetch(address, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  } catch {
    throw new ApiError(0, "offline", "Không kết nối được máy chủ. Kiểm tra mạng và máy ở cửa hàng rồi thử lại.");
  }
  if (response.ok) return response;

  const problem = (await response.json().catch(() => null)) as { code?: string; detail?: string } | null;
  throw new ApiError(response.status, problem?.code ?? "unexpected", problem?.detail ?? "Máy chủ gặp lỗi. Hãy thử lại sau.");
}

async function read<T>(response: Response): Promise<T> {
  return (response.status === 204 ? undefined : await response.json()) as T;
}

export const api = {
  get: async <T>(path: string, query?: Query) => read<T>(await send("GET", url(path, query))),
  post: async <T = void>(path: string, body?: unknown, idempotencyKey?: string) =>
    read<T>(await send("POST", url(path), body, idempotencyKey)),
  put: async <T = void>(path: string, body: unknown) => read<T>(await send("PUT", url(path), body)),
  delete: async (path: string) => read<void>(await send("DELETE", url(path))),
  file: async (path: string, query?: Query) => (await send("POST", url(path, query))).blob(),
};

/** Khóa chống ghi trùng: một khóa cho mỗi lần mở form, gửi lại cùng khóa thì máy chủ không ghi lần hai. */
export function newIdempotencyKey(): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (b) => b.toString(16).padStart(2, "0")).join("");
}

export function errorMessage(error: unknown): string {
  return error instanceof ApiError ? error.message : "Có lỗi ngoài dự kiến. Hãy tải lại trang.";
}
