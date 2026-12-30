import { existsSync, readFileSync } from "node:fs";

import {
  AlignmentType, BookmarkEnd, BookmarkStart, BorderStyle, HeadingLevel, ImageRun, LevelFormat, PageBreak, Paragraph, ShadingType, Table, TableCell,
  TableRow, TextRun, WidthType, type IParagraphOptions, type IRunOptions,
} from "docx";

export type Block = Paragraph | Table;

export const FONT = "Arial";
const MONO = "Courier New"; // cùng Arial là hai phông có bản thay thế đúng cỡ trên Linux, nên số trang mục lục khớp với Word
export const BRAND = "1F4C68";
const CONTENT_WIDTH = 9026; // khổ A4, lề 1 inch, đơn vị DXA
const IMAGE_WIDTH = 600; // điểm ảnh
const IMAGES = `${import.meta.dirname}/img/`;

const numbered: string[] = [];

/** Chữ có định dạng đơn giản: **đậm** và `tên trong code` (màu xanh). */
function runs(text: string, base: IRunOptions = {}, codeSize = base.size): TextRun[] {
  return text
    .split(/(\*\*[^*]+\*\*|`[^`]+`)/)
    .filter(Boolean)
    .map((part) => {
      if (part.startsWith("**")) return new TextRun({ font: FONT, ...base, text: part.slice(2, -2), bold: true });
      if (part.startsWith("`")) return new TextRun({ font: FONT, ...base, size: codeSize, text: part.slice(1, -1), color: base.color ?? BRAND });
      return new TextRun({ font: FONT, ...base, text: part });
    });
}

const spacer = () => new Paragraph({ children: [], spacing: { after: 120 } });

/** Các mục cấp 1 và 2 theo thứ tự, để dựng sẵn mục lục. */
export const outline: { level: 1 | 2; title: string; anchor: string }[] = [];

function heading(level: 1 | 2, text: string): (BookmarkStart | TextRun | BookmarkEnd)[] {
  const anchor = `muc${outline.length + 1}`;
  outline.push({ level, title: text, anchor });
  // Lớp Bookmark của docx gán cùng một số cho mọi dấu trang, nên tự đánh số
  return [new BookmarkStart(anchor, outline.length), new TextRun(text), new BookmarkEnd(outline.length)];
}

export const h1 = (text: string) => new Paragraph({ heading: HeadingLevel.HEADING_1, pageBreakBefore: true, children: heading(1, text) });
export const h2 = (text: string) => new Paragraph({ heading: HeadingLevel.HEADING_2, children: heading(2, text) });
export const h3 = (text: string) => new Paragraph({ heading: HeadingLevel.HEADING_3, children: [new TextRun(text)] });
export const p = (text: string, options: IParagraphOptions = {}) =>
  new Paragraph({ children: runs(text), spacing: { after: 120, line: 300 }, ...options });
/** Đoạn dẫn vào bảng hay hình ngay sau nó, luôn nằm cùng trang với phần đó. */
export const lead = (text: string) => p(text, { keepNext: true });
export const pageBreak = () => new Paragraph({ children: [new PageBreak()] });

export const bullets = (items: string[]) =>
  items.map((item) => new Paragraph({ numbering: { reference: "bullets", level: 0 }, children: runs(item), spacing: { after: 60, line: 290 } }));

export function steps(items: string[]): Paragraph[] {
  const reference = `steps${numbered.length}`;
  numbered.push(reference);
  return items.map((item) => new Paragraph({ numbering: { reference, level: 0 }, children: runs(item), spacing: { after: 80, line: 290 } }));
}

/** `whole`: giữ cả bảng trên một trang, dùng cho bảng ngắn. Bảng thường chỉ giữ dòng tiêu đề đi cùng hai dòng đầu. */
export function table(headers: string[], rows: string[][], ratios: number[], whole = false): Block[] {
  const total = ratios.reduce((sum, ratio) => sum + ratio, 0);
  const widths = ratios.map((ratio) => Math.floor((ratio / total) * CONTENT_WIDTH));
  const line = { style: BorderStyle.SINGLE, size: 4, color: "D2D9DD" };
  const cell = (text: string, column: number, keepNext: boolean, fill?: string, run: IRunOptions = {}) =>
    new TableCell({
      borders: { top: line, bottom: line, left: line, right: line },
      width: { size: widths[column], type: WidthType.DXA },
      shading: fill ? { fill, type: ShadingType.CLEAR, color: "auto" } : undefined,
      margins: { top: 70, bottom: 70, left: 110, right: 110 },
      children: text.split("\n").map((part) => new Paragraph({ children: runs(part, { size: 20, ...run }, 18), spacing: { after: 40 }, keepNext })),
    });
  return [
    new Table({
      width: { size: CONTENT_WIDTH, type: WidthType.DXA },
      columnWidths: widths,
      rows: [
        new TableRow({ tableHeader: true, cantSplit: true, children: headers.map((text, i) => cell(text, i, true, BRAND, { bold: true, color: "FFFFFF" })) }),
        ...rows.map((row, at) => new TableRow({ cantSplit: true, children: row.map((text, i) => cell(text, i, at < rows.length - 1 && (whole || at === 0))) })),
      ],
    }),
    spacer(),
  ];
}

