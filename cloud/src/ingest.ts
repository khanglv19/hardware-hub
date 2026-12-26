import { log, problem } from "./http";

/** Một dòng của D1 chứa tối đa 2 MB. */
const MAX_BYTES = 1_900_000;
const KEY = /^[a-z0-9-]{1,40}$/;

interface Manifest {
  asOf: string;
  storeName: string;
  sections: string[];
}

function isManifest(value: unknown): value is Manifest {
  if (typeof value !== "object" || value === null) return false;
  const m = value as Partial<Record<keyof Manifest, unknown>>;
  return typeof m.asOf === "string" && typeof m.storeName === "string" && Array.isArray(m.sections) && m.sections.every((k) => typeof k === "string" && KEY.test(k));
}

async function isShop(request: Request, key: string): Promise<boolean> {
  const digest = (text: string) => crypto.subtle.digest("SHA-256", new TextEncoder().encode(text));
  const [given, expected] = await Promise.all([digest(request.headers.get("Authorization") ?? ""), digest(`Bearer ${key}`)]);
  return key !== "" && crypto.subtle.timingSafeEqual(given, expected);
}

/** Máy cửa hàng gửi từng phần đã đổi, rồi gửi danh sách phần để chốt. Gửi lại nhiều lần cho cùng một kết quả. */
export default {
  async fetch(request, env): Promise<Response> {
    if (!(await isShop(request, env.INGEST_KEY))) return problem(401, "unauthenticated", "Sai khóa gửi báo cáo.");
    if (request.method !== "PUT") return problem(405, "method", "Chỉ nhận PUT.");
    // Độ dài phải khai báo trước, để không đọc một thân yêu cầu vô hạn vào bộ nhớ
    const length = Number(request.headers.get("Content-Length") ?? NaN);
    if (!(length <= MAX_BYTES)) return problem(413, "too_large", "Phần báo cáo quá lớn hoặc thiếu độ dài.");

    const path = new URL(request.url).pathname;
    const key = /^\/sections\/([^/]+)$/.exec(path)?.[1];
    if (key && KEY.test(key)) {
      await env.COPY.prepare("INSERT INTO copy_sections (key, content) VALUES (?1, ?2) ON CONFLICT (key) DO UPDATE SET content = ?2").bind(key, await request.text()).run();
      return new Response(null, { status: 204 });
    }

    if (path === "/manifest") {
      const manifest: unknown = await request.json().catch(() => null);
      if (!isManifest(manifest)) return problem(400, "validation", "Danh sách phần không hợp lệ.");
      const keys = JSON.stringify(manifest.sections);
      const stored = await env.COPY.prepare("SELECT count(*) AS n FROM copy_sections WHERE key IN (SELECT value FROM json_each(?))").bind(keys).first<number>("n");
      // CSDL trên cloud vừa tạo lại: báo máy cửa hàng gửi lại từ đầu
      if (stored !== new Set(manifest.sections).size) return problem(409, "incomplete", "Còn thiếu phần báo cáo, hãy gửi lại toàn bộ.");
      await env.COPY.batch([
        env.COPY.prepare("INSERT INTO copy_manifest (id, as_of, store_name, sections) VALUES (1, ?1, ?2, ?3) ON CONFLICT (id) DO UPDATE SET as_of = ?1, store_name = ?2, sections = ?3").bind(manifest.asOf, manifest.storeName, keys),
        env.COPY.prepare("DELETE FROM copy_sections WHERE key NOT IN (SELECT value FROM json_each(?))").bind(keys),
      ]);
      log("report_copy_received", { asOf: manifest.asOf, sections: manifest.sections.length });
      return new Response(null, { status: 204 });
    }
    return problem(404, "not_found", "Không có địa chỉ này.");
  },
} satisfies ExportedHandler<IngestEnv>;
