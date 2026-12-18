using System.Globalization;

namespace HardwareHub.Application.DataExchange;

/// <summary>
/// Dữ liệu mẫu của một cửa hàng sắt thép, điện nước, kim khí (giá tham khảo thị trường cuối 2026, đã gồm VAT).
/// Mã hàng 6 số = đầu mã nhóm (2 số) + số thứ tự (4 số). Nạp qua đúng luồng nhập Excel nên được kiểm tra như dữ liệu thật.
/// </summary>
public static class SampleData
{
    /// <summary>Một đơn vị quy đổi: 1 <paramref name="Unit"/> = <paramref name="Factor"/> đơn vị gốc, giá lẻ <paramref name="Retail"/>.</summary>
    private sealed record U(string Unit, decimal Factor, long Retail);

    /// <param name="Retail">Giá lẻ theo đơn vị gốc.</param>
    /// <param name="Stock">Tồn đầu kỳ theo đơn vị gốc.</param>
    private sealed record P(string Name, string Brand, string Unit, long Retail, decimal Stock, string? Aliases = null, decimal MinStock = 0, params U[] Units);

    private sealed record Group(string Prefix, string Name, P[] Products);

    private static readonly Group[] Groups =
    [
        new("10", "Thép xây dựng",
        [
            new("Thép cuộn phi 6 Hòa Phát", "Hòa Phát", "kg", 15_900, 2_500, "sat 6, thep 6, phi 6", 500),
            new("Thép cuộn phi 8 Hòa Phát", "Hòa Phát", "kg", 15_900, 2_000, "sat 8, thep 8, phi 8", 500),
            new("Thép vằn D10 Hòa Phát CB300", "Hòa Phát", "kg", 16_100, 1_442, "sat 10, phi 10, thep cay 10", 300, new U("cây", 7.21m, 116_000)),
            new("Thép vằn D12 Hòa Phát CB300", "Hòa Phát", "kg", 16_000, 2_078, "sat 12, phi 12, thep cay 12", 300, new U("cây", 10.39m, 166_000)),
            new("Thép vằn D14 Hòa Phát CB300", "Hòa Phát", "kg", 16_000, 1_413, "sat 14, phi 14", 200, new U("cây", 14.13m, 226_000)),
            new("Thép vằn D16 Hòa Phát CB300", "Hòa Phát", "kg", 16_000, 1_108, "sat 16, phi 16", 200, new U("cây", 18.47m, 295_000)),
            new("Thép vằn D18 Pomina CB400", "Pomina", "kg", 16_200, 701, "sat 18, phi 18", 100, new U("cây", 23.38m, 379_000)),
            new("Thép vằn D20 Pomina CB400", "Pomina", "kg", 16_200, 577, "sat 20, phi 20", 100, new U("cây", 28.86m, 468_000)),
            new("Kẽm buộc 1 ly", "Hòa Phát", "kg", 26_000, 150, "kem buoc, day kem", 30),
        ]),
        new("11", "Thép hình, thép hộp và tôn",
        [
            new("Thép hộp đen 40x80 dày 1.4 ly (6m)", "Hòa Phát", "cây", 265_000, 40, "hop 40x80, hop 4x8", 10),
            new("Thép hộp vuông mạ kẽm 20x20 dày 1.2 ly (6m)", "Hòa Phát", "cây", 82_000, 80, "hop 20, hop vuong 20", 20),
            new("Thép hộp vuông mạ kẽm 30x30 dày 1.2 ly (6m)", "Hòa Phát", "cây", 118_000, 60, "hop 30, hop vuong 30", 15),
            new("Ống thép tròn mạ kẽm phi 42 dày 1.8 ly (6m)", "Hòa Phát", "cây", 245_000, 30, "ong sat 42, ong kem 42", 10),
            new("Thép góc V40x40 dày 4 ly (6m)", "An Khánh", "cây", 255_000, 25, "v4, sat v 40, thep goc 40", 5),
            new("Xà gồ C100x50 mạ kẽm dày 1.8 ly", "Hoa Sen", "m", 78_000, 120, "xa go c100", 30),
            new("Tôn lạnh màu xanh ngọc 0.40 ly (khổ 1,07m)", "Hoa Sen", "m", 92_000, 200, "ton lanh, ton mau, ton 4 dem", 50),
            new("Tôn lạnh mạ kẽm 0.35 ly (khổ 1,07m)", "Đông Á", "m", 74_000, 150, "ton kem, ton 3 dem rưỡi", 50),
        ]),
        new("12", "Xi măng và vật liệu xây",
        [
            new("Xi măng Hà Tiên PCB40 (bao 50kg)", "Vicem Hà Tiên", "bao", 92_000, 200, "xi ha tien, xi mang", 50),
            new("Xi măng INSEE Đa Dụng (bao 50kg)", "INSEE", "bao", 96_000, 150, "xi insee, xi mang", 50),
            new("Xi măng trắng Thái Bình (bao 40kg)", "Thái Bình", "bao", 210_000, 20, "xi trang", 5),
            new("Keo dán gạch Weber.tai (bao 25kg)", "Weber", "bao", 185_000, 30, "keo dan gach", 10),
        ]),
        new("20", "Ống và phụ kiện nước",
        [
            new("Ống nhựa uPVC Bình Minh phi 21 dày 1.6 ly", "Bình Minh", "m", 9_500, 400, "ong 21, ong nuoc 21", 80, new U("cây", 4, 38_000)),
            new("Ống nhựa uPVC Bình Minh phi 27 dày 1.8 ly", "Bình Minh", "m", 13_500, 320, "ong 27, ong nuoc 27", 80, new U("cây", 4, 54_000)),
            new("Ống nhựa uPVC Bình Minh phi 34 dày 2.0 ly", "Bình Minh", "m", 19_000, 240, "ong 34, ong nuoc 34", 40, new U("cây", 4, 76_000)),
            new("Ống nhựa uPVC Bình Minh phi 60 dày 2.0 ly", "Bình Minh", "m", 36_000, 160, "ong 60, ong thoat 60", 40, new U("cây", 4, 144_000)),
            new("Ống nhựa uPVC Bình Minh phi 90 dày 2.9 ly", "Bình Minh", "m", 77_000, 80, "ong 90, ong thoat 90", 20, new U("cây", 4, 308_000)),
            new("Ống nhựa PPR Tiền Phong phi 25 PN10", "Tiền Phong", "m", 28_000, 200, "ong ppr 25, ong nong 25", 40, new U("cây", 4, 112_000)),
            new("Co 90 độ uPVC Bình Minh phi 21", "Bình Minh", "cái", 3_000, 300, "co 21, cut 21", 50, new U("bịch", 50, 140_000)),
            new("Co 90 độ uPVC Bình Minh phi 27", "Bình Minh", "cái", 4_500, 250, "co 27, cut 27", 50, new U("bịch", 50, 210_000)),
            new("Tê uPVC Bình Minh phi 21", "Bình Minh", "cái", 4_000, 200, "te 21, ba chac 21", 50),
            new("Nối thẳng (măng sông) uPVC Bình Minh phi 21", "Bình Minh", "cái", 2_500, 200, "noi 21, mang song 21", 50),
            new("Co 90 độ uPVC Bình Minh phi 60", "Bình Minh", "cái", 14_000, 60, "co 60, cut 60", 10),
            new("Lơi 45 độ uPVC Bình Minh phi 90", "Bình Minh", "cái", 32_000, 30, "loi 90, co 45 phi 90", 10),
            new("Keo dán ống nhựa Bình Minh (lon 200g)", "Bình Minh", "lon", 38_000, 40, "keo dan ong", 10),
            new("Băng keo tan (cao su non) 20m", "Tombo", "cuộn", 6_000, 150, "cao su non, bang tan", 30, new U("hộp", 10, 55_000)),
        ]),
        new("21", "Van, vòi và thiết bị vệ sinh",
        [
            new("Van khóa đồng tay gạt phi 21", "Minh Hòa", "cái", 95_000, 40, "van 21, khoa nuoc 21, van tay gat", 10),
            new("Van một chiều lá lật đồng phi 27", "Minh Hòa", "cái", 135_000, 15, "van 1 chieu 27", 5),
            new("Vòi hồ (vòi sân vườn) đồng phi 21", "Minh Hòa", "cái", 65_000, 30, "voi ho, voi san", 10),
            new("Vòi lavabo lạnh Inax LFV-12A", "Inax", "cái", 590_000, 6, "voi lavabo, voi rua mat", 2),
            new("Bộ sen tắm nóng lạnh Caesar S573C", "Caesar", "bộ", 1_650_000, 4, "sen tam, voi sen", 1),
            new("Dây cấp nước inox 40cm", "Inax", "sợi", 45_000, 50, "day cap 40, day cap nuoc", 10),
            new("Phao cơ bồn nước phi 21", "Đại Thành", "cái", 85_000, 20, "phao co, phao bon", 5),
            new("Xi phông lavabo nhựa", "Inax", "bộ", 75_000, 15, "xi phong, ong xa lavabo", 5),
        ]),
        new("30", "Dây và cáp điện",
        [
            new("Dây điện đơn Cadivi CV 1.5mm²", "Cadivi", "m", 7_400, 1_000, "day 1.5, day don 1 ly 5, cv 1.5", 200, new U("cuộn", 100, 720_000)),
            new("Dây điện đơn Cadivi CV 2.5mm²", "Cadivi", "m", 11_800, 1_000, "day 2.5, day don 2 ly 5, cv 2.5", 200, new U("cuộn", 100, 1_150_000)),
            new("Dây điện đơn Cadivi CV 4.0mm²", "Cadivi", "m", 18_500, 500, "day 4.0, day don 4 ly, cv 4", 100, new U("cuộn", 100, 1_800_000)),
            new("Dây điện đôi mềm Cadivi VCmd 2x1.5mm²", "Cadivi", "m", 14_200, 600, "day doi 1.5, day 2x1.5", 100, new U("cuộn", 100, 1_380_000)),
            new("Dây điện đôi mềm Trần Phú VCmd 2x2.5mm²", "Trần Phú", "m", 21_000, 400, "day doi 2.5, day 2x2.5", 100, new U("cuộn", 100, 2_040_000)),
            new("Cáp điện Cadivi CVV 2x4mm²", "Cadivi", "m", 46_000, 200, "cap 2x4, cap nguon", 50),
        ]),
        new("31", "Thiết bị điện",
        [
            new("Công tắc 1 chiều Panasonic Wide WEV5001", "Panasonic", "cái", 32_000, 100, "cong tac, cong tac 1 chieu", 20),
            new("Ổ cắm đôi 3 chấu Panasonic Wide WEV1582", "Panasonic", "cái", 78_000, 60, "o cam doi, o cam 3 chau", 15),
            new("Mặt 3 lỗ Panasonic Wide WEG6803", "Panasonic", "cái", 28_000, 80, "mat 3 lo, mat cong tac", 20),
            new("Ổ cắm nối dài Điện Quang 3 lỗ 5m", "Điện Quang", "cái", 125_000, 25, "o cam keo dai, o noi dai", 5),
            new("Aptomat MCB 1P 20A Schneider Easy9", "Schneider", "cái", 98_000, 40, "cb 20a, aptomat 1 pha 20", 10),
            new("Aptomat MCB 2P 32A Schneider Easy9", "Schneider", "cái", 265_000, 20, "cb 32a, aptomat tong 32", 5),
            new("Cầu dao chống giật RCBO 2P 32A Panasonic", "Panasonic", "cái", 690_000, 8, "cb chong giat, rcbo 32", 2),
            new("Ống luồn dây điện tròn Sino phi 16 (2.92m)", "Sino", "cây", 21_000, 150, "ong luon 16, ong ruot ga 16", 30),
            new("Băng keo điện Nano đen", "Nano", "cuộn", 7_000, 200, "bang keo dien, keo den", 50, new U("cây", 10, 65_000)),
        ]),
        new("32", "Đèn và chiếu sáng",
        [
            new("Bóng LED bulb 9W Rạng Đông", "Rạng Đông", "cái", 42_000, 100, "bong 9w, bong led 9", 20),
            new("Bóng LED bulb 12W Rạng Đông", "Rạng Đông", "cái", 55_000, 80, "bong 12w, bong led 12", 20),
            new("Bộ đèn tuýp LED 1m2 20W Rạng Đông", "Rạng Đông", "bộ", 135_000, 40, "den tuyp 1m2, tuyp led", 10),
            new("Đèn LED âm trần 9W Điện Quang", "Điện Quang", "cái", 98_000, 50, "den am tran 9w, downlight", 10),
            new("Đèn pha LED 50W Rạng Đông", "Rạng Đông", "cái", 420_000, 10, "den pha 50w", 3),
        ]),
        new("40", "Kim khí: đinh, vít, bu lông, khóa",
        [
            new("Đinh thép 5 phân", "Việt Nhật", "kg", 28_000, 100, "dinh 5, dinh 5 phan", 20),
            new("Đinh bê tông 4 phân", "Việt Nhật", "kg", 48_000, 40, "dinh be tong", 10),
            new("Vít bắn tôn đầu lục giác 5 phân (bịch 100 con)", "Thép Việt", "bịch", 52_000, 60, "vit ban ton, vit ton 5 phan", 15),
            new("Tắc kê nhựa phi 6 (bịch 100 con)", "Rạng Đông", "bịch", 15_000, 80, "tac ke 6, tac ke nhua", 20),
            new("Bu lông lục giác M10x50 mạ kẽm (kèm tán)", "Thép Việt", "con", 3_500, 500, "bu long 10, bulong m10", 100, new U("hộp", 100, 320_000)),
            new("Bản lề lá inox 4 inch", "Việt Tiệp", "cái", 22_000, 80, "ban le 4 inch, ban le la", 20),
            new("Ổ khóa Việt Tiệp 52mm", "Việt Tiệp", "cái", 145_000, 20, "khoa viet tiep, o khoa", 5),
            new("Dây xích mạ kẽm 6 ly", "Thép Việt", "m", 32_000, 50, "xich 6 ly, day xich", 10),
        ]),
        new("41", "Dụng cụ cầm tay",
        [
            new("Búa đóng đinh cán sắt 500g Total", "Total", "cái", 115_000, 10, "bua dinh, bua 500g", 3),
            new("Kìm điện 8 inch Stanley", "Stanley", "cái", 185_000, 10, "kim dien, kem dien", 3),
            new("Thước cuộn thép 5m Stanley", "Stanley", "cái", 98_000, 15, "thuoc 5m, thuoc cuon", 5),
            new("Mũi khoan bê tông phi 8 Bosch", "Bosch", "cái", 32_000, 40, "mui khoan 8, mui be tong 8", 10),
            new("Đá cắt sắt 100mm Hải Dương", "Hải Dương", "viên", 9_000, 200, "da cat 1 tac, da cat sat", 50, new U("hộp", 50, 420_000)),
            new("Máy khoan động lực Total 710W TG1071356", "Total", "cái", 790_000, 3, "may khoan, khoan bua", 1),
        ]),
        new("50", "Sơn, keo và chống thấm",
        [
            new("Sơn xịt ATM màu đen bóng", "ATM", "chai", 35_000, 60, "son xit den, son xit", 12, new U("thùng", 12, 396_000)),
            new("Keo silicon Apollo A500 trong suốt", "Apollo", "chai", 52_000, 50, "keo silicon, keo a500", 12),
            new("Chống thấm Sika Latex TH (can 5 lít)", "Sika", "can", 395_000, 10, "sika latex, chong tham", 3),
            new("Sơn chống rỉ Expo màu xám (lon 0,8 lít)", "Expo", "lon", 68_000, 30, "son chong ri, son lot sat", 6),
        ]),
    ];

