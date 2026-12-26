// Next.js 16.5 build trên Windows ghi tệp tải trước thành thư mục con (__next.!abc/invoices/__PAGE__.txt),
// trong khi trình duyệt gọi tên phẳng (__next.!abc.invoices.__PAGE__.txt) nên bị 404. Đổi lại tên cho đúng.
// Build trên Linux đã đúng sẵn thì script không đổi gì.
import { readdirSync, renameSync, rmSync } from "node:fs";
import { dirname, join, relative, sep } from "node:path";

const out = join(import.meta.dirname, "..", "out");
const entries = readdirSync(out, { recursive: true, withFileTypes: true });
const segmentDirs = entries.filter((e) => e.isDirectory() && e.name.startsWith("__next.")).map((e) => join(e.parentPath, e.name));

for (const dir of segmentDirs) {
  for (const file of entries.filter((e) => e.isFile() && (e.parentPath + sep).startsWith(dir + sep))) {
    const from = join(file.parentPath, file.name);
    renameSync(from, join(dirname(dir), relative(dirname(dir), from).split(sep).join(".")));
  }
  rmSync(dir, { recursive: true });
}
if (segmentDirs.length > 0) console.log(`Đã sửa tên tệp tải trước của ${segmentDirs.length} trang.`);
