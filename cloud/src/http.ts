/** Lỗi cùng dạng ProblemDetails với API ở cửa hàng, để web xử lý như nhau. */
export function problem(status: number, code: string, detail: string): Response {
  return Response.json({ status, code, detail }, { status, headers: { "Content-Type": "application/problem+json", "Cache-Control": "no-store" } });
}

export function log(message: string, fields: Record<string, unknown> = {}): void {
  console.log(JSON.stringify({ message, ...fields }));
}
