using System.Globalization;
using System.Text;

namespace Caminco.Services
{
    /// <summary>
    /// เขียน PDF จากไฟล์ JPEG — หน้าละรูป ขนาด A4/Letter (แนวตั้ง/แนวนอนตามรูป) ย่อรูปให้พอดีหน้าพร้อมขอบ หรือหน้าเท่ารูป
    /// ฝัง JPEG ลงไปตรง ๆ (DCTDecode) ไม่ถอด/บีบอัดใหม่ — เร็ว ใช้ RAM น้อย ไฟล์ใหญ่ประมาณผลรวมของรูป และไม่เสียคุณภาพ
    /// (PdfDocument ของ Android เก็บรูปแบบไม่บีบอัดแบบ lossy — 20 หน้าได้หลายร้อย MB)
    /// </summary>
    public static class PdfWriter
    {
        /// <summary>ขนาดกระดาษเป็นหน่วย point (1/72 นิ้ว): ด้านสั้น, ด้านยาว</summary>
        private static (double Short, double Long) PaperSize(PdfPageSize size) => size switch
        {
            PdfPageSize.Letter => (612, 792),
            _ => (595.28, 841.89), // A4 — พอดีรูปใช้ด้านยาวของ A4 เป็นด้านยาวของหน้า
        };

        /// <summary>ขอบกระดาษ ~8.5 มม.</summary>
        private const double Margin = 24;

        /// <summary>หน้าหนึ่งของ PDF: ไฟล์ JPEG และองศาที่ต้องหมุนตามเข็มเพื่อให้ตั้งตรง (จาก EXIF)</summary>
        public sealed record Page(string JpegPath, int Rotation);

