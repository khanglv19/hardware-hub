/**
 * Vẽ sơ đồ trong thư mục diagrams ra img/diagram-*.png. Sơ đồ quan hệ các bảng (erd-*) tự sinh từ mô hình EF Core.
 * Chỉ cần chạy khi sửa sơ đồ hoặc đổi CSDL. Cần Java 11 trở lên; PlantUML tự tải về .tools ở lần đầu.
 * Vẽ riêng vài sơ đồ: npm run diagrams -- seq-checkout erd-sales
 */
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";

import { SCHEMA } from "./schema.ts";

const VERSION = "1.2026.10";
const SHA256 = "71972b58fe9208a78bbed614c806042b8404ca5f24022581d986bd9a1cc9463e";
const here = import.meta.dirname;
const jar = join(here, ".tools", `plantuml-${VERSION}.jar`);

async function plantuml(): Promise<string> {
  if (existsSync(jar)) return jar;
  mkdirSync(join(here, ".tools"), { recursive: true });
  const response = await fetch(`https://repo1.maven.org/maven2/net/sourceforge/plantuml/plantuml/${VERSION}/plantuml-${VERSION}.jar`);
  if (!response.ok) throw new Error(`Không tải được PlantUML: ${response.status}`);
  const bytes = Buffer.from(await response.arrayBuffer());
  if (createHash("sha256").update(bytes).digest("hex") !== SHA256) throw new Error("Tệp PlantUML tải về không đúng mã kiểm tra.");
  writeFileSync(jar, bytes);
  return jar;
}

/** Mỗi sơ đồ ERD: các bảng vẽ đủ khóa và cột chính; bảng ở sơ đồ khác chỉ vẽ tên. */
const ERDS: Record<string, string[]> = {
  "erd-catalog": ["catalog.Categories", "catalog.Brands", "catalog.Products", "catalog.ProductUnits", "catalog.ProductBarcodes", "pricing.PriceEntries", "pricing.Promotions", "pricing.PromotionItems"],
  "erd-sales": ["sales.CounterOrders", "sales.CounterOrderLines", "sales.CounterActions", "sales.SalesInvoices", "sales.SalesInvoiceLines", "sales.SalesPayments", "sales.SalesReturns", "sales.SalesReturnLines"],
  "erd-stock": ["purchasing.PurchaseReceipts", "purchasing.PurchaseReceiptLines", "purchasing.PurchaseReturns", "purchasing.PurchaseReturnLines", "inventory.StockItems", "inventory.StockMovements", "inventory.StockCounts", "inventory.StockCountLines"],
  "erd-money": ["partners.Customers", "partners.CustomerProjects", "partners.Suppliers", "debts.DebtItems", "debts.DebtPayments", "debts.DebtAllocations", "cash.Shifts", "cash.CashTransactions", "identity.Users", "identity.LoginSessions"],
};

/** Cột chính ngoài khóa, để người đọc nhận ra bảng. */
const KEY_COLUMNS = ["Number", "Code", "Name", "Username", "Status", "Price", "Factor", "Quantity", "UnitPrice", "UnitCost", "Amount", "OnHand", "AverageCost", "Kind", "Type", "Tier", "PartyType", "PartyId", "OriginalAmount", "SettledAmount", "CreditLimit", "OpeningCash", "CountedCash", "Method", "Direction", "TokenHash", "SnapshotQuantity", "Counted", "Restock", "StartDate", "EndDate", "SourceDocumentId"];

function erd(tables: string[]): string {
  const id = (name: string) => name.replace(".", "_");
  const links = SCHEMA.foreignKeys.filter((f) => tables.includes(f.from));
  const outside = [...new Set(links.map((f) => f.to))].filter((name) => !tables.includes(name) && name !== "catalog.Products" && name !== "identity.Users");
  const entity = (name: string) => {
    const columns = SCHEMA.tables.get(name)!;
    const foreign = new Set(SCHEMA.foreignKeys.filter((f) => f.from === name).flatMap((f) => f.columns));
    const lines = columns
      .filter((c) => c.name !== "Id" && (foreign.has(c.name) || KEY_COLUMNS.includes(c.name)))
      .map((c) => `  ${foreign.has(c.name) ? "FK " : ""}${c.name}${c.nullable ? " ?" : ""}`);
    return `entity "${name}" as ${id(name)} {\n  PK Id\n  --\n${lines.join("\n")}\n}`;
  };
  return [
    "@startuml",
    "!include _style.puml",
    "skinparam linetype polyline",
    "skinparam defaultTextAlignment left",
    ...tables.map(entity),
    ...outside.map((name) => `entity "${name}" as ${id(name)} #F3F6F8`),
    ...links.filter((f) => tables.includes(f.to) || outside.includes(f.to)).map((f) => {
      const optional = SCHEMA.tables.get(f.from)!.find((c) => c.name === f.columns[0])!.nullable;
      return `${id(f.to)} ${optional ? "|o" : "||"}--${f.one ? "o|" : "o{"} ${id(f.from)}`;
    }),
    "@enduml",
    "",
  ].join("\n");
}

const sources = join(here, "diagrams");
for (const [name, tables] of Object.entries(ERDS)) writeFileSync(join(sources, `${name}.puml`), erd(tables));

const wanted = process.argv.slice(2);
const names = readdirSync(sources).filter((f) => f.endsWith(".puml") && !f.startsWith("_")).map((f) => f.slice(0, -5)).filter((n) => wanted.length === 0 || wanted.includes(n));
const unknown = wanted.filter((n) => !names.includes(n));
if (unknown.length > 0) throw new Error(`Không có sơ đồ: ${unknown.join(", ")}`);

const out = mkdtempSync(join(here, ".tools-"));
try {
  // Gấp đôi số điểm ảnh để chữ in ra vẫn nét
  execFileSync("java", ["-Djava.awt.headless=true", "-jar", await plantuml(), "-charset", "UTF-8", "-Sdpi=192", "-failfast2", "-tpng", "-o", out, ...names.map((n) => join(sources, `${n}.puml`))], { stdio: ["ignore", "inherit", "inherit"] });
  for (const name of names) renameSync(join(out, `${name}.png`), join(here, "img", `diagram-${name}.png`));
} finally {
  rmSync(out, { recursive: true, force: true });
}
console.log(`Đã vẽ ${names.length} sơ đồ.`);
