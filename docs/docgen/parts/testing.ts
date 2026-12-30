import { bullets, code, h1, h2, lead, p, table, type Block } from "../lib.ts";
import { REQUIREMENTS } from "./requirements.ts";

export const testing = (): Block[] => [
  h1("12. Kiểm thử"),
  h2("12.1. Các lớp kiểm thử"),
  ...table(["Loại", "Số lượng", "Kiểm tra gì", "Cần gì để chạy"], [
    ["Domain", "75", "Quy đổi đơn vị, làm tròn, chọn giá, giá vốn, công nợ, ca, giỏ hàng, quyền", "Không cần gì"],
    ["Kiến trúc", "9", "Lớp phụ thuộc sai chiều, app chạm cơ sở dữ liệu, module gọi chéo, setter công khai", "Không cần gì"],
    ["Tích hợp", "50", "Nghiệp vụ và API thật chạy trên SQL Server thật: bấm hai lần, hai việc cùng lúc, phân quyền, đếm mù, bản sao", "SQL Server"],
    ["Cloud", "6", "Cổng từ chối người lạ và danh tính giả, máy cửa hàng tắt, gửi thiếu phần", "Node.js"],
    ["Trình duyệt", "13 kịch bản", "12 kịch bản quản trị trên web và 1 kịch bản mở từ xa khi máy cửa hàng bật rồi tắt", "Máy chủ với cơ sở dữ liệu thử trống"],
    ["App (`--smoke`)", "40 bước", "Mở app thật, bán thử một đơn, mở lần lượt mọi màn hình, chụp hình", "Windows, máy chủ thử"],
    ["Tài liệu", "3 phép đối chiếu", "Từ điển dữ liệu khớp mô hình, endpoint khớp code, hình đủ", "Node.js"],
  ], [0.9, 0.7, 2.6, 1.2]),
  p("Kết quả gần nhất, 30/12/2026: 134 kiểm thử Domain, kiến trúc và tích hợp đạt trên cả Linux và Windows; cloud và 13 kịch bản trình duyệt đạt trên Linux; `--smoke` đạt đủ 40 bước trên Windows."),
  h2("12.2. Cách chạy"),
  ...code([
    "dotnet build HardwareHub.slnx -p:Platform=x64",
    "dotnet test HardwareHub.slnx -p:Platform=x64      # tích hợp cần SQL Server tại Server=.",
    "cd web;   npm install; npm run lint; npm run build",
    "cd cloud; npm install; npm run check; npm test",
    "cd docs/docgen; npm install; npm run check; npm run build",
  ].join("\n")),
  ...bullets([
    "SQL Server ở nơi khác thì đặt `HARDWAREHUB_TEST_SERVER` và `HARDWAREHUB_TEST_BACKUP`.",
    "Kịch bản trình duyệt và `--smoke` ghi dữ liệu thật, **chỉ chạy với cơ sở dữ liệu thử**. Cách đặt nằm trong `CLAUDE.md`. `--smoke` từ chối chạy với cổng 5180.",
  ]),
  h2("12.3. Truy vết yêu cầu"),
  lead("Mỗi yêu cầu chức năng có ít nhất một kiểm thử tự động. Tên bắt đầu bằng chữ hoa và có gạch dưới là một kiểm thử tích hợp, tên kết thúc bằng Tests là một nhóm kiểm thử Domain."),
  ...table(["Yêu cầu", "Use case", "Kiểm thử"], REQUIREMENTS.flatMap(([, rows]) => rows.map((r) => [`${r.id}`, r.uses, r.tests.map((test) => (test.includes(" ") ? test : `\`${test}\``)).join("\n")])), [0.75, 1.1, 3.7]),
  h2("12.4. Chưa kiểm thử"),
  ...bullets([
    "Thiết bị thật: máy quét mã vạch, máy in nhiệt K80, máy in A5, màn hình cảm ứng, máy hết pin, máy in hết giấy.",
    "Cloudflare thật: mới chạy trên bản thử của Cloudflare ở máy lập trình.",
    "Tải lớn: chưa đo với hàng chục nghìn mặt hàng hay hóa đơn.",
    "Dịch vụ tự chạy lại sau khi khởi động lại máy, và khôi phục bản sao lưu sang máy khác.",
  ]),
];