    public sealed record SampleSupplier(string Name, string Phone, string Address, long Payable, string Note);

    /// <summary>Nhà cung cấp mẫu (tên và số điện thoại giả định, không phải đơn vị có thật).</summary>
    public static readonly IReadOnlyList<SampleSupplier> Suppliers =
    [
        new("Công ty TNHH Thép Minh Phát", "0909000101", "Quốc lộ 1A, Bình Chánh, TP.HCM", 45_000_000, "Thép cuộn, thép vằn Hòa Phát, Pomina. Giao xe cẩu."),
        new("Đại lý Thép hình Phúc An", "0909000102", "Tỉnh lộ 10, Bình Tân, TP.HCM", 12_500_000, "Thép hộp, ống kẽm, thép V, xà gồ"),
        new("Công ty CP Tôn Thép Đông Nam", "0909000103", "KCN Tân Tạo, Bình Tân, TP.HCM", 0, "Tôn lạnh, tôn màu cắt theo khổ"),
        new("NPP Xi măng Thành Đạt", "0909000104", "Đường Nguyễn Văn Linh, Quận 7, TP.HCM", 8_200_000, "Xi măng Hà Tiên, INSEE, keo dán gạch"),
        new("Đại lý Ống nhựa Hưng Thịnh", "0909000105", "Đường Lũy Bán Bích, Tân Phú, TP.HCM", 6_800_000, "Ống và phụ kiện Bình Minh, Tiền Phong"),
        new("Công ty TNHH Thiết bị Vệ sinh Hoàng Gia", "0909000106", "Đường Cộng Hòa, Tân Bình, TP.HCM", 0, "Inax, Caesar, van vòi đồng"),
        new("NPP Dây cáp điện Ánh Dương", "0909000107", "Đường Âu Cơ, Tân Phú, TP.HCM", 15_600_000, "Cadivi, Trần Phú. Đặt trước 1 ngày."),
        new("Công ty TNHH Điện Sáng Việt", "0909000108", "Đường Lý Thường Kiệt, Quận 10, TP.HCM", 4_300_000, "Panasonic, Schneider, Rạng Đông, Điện Quang"),
        new("Cửa hàng Kim khí Tân Phát", "0909000109", "Chợ Kim Biên, Quận 5, TP.HCM", 0, "Đinh, vít, bu lông, bản lề, ổ khóa"),
        new("Công ty TNHH Dụng cụ Cơ khí Thành Công", "0909000110", "Đường Lê Hồng Phong, Quận 5, TP.HCM", 2_100_000, "Total, Stanley, Bosch, đá cắt"),
        new("NPP Sơn và Hóa chất Xây dựng Trường Sơn", "0909000111", "Đường Kinh Dương Vương, Bình Tân, TP.HCM", 0, "Sika, Apollo, ATM, Expo"),
    ];