        public static void Write(IReadOnlyList<Page> pages, string outPath, PdfPageSize pageSize = PdfPageSize.A4)
        {
            if (pages.Count == 0)
                throw new ArgumentException("ไม่มีรูปสำหรับสร้าง PDF", nameof(pages));

            var temp = outPath + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    WriteDocument(file, pages, pageSize);
                File.Move(temp, outPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        private static void WriteDocument(Stream output, IReadOnlyList<Page> pages, PdfPageSize pageSize)
        {
            var (paperShort, paperLong) = PaperSize(pageSize);
            // วัตถุ: 1 = Catalog, 2 = Pages, แต่ละหน้า 3 วัตถุ (Page, Image, Content)
            var objectCount = 2 + pages.Count * 3;
            var offsets = new long[objectCount + 1];
            var pdf = new CountingWriter(output);

            pdf.Write("%PDF-1.4\n%\u00e2\u00e3\u00cf\u00d3\n");

            offsets[1] = pdf.Position;
            pdf.Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

            offsets[2] = pdf.Position;
            var kids = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => $"{PageObject(i)} 0 R"));
            pdf.Write($"2 0 obj\n<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>\nendobj\n");

            for (var i = 0; i < pages.Count; i++)
            {
                var page = pages[i];
                var info = JpegInfo.Read(page.JpegPath);
                var rotation = ((page.Rotation % 360) + 360) % 360;
                var turned = rotation is 90 or 270;
                // ขนาดรูปตามที่แสดง (หมุนแล้ว)
                double shownW = turned ? info.Height : info.Width;
                double shownH = turned ? info.Width : info.Height;

                var landscape = shownW > shownH;
                double pageW, pageH, margin;
                if (pageSize == PdfPageSize.FitImage)
                {
                    // หน้าเท่าสัดส่วนรูป ไม่มีขอบ — ด้านยาวเท่าด้านยาวของ A4 (พิมพ์ลง A4 ได้พอดีด้านยาว)
                    var fit = paperLong / Math.Max(shownW, shownH);
                    (pageW, pageH, margin) = (shownW * fit, shownH * fit, 0);
                }
                else
                {
                    pageW = landscape ? paperLong : paperShort;
                    pageH = landscape ? paperShort : paperLong;
                    margin = Margin;
                }
                var scale = Math.Min((pageW - 2 * margin) / shownW, (pageH - 2 * margin) / shownH);
                var bw = shownW * scale;
                var bh = shownH * scale;
                var x = (pageW - bw) / 2;
                var y = (pageH - bh) / 2;

                // ภาพใน PDF วาดลงสี่เหลี่ยมหน่วย (0,0)-(1,1) — matrix นี้ยืด หมุน และวางลงกรอบ (x, y, bw, bh)
                var matrix = rotation switch
                {
                    90 => new[] { 0, -bh, bw, 0, x, y + bh },
                    180 => new[] { -bw, 0, 0, -bh, x + bw, y + bh },
                    270 => new[] { 0, bh, -bw, 0, x + bw, y },
                    _ => new[] { bw, 0, 0, bh, x, y },
                };
                var content = $"q {string.Join(" ", matrix.Select(Num))} cm /Im0 Do Q\n";

                offsets[PageObject(i)] = pdf.Position;
                pdf.Write($"{PageObject(i)} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(pageW)} {Num(pageH)}] "
                    + $"/Resources << /XObject << /Im0 {PageObject(i) + 1} 0 R >> >> /Contents {PageObject(i) + 2} 0 R >>\nendobj\n");

                offsets[PageObject(i) + 1] = pdf.Position;
                var colorSpace = info.Components switch { 1 => "/DeviceGray", 4 => "/DeviceCMYK", _ => "/DeviceRGB" };
                // JPEG แบบ CMYK จาก Adobe เก็บค่าสีกลับด้าน
                var decode = info.Components == 4 && info.AdobeInverted ? " /Decode [1 0 1 0 1 0 1 0]" : "";
                var length = new FileInfo(page.JpegPath).Length;
                pdf.Write($"{PageObject(i) + 1} 0 obj\n<< /Type /XObject /Subtype /Image /Width {info.Width} /Height {info.Height} "
                    + $"/ColorSpace {colorSpace} /BitsPerComponent 8{decode} /Filter /DCTDecode /Length {length} >>\nstream\n");
                using (var jpeg = File.OpenRead(page.JpegPath))
                    pdf.Copy(jpeg);
                pdf.Write("\nendstream\nendobj\n");

                offsets[PageObject(i) + 2] = pdf.Position;
                pdf.Write($"{PageObject(i) + 2} 0 obj\n<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream\nendobj\n");
            }

            var xref = pdf.Position;
            var table = new StringBuilder();
            table.Append($"xref\n0 {objectCount + 1}\n0000000000 65535 f \n");
            for (var n = 1; n <= objectCount; n++)
                table.Append($"{offsets[n]:D10} 00000 n \n");
            table.Append($"trailer\n<< /Size {objectCount + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            pdf.Write(table.ToString());
        }

        private static int PageObject(int index) => 3 + index * 3;

        private static string Num(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>เขียนข้อความ (Latin-1) และไบต์ลง stream พร้อมนับตำแหน่งสำหรับตาราง xref</summary>
        private sealed class CountingWriter(Stream stream)
        {
            public long Position { get; private set; }

            public void Write(string text)
            {
                var bytes = Encoding.Latin1.GetBytes(text);
                stream.Write(bytes);
                Position += bytes.Length;
            }

            public void Copy(Stream source)
            {
                var buffer = new byte[1 << 16];
                int read;
                while ((read = source.Read(buffer)) > 0)
                {
                    stream.Write(buffer, 0, read);
                    Position += read;
                }
            }
        }

        /// <summary>ขนาดและจำนวนช่องสีจากส่วนหัวของ JPEG (marker SOF) — ไม่ถอดภาพ</summary>
        private readonly record struct JpegInfo(int Width, int Height, int Components, bool AdobeInverted)
        {
            public static JpegInfo Read(string path)
            {
                using var stream = File.OpenRead(path);
                using var reader = new BinaryReader(stream);
                if (reader.ReadByte() != 0xFF || reader.ReadByte() != 0xD8)
                    throw new InvalidDataException("ไฟล์รูปไม่ใช่ JPEG");

                var adobe = false;
                while (stream.Position < stream.Length)
                {
                    if (reader.ReadByte() != 0xFF)
                        continue;
                    int marker = reader.ReadByte();
                    while (marker == 0xFF)
                        marker = reader.ReadByte();
                    // marker ที่ไม่มีความยาวตามหลัง
                    if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
                        continue;
                    var length = (reader.ReadByte() << 8) | reader.ReadByte();
                    var next = stream.Position + length - 2;

                    if (marker == 0xEE && length >= 14)
                        adobe = true; // APP14 "Adobe"
                    if (marker is (>= 0xC0 and <= 0xC3) or (>= 0xC5 and <= 0xC7) or (>= 0xC9 and <= 0xCB) or (>= 0xCD and <= 0xCF))
                    {
                        reader.ReadByte(); // precision
                        var height = (reader.ReadByte() << 8) | reader.ReadByte();
                        var width = (reader.ReadByte() << 8) | reader.ReadByte();
                        var components = reader.ReadByte();
                        if (width <= 0 || height <= 0)
                            break;
                        return new JpegInfo(width, height, components, adobe);
                    }
                    if (marker == 0xDA) // เริ่มข้อมูลภาพแล้วยังไม่เจอ SOF
                        break;
                    stream.Position = next;
                }
                throw new InvalidDataException("อ่านขนาดรูปจากไฟล์ JPEG ไม่ได้");
            }
        }
    }
}
