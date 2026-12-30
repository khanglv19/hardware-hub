/** Dữ liệu API trả về. Tên trường giống các DTO trong lớp Application, viết camelCase; thời gian là giờ của cửa hàng. */

export type Permission =
  | "SellAtCounter"
  | "CancelCompletedInvoice"
  | "ManageProducts"
  | "ChangePrices"
  | "ViewCostAndProfit"
  | "ApproveOverCreditLimit"
  | "ReceiveGoods"
  | "ViewReports"
  | "ViewInvoices"
  | "ProcessReturns"
  | "ManageCustomers"
  | "ManageSuppliers"
  | "ViewAuditLog"
  | "SellOnCredit"
  | "CollectDebt"
  | "WriteOffDebt"
  | "ManageShift"
  | "AdjustStock"
  | "ApproveStockCount"
  | "ImportData"
  | "ManageUsers"
  | "ManageSettings"
  | "ManageBackup";

export interface User {
  id: string;
  username: string;
  displayName: string;
  permissions: string[];
}

export interface Dashboard {
  todayRevenue: number;
  todayInvoices: number;
  todayGrossProfit: number;
  monthRevenue: number;
  monthGrossProfit: number;
  receivables: number;
  overdueReceivables: number;
  payables: number;
  lowStockCount: number;
  negativeStockCount: number;
  stockValue: number;
  monthMissingCost: number;
  includesCost: boolean;
}

export interface SalesDay {
  date: string;
  invoices: number;
  revenue: number;
  cost: number;
  grossProfit: number;
  cash: number;
  transfer: number;
  debt: number;
  returns: number;
}

export interface ProductSales {
  productId: string;
  code: string;
  name: string;
  baseUnit: string;
  baseQuantity: number;
  revenue: number;
  grossProfit: number;
  /** Có lần bán khi hàng chưa có giá vốn nên lãi đang cao hơn thực tế. */
  missingCost: boolean;
}

export interface SalesReport {
  days: SalesDay[];
  products: ProductSales[];
  cancelledInvoices: number;
  cashExpenses: number;
  includesCost: boolean;
  revenue: number;
  cost: number;
  grossProfit: number;
  margin: number;
}

export interface StockRow {
  productId: string;
  code: string;
  name: string;
  category: string | null;
  baseUnit: string;
  onHand: number;
  minStock: number;
  averageCost: number;
  value: number;
  isLow: boolean;
  isNegative: boolean;
}

export interface DebtAging {
  partyId: string;
  code: string;
  name: string;
  phone: string | null;
  total: number;
  current: number;
  days31To60: number;
  days61To90: number;
  over90: number;
  overdue: number;
}

export type InvoiceStatus = "Completed" | "Cancelled";
export type MoneySource = "Drawer" | "Other";

export interface InvoiceListItem {
  id: string;
  number: string;
  completedAt: string;
  customerName: string;
  total: number;
  paid: number;
  debt: number;
  status: InvoiceStatus;
  cashierName: string;
}

export interface InvoiceDetail {
  id: string;
  number: string;
  completedAt: string;
  status: InvoiceStatus;
  customerName: string;
  customerPhone: string | null;
  projectName: string | null;
  receiverName: string | null;
  cashierName: string;
  lines: { productName: string; unitName: string; quantity: number; unitPrice: number; discount: number; amount: number }[];
  payments: { method: string; amount: number }[];
  subtotal: number;
  lineDiscounts: number;
  orderDiscount: number;
  roundingDiscount: number;
  total: number;
  paid: number;
  debt: number;
  cancelReason: string | null;
  cancelledAt: string | null;
  cancelledBy: string | null;
  refundedFrom: MoneySource | null;
  printCount: number;
}

export interface OpenShift {
  shiftId: string;
  cashierName: string;
  openedAt: string;
}

export interface ReturnItem {
  id: string;
  number: string;
  returnedAt: string;
  partyName: string;
  sourceNumber: string | null;
  refund: number;
  method: string;
  reason: string | null;
}

