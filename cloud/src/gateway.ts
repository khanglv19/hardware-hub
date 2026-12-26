import { verifiedEmail } from "./access";
import { problem } from "./http";
import { forwardToShop } from "./shop";

async function readCopy(path: string, copy: D1Database): Promise<Response> {
  const manifest = await copy.prepare("SELECT as_of, store_name, sections FROM copy_manifest WHERE id = 1").first<{ as_of: string; store_name: string; sections: string }>();
  if (!manifest) return problem(404, "no_copy", "Máy cửa hàng chưa gửi bản sao báo cáo nào.");
  const headers = { "Content-Type": "application/json", "Cache-Control": "no-store" };
  if (path === "") {
    return Response.json({ asOf: manifest.as_of, storeName: manifest.store_name, sections: JSON.parse(manifest.sections) }, { headers });
  }
  // Nội dung đã là JSON nên trả nguyên, không phân tích lại cho đỡ tốn CPU
  const section = await copy.prepare("SELECT content FROM copy_sections WHERE key = ?").bind(path).first<{ content: string }>();
  return section ? new Response(section.content, { headers }) : problem(404, "not_found", "Bản sao không có phần này.");
}

export default {
  async fetch(request, env): Promise<Response> {
    const { pathname } = new URL(request.url);
    // Trang tĩnh đã được phục vụ trước khi tới đây; phần còn lại phải có danh tính
    const email = await verifiedEmail(request, env);
    if (!email) return problem(403, "access_required", "Hãy mở lại trang và xác nhận bằng email được phép.");

    if (pathname === "/api/copy" || pathname.startsWith("/api/copy/")) {
      const owners = env.OWNER_EMAILS.toLowerCase().split(",").map((e) => e.trim());
      if (!owners.includes(email)) return problem(403, "forbidden", "Bản sao báo cáo chỉ mở cho chủ cửa hàng.");
      if (request.method !== "GET") return problem(405, "read_only", "Bản sao chỉ để xem.");
      return readCopy(pathname.slice("/api/copy/".length), env.COPY);
    }
    if (pathname.startsWith("/api/v1/")) return forwardToShop(request, env.SHOP);
    return problem(404, "not_found", "Không có địa chỉ này.");
  },
} satisfies ExportedHandler<GatewayEnv>;