    public static int ProductCount => Groups.Sum(g => g.Products.Length);

    /// <summary>Dòng nhập danh mục hàng và bảng giá (theo cột <see cref="ImportTemplates.Products"/>).</summary>
    public static IReadOnlyList<SheetRow> ProductRows()
    {
        var rows = new List<SheetRow>();
        foreach (var (group, product, code) in Numbered())
        {
            rows.Add(Row(rows.Count + 2, new()
            {
                ["code"] = code, ["name"] = product.Name, ["unit"] = product.Unit, ["factor"] = "1",
                ["category"] = group.Name, ["brand"] = product.Brand, ["aliases"] = product.Aliases,
                ["minstock"] = Num(product.MinStock),
            }, product.Retail));
            foreach (var u in product.Units)
                rows.Add(Row(rows.Count + 2, new() { ["code"] = code, ["name"] = product.Name, ["unit"] = u.Unit, ["factor"] = Num(u.Factor) }, u.Retail));
        }
        return rows;
    }

    /// <summary>Dòng nhập tồn đầu kỳ: giá vốn khoảng 86% giá lẻ.</summary>
    public static IReadOnlyList<SheetRow> OpeningStockRows() =>
        Numbered().Select((x, i) => new SheetRow(i + 2, new Dictionary<string, string?>
        {
            ["code"] = x.Code, ["name"] = x.Product.Name, ["unit"] = x.Product.Unit,
            ["qty"] = Num(x.Product.Stock), ["cost"] = Num(RoundTo(x.Product.Retail * 0.86m, x.Product.Retail >= 10_000 ? 100 : 10)),
        })).ToList();

