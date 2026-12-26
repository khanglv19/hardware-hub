import Link from "next/link";
import { ApiError } from "@/lib/api";
import { buttonClass } from "./ui";

/** Máy cửa hàng không trả lời khi web mở từ xa: chỉ đường sang bản sao báo cáo. */
export function CopyHint({ error }: { error: unknown }) {
  if (!(error instanceof ApiError) || error.code !== "shop_offline") return null;
  return (
    <>
      <p className="text-sm text-muted">Chủ cửa hàng vẫn xem được báo cáo gửi lên lần cuối. Muốn sửa dữ liệu thì cần bật máy ở cửa hàng.</p>
      <Link href="/copy/" className={buttonClass()}>
        Xem bản sao báo cáo
      </Link>
    </>
  );
}
