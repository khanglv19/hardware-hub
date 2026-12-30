/**
 * Ghi số trang của từng mục vào toc.json để mục lục có sẵn khi mở tệp Word.
 * Cần LibreOffice (soffice) và pdftotext. Chạy sau `npm run build`, rồi build lại lần nữa.
 */
import { execFileSync } from "node:child_process";
import { mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

import "./content.ts";
import { outline } from "./lib.ts";

const docx = join(import.meta.dirname, "../HardwareHub-tai-lieu-du-an.docx");
const folder = mkdtempSync(join(tmpdir(), "hardwarehub-toc-"));
execFileSync(process.env.SOFFICE ?? "soffice", ["--headless", "--convert-to", "pdf", "--outdir", folder, docx], { stdio: "ignore" });
const pdf = join(folder, "HardwareHub-tai-lieu-du-an.pdf");
const pages = execFileSync("pdftotext", ["-layout", pdf, "-"], { encoding: "utf8", maxBuffer: 1 << 28 }).split("\f")
  .map((page) => page.split("\n").map((line) => line.trim().replace(/\s+/g, " ")));

// Trang bìa và mục lục cũng có tên các mục, nên chỉ tìm từ trang có mục 1 trở đi, và mục sau không nằm trước mục trước
const found: Record<string, number> = {};
let from = pages.findIndex((lines) => lines.includes(outline[0].title) && !lines.includes("Mục lục") && !lines.some((line) => /\.{5}|\s\d+$/.test(line) && line.startsWith(outline[1].title)));
for (const { title } of outline) {
  const words = title.replace(/\s+/g, " ");
  // Tên dài bị xuống dòng thì so với phần đầu của tên
  const at = pages.findIndex((lines, i) => i >= from && lines.some((line, n) => line === words || (line.length > 20 && words.startsWith(line) && words === `${line} ${lines[n + 1]}`)));
  if (at < 0) throw new Error(`Không thấy mục "${title}" trong bản PDF.`);
  found[title] = at + 1;
  from = at;
}
writeFileSync(join(import.meta.dirname, "toc.json"), `${JSON.stringify(found, null, 2)}\n`);
console.log(`Đã ghi số trang của ${outline.length} mục, tài liệu có ${pages.length - 1} trang.`);