export type PriceTier = "Retail" | "Worker" | "Contractor" | "Dealer";

export interface ProductUnit {
  id: string;
  name: string;
  factor: number;
  isBase: boolean;
}

export interface ProductItem {
  id: string;
  code: string;
  name: string;
  baseUnit: string;
  onHand: number;
  isDiscontinued: boolean;
  units: (ProductUnit & { retailPrice: number | null; counterPrice: number | null })[];
}

export interface TierPrice {
  productUnitId: string;
  tier: PriceTier;
  price: number;
  /** Giá quầy bán sau khi làm tròn. */
  counterPrice: number;
}

export interface ProductDetail {
  id: string;
  code: string;
  name: string;
  aliases: string | null;
  specification: string | null;
  categoryId: string | null;
  brandId: string | null;
  minStock: number;
  location: string | null;
  soldByWeight: boolean;
  allowCutting: boolean;
  isDiscontinued: boolean;
  units: ProductUnit[];
  barcodes: string[];
  prices: TierPrice[];
  onHand: number;
  averageCost: number;
}

export interface PriceHistory {
  effectiveFrom: string;
  unitName: string;
  tier: PriceTier;
  customerName: string | null;
  price: number;
  reason: string | null;
  changedBy: string;
}

export interface NamedItem {
  id: string;
  name: string;
}

export interface Catalog {
  categories: NamedItem[];
  brands: NamedItem[];
}

export interface PriceChangePreview {
  productId: string;
  productCode: string;
  productName: string;
  productUnitId: string;
  unitName: string;
  factor: number;
  tier: PriceTier;
  oldPrice: number;
  newPrice: number;
}

export type PromotionKind = "Percent" | "AmountPerBaseUnit";

export interface PromotionProduct {
  productId: string;
  code: string;
  name: string;
}

export interface Promotion {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  kind: PromotionKind;
  value: number;
  isActive: boolean;
  products: PromotionProduct[];
  discountText: string;
  statusText: string;
}

export interface Customer {
  id: string;
  code: string;
  name: string;
  phone: string | null;
  address: string | null;
  tier: PriceTier;
  creditLimit: number;
  maxDebtDays: number | null;
  isActive: boolean;
  isWalkIn: boolean;
  note: string | null;
  currentDebt: number;
}

export interface CustomerProject {
  id: string;
  name: string;
  address: string | null;
}

export interface Supplier {
  id: string;
  code: string;
  name: string;
  phone: string | null;
  address: string | null;
  note: string | null;
  isActive: boolean;
  payable: number;
}

export interface ShiftReview {
  shiftId: string;
  cashierName: string;
  openedAt: string;
  closedAt: string | null;
  expectedCash: number | null;
  countedCash: number | null;
  variance: number | null;
  /** Tiền chi vặt còn hiệu lực. */
  expenses: number;
  /** Số khoản chi vặt đã ghi, tính cả khoản đã hủy. */
  expenseCount: number;
  removals: number;
  reprints: number;
  quickReturns: number;
  /** Các dấu hiệu, cách nhau bằng dấu phẩy, hoặc "None". */
  flags: string;
}

export interface ShiftExpense {
  number: string;
  at: string;
  amount: number;
  note: string;
  /** Khác null là khoản này đã hủy. */
  cancelReason: string | null;
}

export interface CounterAction {
  at: string;
  cashierName: string;
  shiftId: string | null;
  documentNumber: string;
  kind: string;
  productName: string | null;
  unitName: string | null;
  quantityBefore: number | null;
  quantityAfter: number | null;
  details: string | null;
}

export interface PurchaseListItem {
  id: string;
  number: string | null;
  receivedAt: string;
  supplierName: string;
  supplierReference: string | null;
  total: number;
  paid: number;
  payable: number;
}

