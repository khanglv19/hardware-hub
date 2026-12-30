/**
 * Đọc cấu trúc CSDL từ ảnh chụp mô hình của EF Core, nên sơ đồ, danh sách index và khóa ngoại trong tài liệu luôn khớp code.
 * Thêm migration xong chạy lại `npm run build` là có số liệu mới.
 */
import { readFileSync, readdirSync } from "node:fs";

import { TABLES } from "./tables.ts";

const MIGRATIONS = `${import.meta.dirname}/../../src/HardwareHub.Infrastructure/Persistence/Migrations/`;

export interface Column { name: string; type: string; nullable: boolean }
/** `includes`: cột chép kèm vào index để đọc xong ngay ở index, không phải mở lại từng dòng của bảng. */
export interface Index { table: string; columns: string[]; includes: string[]; unique: boolean; filter?: string }
export interface ForeignKey { from: string; columns: string[]; to: string; onDelete: string; one: boolean }
export interface Schema { tables: Map<string, Column[]>; indexes: Index[]; foreignKeys: ForeignKey[] }

const strings = (text: string) => [...text.matchAll(/"([^"]+)"/g)].map((m) => m[1]);

function read(): Schema {
  const text = readFileSync(`${MIGRATIONS}HardwareHubDbContextModelSnapshot.cs`, "utf8").replace(/\r/g, "");
  const blocks = text.split(/\n {12}modelBuilder\.Entity\(/).slice(1).map((block) => ({ entity: strings(block)[0], block }));
  const tableOf = new Map<string, string>();
  const tables = new Map<string, Column[]>();
  const indexes: Index[] = [];
  const foreignKeys: ForeignKey[] = [];

  for (const { entity, block } of blocks) {
    const named = block.match(/b\.ToTable\("([^"]+)", "([^"]+)"/);
    if (!named) continue;
    const table = `${named[2]}.${named[1]}`;
    tableOf.set(entity, table);
    const key = strings(block.match(/b\.HasKey\(([^)]*)\)/)?.[1] ?? "");
    const columns = [...block.matchAll(/^ {20}b\.Property<([^\n]+)>\("(\w+)"\)([\s\S]*?);\n/gm)].map(([, clr, name, rest]) => ({
      name,
      type: rest.match(/HasColumnType\("([^"]+)"\)/)?.[1] ?? "?",
      nullable: !key.includes(name) && !rest.includes("IsRequired()") && (clr.endsWith("?") || clr === "string" || clr === "byte[]"),
    }));
    tables.set(table, columns);
    for (const [, on, rest] of block.matchAll(/^ {20}b\.HasIndex\(([^)]*)\)([\s\S]*?);\n/gm)) {
      const includes = strings(block.match(new RegExp(`IncludeProperties\\(b\\.HasIndex\\(${on}\\), new\\[\\] \\{([^}]*)\\}`))?.[1] ?? "");
      indexes.push({ table, columns: strings(on), includes, unique: rest.includes("IsUnique()"), filter: rest.match(/HasFilter\("([^"]+)"\)/)?.[1] });
    }
  }
  for (const { entity, block } of blocks) {
    for (const [, target, rest] of block.matchAll(/b\.HasOne\("([^"]+)"[^)]*\)([\s\S]*?);\n/g)) {
      foreignKeys.push({
        from: tableOf.get(entity)!,
        columns: strings(rest.match(/HasForeignKey\(([^)]*)\)/)![1]).filter((name) => !name.includes(".")),
        to: tableOf.get(target)!,
        onDelete: rest.includes("DeleteBehavior.Cascade") ? "Xóa theo" : "Chặn xóa",
        one: rest.includes(".WithOne("),
      });
    }
  }
  return { tables, indexes, foreignKeys };
}

export const SCHEMA = read();

export const MIGRATION_NAMES = readdirSync(MIGRATIONS)
  .map((name) => name.match(/^(\d{14})_(\w+)\.cs$/))
  .filter((m) => m !== null)
  .map((m) => ({ at: m[1], name: m[2] }))
  .sort((a, b) => a.at.localeCompare(b.at));

/** Từ điển dữ liệu viết tay trong tables.ts phải khớp mô hình: thiếu hay thừa cột, sai kiểu, sai chỗ trống thì dừng. */
export function checkDictionary(): void {
  const wrong: string[] = [];
  for (const name of SCHEMA.tables.keys()) if (!TABLES.some((t) => t.name === name)) wrong.push(`${name}: chưa mô tả bảng`);
  for (const table of TABLES) {
    const real = SCHEMA.tables.get(table.name);
    if (!real) { wrong.push(`${table.name}: không có trong mô hình`); continue; }
    for (const c of real) {
      const written = table.columns.find(([name]) => name === c.name);
      const type = c.type + (c.nullable ? ", có thể trống" : "");
      if (!written) wrong.push(`${table.name}.${c.name}: chưa mô tả`);
      else if (written[1] !== type) wrong.push(`${table.name}.${c.name}: tài liệu ghi "${written[1]}", mô hình là "${type}"`);
    }
    for (const [name] of table.columns) if (!real.some((c) => c.name === name)) wrong.push(`${table.name}.${name}: cột không còn`);
  }
  if (wrong.length > 0) throw new Error(`tables.ts không khớp CSDL:\n${wrong.join("\n")}`);
}
