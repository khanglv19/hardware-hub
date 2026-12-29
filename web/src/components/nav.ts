import { ChartNoAxesColumn, LayoutDashboard, type LucideIcon, PackageOpen, ReceiptText, Settings, ShieldCheck, Truck } from "lucide-react";
import type { Permission } from "@/lib/types";

export interface NavItem {
  href: string;
  label: string;
  permission: Permission;
}

export const HOME = { href: "/", label: "Tổng quan", permission: "ViewReports", icon: LayoutDashboard } as const;

/** Nhóm theo việc đang làm. Mỗi lúc chỉ mở một nhóm nên cả menu vừa màn hình thấp, không phải cuộn. */
export const NAV: { title: string; icon: LucideIcon; items: NavItem[] }[] = [
  {
    title: "Bán ra",
    icon: ReceiptText,
    items: [
      { href: "/invoices/", label: "Hóa đơn", permission: "ViewInvoices" },
      { href: "/returns/", label: "Khách trả hàng", permission: "ViewInvoices" },
      { href: "/customers/", label: "Khách hàng", permission: "ManageCustomers" },
      { href: "/customer-debts/", label: "Khách nợ", permission: "CollectDebt" },
    ],
  },
  {
    title: "Mua vào",
    icon: Truck,
    items: [
      { href: "/purchases/", label: "Nhập hàng", permission: "ReceiveGoods" },
      { href: "/supplier-returns/", label: "Trả nhà cung cấp", permission: "ReceiveGoods" },
      { href: "/suppliers/", label: "Nhà cung cấp", permission: "ManageSuppliers" },
      { href: "/supplier-debts/", label: "Nợ nhà cung cấp", permission: "ReceiveGoods" },
    ],
  },
  {
    title: "Hàng và kho",
    icon: PackageOpen,
    items: [
      { href: "/products/", label: "Hàng và giá bán", permission: "ManageProducts" },
      { href: "/bulk-prices/", label: "Đổi giá hàng loạt", permission: "ChangePrices" },
      { href: "/promotions/", label: "Khuyến mãi", permission: "ChangePrices" },
      { href: "/stock/", label: "Tồn kho", permission: "ViewReports" },
      { href: "/stock-counts/", label: "Kiểm kho", permission: "AdjustStock" },
    ],
  },
  {
    title: "Báo cáo",
    icon: ChartNoAxesColumn,
    items: [
      { href: "/sales/", label: "Doanh thu và lãi", permission: "ViewReports" },
      { href: "/aging/", label: "Tuổi nợ", permission: "ViewReports" },
    ],
  },
  {
    title: "Kiểm soát",
    icon: ShieldCheck,
    items: [
      { href: "/shifts/", label: "Các ca bán hàng", permission: "ViewAuditLog" },
      { href: "/counter-actions/", label: "Nhật ký tại quầy", permission: "ViewAuditLog" },
      { href: "/audit-log/", label: "Nhật ký thao tác", permission: "ViewAuditLog" },
    ],
  },
  {
    title: "Hệ thống",
    icon: Settings,
    items: [
      { href: "/users/", label: "Người dùng", permission: "ManageUsers" },
      { href: "/data/", label: "Nhập, xuất Excel", permission: "ImportData" },
      { href: "/backups/", label: "Sao lưu", permission: "ManageBackup" },
      { href: "/settings/", label: "Cài đặt", permission: "ManageSettings" },
    ],
  },
];

export const NAV_ITEMS: NavItem[] = [HOME, ...NAV.flatMap((g) => g.items)];