function panel(children: Paragraph[], fill: string, accent: string): Block[] {
  const none = { style: BorderStyle.SINGLE, size: 4, color: fill };
  return [
    new Table({
      width: { size: CONTENT_WIDTH, type: WidthType.DXA },
      columnWidths: [CONTENT_WIDTH],
      rows: [
        new TableRow({
          children: [
            new TableCell({
              width: { size: CONTENT_WIDTH, type: WidthType.DXA },
              shading: { fill, type: ShadingType.CLEAR, color: "auto" },
              borders: { top: none, bottom: none, right: none, left: { style: BorderStyle.SINGLE, size: 24, color: accent } },
              margins: { top: 100, bottom: 100, left: 180, right: 180 },
              children,
            }),
          ],
        }),
      ],
    }),
    spacer(),
  ];
}

export const note = (text: string) => panel([p(text, { spacing: { after: 40, line: 290 } })], "E4EDF2", BRAND);
export const code = (text: string) =>
  panel(
    text.split("\n").map((line) => new Paragraph({ children: [new TextRun({ text: line || " ", font: MONO, size: 18 })], spacing: { after: 0, line: 250 } })),
    "F4F6F8",
    "D2D9DD",
  );

const caption = (text: string) =>
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 200 }, children: [new TextRun({ text, italics: true, size: 19, color: "56656F", font: FONT })] });

const IMAGE_HEIGHT = 780; // điểm ảnh, vừa một trang A4 kèm chú thích

function sizeOf(data: Buffer): { type: "png" | "jpg"; width: number; height: number } {
  if (data.readUInt32BE(0) === 0x89504e47) return { type: "png", width: data.readUInt32BE(16), height: data.readUInt32BE(20) };
  for (let at = 2; at < data.length; at += 2 + data.readUInt16BE(at + 2)) {
    const marker = data[at + 1];
    if (marker >= 0xc0 && marker <= 0xc3) return { type: "jpg", width: data.readUInt16BE(at + 7), height: data.readUInt16BE(at + 5) };
  }
  throw new Error("Không đọc được kích thước ảnh.");
}

function picture(name: string, maxWidth: number, alt: string): ImageRun {
  const file = [`${IMAGES}${name}.png`, `${IMAGES}${name}.jpg`].find(existsSync);
  if (!file) throw new Error(`Thiếu ảnh ${name}.`);
  const data = readFileSync(file);
  const { type, width, height } = sizeOf(data);
  // Sơ đồ vẽ gấp đôi số điểm ảnh; hình nhỏ thì giữ cỡ thật, không phóng to
  const scale = Math.min(maxWidth / width, IMAGE_HEIGHT / height, name.startsWith("diagram-") ? 0.42 : 1);
  return new ImageRun({ type, data, transformation: { width: Math.round(width * scale), height: Math.round(height * scale) }, altText: { title: alt, description: alt, name } });
}

let figures = 0;

/** Một hay nhiều ảnh trên cùng một hàng, tự đánh số hình. */
export function images(names: string[], text: string): Paragraph[] {
  const gap = 12;
  const width = Math.min(IMAGE_WIDTH, Math.floor((IMAGE_WIDTH - gap * (names.length - 1)) / names.length));
  const children = names.flatMap((name, i) => [...(i > 0 ? [new TextRun({ text: "  ", font: FONT })] : []), picture(name, width, text)]);
  figures += 1;
  return [new Paragraph({ alignment: AlignmentType.CENTER, keepNext: true, spacing: { before: 120, after: 60 }, children }), caption(`Hình ${figures}. ${text}`)];
}
export const diagram = (name: string, text: string) => images([`diagram-${name}`], text);

export interface UseCase {
  id: string;
  name: string;
  actor: string;
  permission: string;
  before: string;
  main: string[];
  other: string[];
  after: string;
  rules: string;
}

/** Đặc tả một use case thành một bảng hai cột. */
export function useCase(u: UseCase): Block[] {
  const main = u.main.map((text, i) => `${i + 1}. ${text}`).join("\n");
  const other = u.other.length > 1 ? u.other.map((text, i) => `${"abcdefgh"[i]}) ${text}`).join("\n") : u.other.join("");
  return [
    h3(`${u.id}. ${u.name}`),
    ...table(["Mục", "Nội dung"], [
      ["Tác nhân", u.actor],
      ["Quyền cần có", u.permission],
      ["Trước khi làm", u.before],
      ["Luồng chính", main],
      ["Luồng khác", other],
      ["Kết quả", u.after],
      ["Quy tắc", u.rules],
    ].filter(([, text]) => text), [1, 4.4], true),
  ];
}

export const numbering = () => [
  {
    reference: "bullets",
    levels: [{ level: 0, format: LevelFormat.BULLET, text: "•", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 540, hanging: 270 } } } }],
  },
  ...numbered.map((reference) => ({
    reference,
    levels: [{ level: 0, format: LevelFormat.DECIMAL, text: "%1.", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 540, hanging: 360 } } } }],
  })),
];