export interface PurchaseDetail {
  id: string;
  number: string | null;
  receivedAt: string;
  supplierName: string;
  supplierPhone: string | null;
  supplierReference: string | null;
  createdByName: string;
  lines: { productName: string; unitName: string; quantity: number; unitCost: number; actualBaseQuantity: number | null; baseQuantity: number; amount: number }[];
  goodsTotal: number;
  freightCost: number;
  total: number;
  paid: number;
  paymentMethod: string | null;
  payable: number;
}

export type StockCountStatus = "Counting" | "Approved" | "Cancelled";

export interface StockCountListItem {
  id: string;
  number: string;
  scope: string;
  startedAt: string;
  status: StockCountStatus;
  lines: number;
  counted: number;
  variances: number;
  approvedAt: string | null;
}

export interface StockCountLine {
  id: string;
  code: string;
  name: string;
  baseUnit: string;
  /** Tồn trên sổ lúc bắt đầu kiểm. */
  snapshot: number;
  counted: number | null;
  variance: number | null;
  varianceValue: number;
  note: string | null;
}

export interface StockCount {
  id: string;
  number: string;
  scope: string;
  startedAt: string;
  status: StockCountStatus;
  createdByName: string;
  approvedAt: string | null;
  approvedByName: string | null;
  note: string | null;
  lines: StockCountLine[];
  includesCost: boolean;
  counted: number;
  surplus: number;
  shortage: number;
}

export interface Debtor {
  partyId: string;
  code: string;
  name: string;
  phone: string | null;
  outstanding: number;
  overdue: number;
  oldestOpenAt: string | null;
  creditLimit: number;
}

export interface OpenDebtItem {
  id: string;
  documentNumber: string;
  incurredAt: string;
  dueDate: string | null;
  original: number;
  outstanding: number;
  isOverdue: boolean;
  projectName: string | null;
}

export interface DebtStatement {
  openingBalance: number;
  closingBalance: number;
  lines: { at: string; documentNumber: string; description: string; increase: number; decrease: number; balance: number }[];
}

export type ImportKind = "Products" | "Customers" | "Suppliers" | "OpeningStock";
export type ExportKind = "PriceList" | "Stock" | "Receivables" | "Payables" | "Invoices" | "SalesReport";

export interface ImportPreview {
  rows: { rowNumber: number; status: "Ok" | "Error" | "Duplicate"; summary: string; message: string | null }[];
  valid: number;
  unknownHeaders: string[];
}

export interface UserAccount {
  id: string;
  username: string;
  displayName: string;
  /** Các vai trò cách nhau bằng dấu phẩy, ví dụ "Manager, Cashier". */
  roles: string;
  isActive: boolean;
  isAdmin: boolean;
  permissions: Permission[];
}

export interface AuditEntry {
  at: string;
  userName: string;
  action: string;
  details: string | null;
}

export interface Backup {
  path: string;
  createdAt: string;
  sizeBytes: number;
}

/** Tình trạng gửi bản sao báo cáo lên cloud, xem từ máy cửa hàng. */
export interface ReportCopyStatus {
  enabled: boolean;
  lastSentAt: string | null;
  error: string | null;
}

/** Bản sao báo cáo đọc từ cloud khi máy cửa hàng tắt. */
export interface CopyManifest {
  asOf: string;
  storeName: string;
  sections: string[];
}

export interface CopyOverview {
  date: string;
  figures: Dashboard;
}

export interface CopySalesMonth {
  days: SalesDay[];
  topProducts: ProductSales[];
}

export interface Settings {
  store: {
    name: string;
    address: string | null;
    phone: string | null;
    bankInfo: string | null;
    invoiceFooter: string;
    allowNegativeStock: boolean;
    roundingUnit: number;
    priceRoundingThreshold: number;
    priceUnitAbove: number;
    priceUnitBelow: number;
    defaultCustomerDebtDays: number;
    cashFloat: number;
    flagVarianceAmount: number;
    flagRemovalCount: number;
    flagQuickReturnMinutes: number;
  };
  backup: { folder: string; keepDays: number; intervalHours: number };
}
