import { ArchiveRestore, BadgePercent, Boxes, ClipboardCheck, ClipboardList, Contact, FileSpreadsheet, HandCoins, History, type LucideIcon, Hourglass, LayoutDashboard, PackagePlus, PackageSearch, PackageX, ReceiptText, Settings, ShieldAlert, Tags, TrendingUp, Truck, Undo2, UsersRound, WalletCards } from "lucide-react";
import type { Permission } from "@/lib/types";

export interface NavItem {
  href: string;
  label: string;
  icon: LucideIcon;
  permission: Permission;
}

export const NAV: { title: string; items: NavItem[] }[] = [
  {
    title: "Báo cáo",
    items: [
      { href: "/", label: "Tổng quan", icon: LayoutDashboard, permission: "ViewReports" },
      { href: "/sales/", label: "Doanh thu và lãi", icon: TrendingUp, permission: "ViewReports" },
      { href: "/stock/", label: "Tồn kho", icon: Boxes, permission: "ViewReports" },
      { href: "/aging/", label: "Tuổi nợ", icon: Hourglass, permission: "ViewReports" },
    ],
  },
  {
    title: "Chứng từ",
    items: [
      { href: "/invoices/", label: "Hóa đơn", icon: ReceiptText, permission: "ViewInvoices" },
      { href: "/returns/", label: "Khách trả hàng", icon: Undo2, permission: "ViewInvoices" },
      { href: "/purchases/", label: "Nhập hàng", icon: PackagePlus, permission: "ReceiveGoods" },
      { href: "/supplier-returns/", label: "Trả nhà cung cấp", icon: PackageX, permission: "ReceiveGoods" },
      { href: "/stock-counts/", label: "Kiểm kho", icon: ClipboardCheck, permission: "AdjustStock" },
    ],
  },
  {
    title: "Công nợ",
    items: [
      { href: "/customer-debts/", label: "Khách nợ", icon: HandCoins, permission: "CollectDebt" },
      { href: "/supplier-debts/", label: "Nợ nhà cung cấp", icon: WalletCards, permission: "ReceiveGoods" },
    ],
  },
  {
    title: "Hàng hóa",
    items: [
      { href: "/products/", label: "Hàng và giá bán", icon: PackageSearch, permission: "ManageProducts" },
      { href: "/bulk-prices/", label: "Đổi giá hàng loạt", icon: Tags, permission: "ChangePrices" },
      { href: "/promotions/", label: "Khuyến mãi", icon: BadgePercent, permission: "ChangePrices" },
    ],
  },
  {
    title: "Đối tác",
    items: [
      { href: "/customers/", label: "Khách hàng", icon: Contact, permission: "ManageCustomers" },
      { href: "/suppliers/", label: "Nhà cung cấp", icon: Truck, permission: "ManageSuppliers" },
    ],
  },
  {
    title: "Kiểm soát quầy",
    items: [
      { href: "/shifts/", label: "Các ca bán hàng", icon: ShieldAlert, permission: "ViewAuditLog" },
      { href: "/counter-actions/", label: "Nhật ký tại quầy", icon: ClipboardList, permission: "ViewAuditLog" },
    ],
  },
  {
    title: "Hệ thống",
    items: [
      { href: "/data/", label: "Nhập, xuất Excel", icon: FileSpreadsheet, permission: "ImportData" },
      { href: "/users/", label: "Người dùng", icon: UsersRound, permission: "ManageUsers" },
      { href: "/audit-log/", label: "Nhật ký thao tác", icon: History, permission: "ViewAuditLog" },
      { href: "/backups/", label: "Sao lưu", icon: ArchiveRestore, permission: "ManageBackup" },
      { href: "/settings/", label: "Cài đặt", icon: Settings, permission: "ManageSettings" },
    ],
  },
];

export const NAV_ITEMS = NAV.flatMap((g) => g.items);
