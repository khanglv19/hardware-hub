import Link from "next/link";

export default function NotFound() {
  return (
    <main className="mx-auto max-w-lg px-6 py-24">
      <h1 className="narrow text-3xl font-semibold">Không có trang này</h1>
      <p className="mt-3 text-muted">Địa chỉ có thể đã gõ sai hoặc trang đã được đổi tên.</p>
      <Link href="/" className="mt-6 inline-block font-medium text-steel underline underline-offset-4">
        Về trang tổng quan
      </Link>
    </main>
  );
}
