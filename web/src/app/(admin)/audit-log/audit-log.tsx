"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { inputClass, PageHeader, Panel, SearchBox } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, dateTime, todayIso } from "@/lib/format";
import { useDebounced } from "@/lib/hooks";
import type { AuditEntry } from "@/lib/types";

const LIMIT = 1000;

const actions: Record<string, string> = {
  SignIn: "Đăng nhập",
  SignOut: "Đăng xuất",
  ChangeOwnPassword: "Đổi mật khẩu của mình",
  CreateOwnerAccount: "Tạo tài khoản quản trị đầu tiên",
  SaveUser: "Thêm, sửa người dùng",
  EnsureShiftOpen: "Mở ca",
  OpenShift: "Mở ca với tiền dự phòng khác",
  RecordExpense: "Chi vặt từ két",
  CancelExpense: "Hủy khoản chi vặt",
  CloseOutShift: "Kết toán ca",
  CheckoutOrder: "Bán hàng",
  CancelInvoice: "Hủy hóa đơn",
  PrintInvoice: "In hóa đơn",
  CreateSalesReturn: "Khách trả hàng",
  QuickAddCustomer: "Thêm khách tại quầy",
  CollectCustomerDebt: "Thu nợ khách",
  WriteOffCustomerDebt: "Xóa nợ khách",
  ReceiveGoods: "Nhập hàng",
  CreatePurchaseReturn: "Trả hàng nhà cung cấp",
  PaySupplier: "Trả nợ nhà cung cấp",
  StartStockCount: "Bắt đầu kiểm kho",
  RecordStockCounts: "Lưu số đếm",
  ApproveStockCount: "Duyệt kiểm kho",
  CancelStockCount: "Hủy phiếu kiểm kho",
  CreateProduct: "Thêm mặt hàng",
  UpdateProduct: "Sửa mặt hàng",
  AddCategory: "Thêm nhóm hàng",
  AddBrand: "Thêm thương hiệu",
  SetProductPrices: "Sửa giá bán",
  ApplyBulkPriceChange: "Đổi giá hàng loạt",
  SavePromotion: "Thêm, sửa khuyến mãi",
  SaveCustomer: "Thêm, sửa khách hàng",
  AddCustomerProject: "Thêm công trình của khách",
  SaveSupplier: "Thêm, sửa nhà cung cấp",
  ImportData: "Nhập Excel",
  SaveStoreSettings: "Sửa cài đặt",
};

export function AuditLog() {
  const [range, setRange] = useState(() => ({ from: addDays(todayIso(), -7), to: todayIso() }));
  const [action, setAction] = useState("");
  const [search, setSearch] = useState("");
  const filter = { ...range, action, search: useDebounced(search.trim()) };
  const entries = useQuery({ queryKey: ["audit-log", filter], queryFn: () => api.get<AuditEntry[]>("audit-log", filter), placeholderData: keepPreviousData });

  return (
    <>
      <PageHeader title="Nhật ký thao tác" description="Ai đã làm gì, lúc nào. Thao tác trên giỏ hàng nằm ở Nhật ký tại quầy." />
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <DateRange value={range} onChange={setRange} />
        <select aria-label="Việc đã làm" className={`${inputClass} sm:w-auto`} value={action} onChange={(e) => setAction(e.target.value)}>
          <option value="">Mọi việc</option>
          {Object.entries(actions)
            .sort((a, b) => a[1].localeCompare(b[1], "vi"))
            .map(([value, label]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
        </select>
        <SearchBox label="Tên người hoặc nội dung" value={search} onChange={setSearch} />
      </div>
      <Panel>
        {entries.data?.length === LIMIT && <p className="mb-3 text-sm text-oxide">Chỉ hiện {LIMIT} dòng mới nhất. Hãy chọn khoảng ngày ngắn hơn để xem hết.</p>}
        <DataTable<AuditEntry>
          label="Nhật ký thao tác"
          rows={entries.data}
          error={entries.error}
          busy={entries.isPlaceholderData}
          rowKey={(_, index) => String(index)}
          empty="Không có thao tác nào khớp với bộ lọc."
          columns={[
            { header: "Lúc", cell: (e) => dateTime(e.at) },
            { header: "Người làm", cell: (e) => e.userName },
            { header: "Việc đã làm", wrap: true, cell: (e) => actions[e.action] ?? e.action },
            {
              header: "Chi tiết",
              wrap: true,
              hideBelow: "sm",
              cell: (e) =>
                e.details && (
                  <details>
                    <summary className="text-steel">Xem</summary>
                    <p className="mt-1 max-w-md text-xs break-all text-muted">{e.details}</p>
                  </details>
                ),
            },
          ]}
        />
      </Panel>
    </>
  );
}
