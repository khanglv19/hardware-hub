import { BadgePercent, Boxes, ClipboardList, Contact, type LucideIcon, Hourglass, LayoutDashboard, PackageSearch, ReceiptText, ShieldAlert, Tags, TrendingUp, Truck, Undo2 } from "lucide-react";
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
];

export const NAV_ITEMS = NAV.flatMap((g) => g.items);
