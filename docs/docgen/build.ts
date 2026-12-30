/**
 * Tạo docs/HardwareHub-tai-lieu-du-an.docx. Nội dung nằm trong parts/, mỗi tệp vài mục.
 * Thiếu bảng, cột, endpoint hay hình thì dừng và nói rõ thiếu gì, nên tài liệu không lệch khỏi code.
 */
import { existsSync, readFileSync, writeFileSync } from "node:fs";

import JSZip from "jszip";
import {
  AlignmentType, BorderStyle, Document, Footer, Header, Packer, PageNumber, Paragraph, TableOfContents, TextRun,
} from "docx";

import { content } from "./content.ts";
import { BRAND, FONT, numbering, outline, pageBreak, type Block } from "./lib.ts";

const DATE = "30/12/2026";
const GREY = "56656F";
/** Số trang của từng mục, do `npm run toc` ghi ra. Mục chưa có số trang thì để trống. */
const PAGES = `${import.meta.dirname}/toc.json`;

const centered = (text: string, size: number, options: { bold?: boolean; color?: string; before?: number; after?: number } = {}) =>
  new Paragraph({
    alignment: AlignmentType.CENTER,
    spacing: { before: options.before ?? 0, after: options.after ?? 80 },
    children: [new TextRun({ text, font: FONT, size, bold: options.bold, color: options.color })],
  });

const pages: Record<string, number> = existsSync(PAGES) ? JSON.parse(readFileSync(PAGES, "utf8")) : {};
const cover: (Block | TableOfContents)[] = [
  centered("Tài liệu dự án", 28, { bold: true, color: GREY, before: 2800 }),
  centered("HardwareHub", 72, { bold: true, color: BRAND, before: 240 }),
  centered("Hệ thống quản lý vật tư điện nước và kim khí", 32, { before: 120, after: 300 }),
  centered("Phân tích nghiệp vụ, đặc tả yêu cầu, thiết kế, cài đặt và sử dụng", 24, { color: GREY, after: 300 }),
  centered(".NET 10, WinUI 3, SQL Server, Next.js 16, Cloudflare", 22, { color: GREY, after: 2300 }),
  centered("Tác giả: Khang", 22),
  centered(`Ngày: ${DATE}`, 22),
  centered("Mã nguồn: https://github.com/khanglv19/hardware-hub", 22),
  pageBreak(),
  new Paragraph({ children: [new TextRun({ text: "Mục lục", font: FONT, size: 32, bold: true, color: BRAND })], spacing: { after: 200 } }),
  new TableOfContents("Mục lục", {
    hyperlink: true,
    headingStyleRange: "1-2",
    beginDirty: false,
    cachedEntries: outline.map(({ title, level, anchor }) => ({ title, level, href: anchor, page: pages[title] })),
  }),
];

const heading = (size: number, color: string) => ({ font: FONT, size, bold: true, color });
const document = new Document({
  creator: "Khang",
  title: "HardwareHub: tài liệu dự án",
  styles: {
    default: {
      document: { run: { font: FONT, size: 22 } },
      heading1: {
        run: heading(34, BRAND),
        paragraph: { spacing: { before: 120, after: 200 }, keepNext: true, border: { bottom: { style: BorderStyle.SINGLE, size: 8, color: BRAND, space: 6 } } },
      },
      heading2: { run: heading(26, "16323F"), paragraph: { spacing: { before: 280, after: 120 }, keepNext: true } },
      heading3: { run: heading(22, BRAND), paragraph: { spacing: { before: 200, after: 80 }, keepNext: true } },
    },
    paragraphStyles: [
      { id: "footerText", name: "Chân trang", basedOn: "Normal", run: { font: FONT, size: 18, color: GREY } },
      { id: "TOC1", name: "toc 1", basedOn: "Normal", run: { bold: true }, paragraph: { spacing: { before: 60 } } },
      { id: "TOC2", name: "toc 2", basedOn: "Normal", paragraph: { indent: { left: 280 } } },
    ],
  },
  numbering: { config: numbering() },
  sections: [
    {
      properties: {
        page: { size: { width: 11906, height: 16838 }, margin: { top: 1440, bottom: 1440, left: 1440, right: 1440 } },
        titlePage: true,
      },
      headers: {
        default: new Header({ children: [new Paragraph({ alignment: AlignmentType.RIGHT, children: [new TextRun({ text: `HardwareHub: tài liệu dự án, ${DATE}`, font: FONT, size: 18, color: GREY })] })] }),
      },
      footers: {
        default: new Footer({
          children: [new Paragraph({ style: "footerText", alignment: AlignmentType.CENTER, children: ["Trang ", PageNumber.CURRENT, " / ", PageNumber.TOTAL_PAGES].map((part) => new TextRun({ children: [part] })) })],
        }),
      },
      children: [...cover, ...content],
    },
  ],
});

// Bỏ các mục thư mục trong tệp nén: Word mở qua dịch vụ soạn chung có lúc từ chối tệp còn chúng
const zip = await JSZip.loadAsync(await Packer.toBuffer(document));
for (const [name, entry] of Object.entries(zip.files)) if (entry.dir) delete zip.files[name];
writeFileSync(`${import.meta.dirname}/../HardwareHub-tai-lieu-du-an.docx`, await zip.generateAsync({ type: "nodebuffer", compression: "DEFLATE" }));

const missing = outline.filter(({ title }) => !pages[title]).length;
console.log(`Đã tạo tài liệu: ${outline.length} mục.${missing > 0 ? ` ${missing} mục chưa có số trang, chạy npm run toc.` : ""}`);