    /// <summary>Dòng nhập nhà cung cấp và số còn phải trả (theo cột <see cref="ImportTemplates.Suppliers"/>).</summary>
    public static IReadOnlyList<SheetRow> SupplierRows() =>
        Suppliers.Select((s, i) => new SheetRow(i + 2, new Dictionary<string, string?>
        {
            ["name"] = s.Name, ["phone"] = s.Phone, ["address"] = s.Address, ["debt"] = Num(s.Payable), ["note"] = s.Note,
        })).ToList();

    private static IEnumerable<(Group Group, P Product, string Code)> Numbered() =>
        Groups.SelectMany(g => g.Products.Select((p, i) => (g, p, g.Prefix + (i + 1).ToString("D4"))));

    /// <summary>Giá theo nhóm khách so với giá lẻ: thợ −3%, nhà thầu −5%, đại lý −8%.</summary>
    private static SheetRow Row(int number, Dictionary<string, string?> values, long retail)
    {
        var step = retail >= 100_000 ? 1_000 : retail >= 10_000 ? 100 : 50;
        values["retail"] = Num(retail);
        values["worker"] = Num(RoundTo(retail * 0.97m, step));
        values["contractor"] = Num(RoundTo(retail * 0.95m, step));
        values["dealer"] = Num(RoundTo(retail * 0.92m, step));
        return new SheetRow(number, values);
    }

    private static long RoundTo(decimal value, long step) => (long)Math.Round(value / step, MidpointRounding.AwayFromZero) * step;

    private static string Num(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}
