import { readFileSync } from "node:fs";

import {
  AlignmentType, BorderStyle, HeadingLevel, ImageRun, LevelFormat, PageBreak, Paragraph, ShadingType, Table, TableCell,
  TableRow, TextRun, WidthType, type IParagraphOptions, type IRunOptions,
} from "docx";

export type Block = Paragraph | Table;

export const FONT = "Arial";
const MONO = "Consolas";
export const BRAND = "1F4C68";
const CONTENT_WIDTH = 9026; // khổ A4, lề 1 inch, đơn vị DXA
const IMAGE_WIDTH = 600; // điểm ảnh
const IMAGES = `${import.meta.dirname}/img/`;

const numbered: string[] = [];

/** Chữ có định dạng đơn giản: **đậm** và `mã`. */
function runs(text: string, base: IRunOptions = {}): TextRun[] {
  return text
    .split(/(\*\*[^*]+\*\*|`[^`]+`)/)
    .filter(Boolean)
    .map((part) => {
      if (part.startsWith("**")) return new TextRun({ font: FONT, ...base, text: part.slice(2, -2), bold: true });
      if (part.startsWith("`")) return new TextRun({ size: 20, ...base, text: part.slice(1, -1), font: MONO, color: base.color ?? BRAND });
      return new TextRun({ font: FONT, ...base, text: part });
    });
}

const spacer = () => new Paragraph({ children: [], spacing: { after: 120 } });

export const h1 = (text: string) => new Paragraph({ heading: HeadingLevel.HEADING_1, pageBreakBefore: true, children: [new TextRun(text)] });
export const h2 = (text: string) => new Paragraph({ heading: HeadingLevel.HEADING_2, children: [new TextRun(text)] });
export const h3 = (text: string) => new Paragraph({ heading: HeadingLevel.HEADING_3, children: [new TextRun(text)] });
export const p = (text: string, options: IParagraphOptions = {}) =>
  new Paragraph({ children: runs(text), spacing: { after: 120, line: 300 }, ...options });
export const pageBreak = () => new Paragraph({ children: [new PageBreak()] });

export const bullets = (items: string[]) =>
  items.map((item) => new Paragraph({ numbering: { reference: "bullets", level: 0 }, children: runs(item), spacing: { after: 60, line: 290 } }));

export function steps(items: string[]): Paragraph[] {
  const reference = `steps${numbered.length}`;
  numbered.push(reference);
  return items.map((item) => new Paragraph({ numbering: { reference, level: 0 }, children: runs(item), spacing: { after: 80, line: 290 } }));
}

export function table(headers: string[], rows: string[][], ratios: number[]): Block[] {
  const total = ratios.reduce((sum, ratio) => sum + ratio, 0);
  const widths = ratios.map((ratio) => Math.floor((ratio / total) * CONTENT_WIDTH));
  const line = { style: BorderStyle.SINGLE, size: 4, color: "D2D9DD" };
  const cell = (text: string, column: number, fill?: string, run: IRunOptions = {}) =>
    new TableCell({
      borders: { top: line, bottom: line, left: line, right: line },
      width: { size: widths[column], type: WidthType.DXA },
      shading: fill ? { fill, type: ShadingType.CLEAR, color: "auto" } : undefined,
      margins: { top: 70, bottom: 70, left: 110, right: 110 },
      children: text.split("\n").map((part) => new Paragraph({ children: runs(part, { size: 20, ...run }), spacing: { after: 40 } })),
    });
  return [
    new Table({
      width: { size: CONTENT_WIDTH, type: WidthType.DXA },
      columnWidths: widths,
      rows: [
        new TableRow({ tableHeader: true, cantSplit: true, children: headers.map((text, i) => cell(text, i, BRAND, { bold: true, color: "FFFFFF" })) }),
        ...rows.map((row) => new TableRow({ cantSplit: true, children: row.map((text, i) => cell(text, i)) })),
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

function picture(name: string, width: number, alt: string): ImageRun {
  const data = readFileSync(`${IMAGES}${name}.png`);
  const height = Math.round((data.readUInt32BE(20) / data.readUInt32BE(16)) * width);
  return new ImageRun({ type: "png", data, transformation: { width, height }, altText: { title: alt, description: alt, name } });
}

/** Một hay nhiều ảnh trên cùng một hàng. */
export function images(names: string[], text: string): Paragraph[] {
  const gap = 12;
  const width = Math.min(IMAGE_WIDTH, Math.floor((IMAGE_WIDTH - gap * (names.length - 1)) / names.length));
  const children = names.flatMap((name, i) => [...(i > 0 ? [new TextRun({ text: "  ", font: FONT })] : []), picture(name, width, text)]);
  return [new Paragraph({ alignment: AlignmentType.CENTER, keepNext: true, spacing: { before: 120, after: 60 }, children }), caption(text)];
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
