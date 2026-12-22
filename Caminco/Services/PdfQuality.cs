namespace Caminco.Services
{
    /// <summary>ขนาดรูปในไฟล์ PDF — ย่อก่อนฝังลง PDF ให้ไฟล์เล็กลง</summary>
    public enum PdfQuality
    {
        /// <summary>ฝังรูปตามที่ถ่าย ไม่ย่อ (ไฟล์ใหญ่สุด)</summary>
        Original,
        /// <summary>ด้านยาวไม่เกิน 2000px, JPEG 80 (~170 dpi บน A4) — ข้อความเอกสารยังอ่านชัด</summary>
        Standard,
        /// <summary>ด้านยาวไม่เกิน 1400px, JPEG 70 (~120 dpi บน A4) — สำหรับส่งทางแชท/อีเมล</summary>
        Small,
    }

    public static class PdfQualities
    {
        public static readonly PdfQuality[] All = [PdfQuality.Original, PdfQuality.Standard, PdfQuality.Small];

        /// <summary>ด้านยาวสูงสุด (px) และคุณภาพ JPEG — MaxSize 0 = ไม่ย่อ</summary>
        public static (int MaxSize, int JpegQuality) Parameters(this PdfQuality quality) => quality switch
        {
            PdfQuality.Standard => (2000, 80),
            PdfQuality.Small => (1400, 70),
            _ => (0, 0),
        };

        public static string DisplayName(this PdfQuality quality) => quality switch
        {
            PdfQuality.Original => "ต้นฉบับ",
            PdfQuality.Standard => "มาตรฐาน",
            PdfQuality.Small => "เล็ก",
            _ => quality.ToString(),
        };

        /// <summary>ค่าใน Intent extra PDF_QUALITY (ORIGINAL / STANDARD / SMALL)</summary>
        public static string ToExtraValue(this PdfQuality quality) => quality.ToString().ToUpperInvariant();

        /// <summary>อ่านค่าจาก Intent extra (ไม่สนตัวพิมพ์) — ไม่รู้จัก/ไม่ส่ง = null</summary>
        public static PdfQuality? ParseExtraValue(string? value)
            => All.Cast<PdfQuality?>().FirstOrDefault(q => string.Equals(q!.Value.ToExtraValue(), value?.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}

namespace Caminco.Services
{
    /// <summary>ขนาดกระดาษของ PDF</summary>
    public enum PdfPageSize
    {
        /// <summary>A4 (210×297 มม.) แนวตั้ง/แนวนอนตามรูป มีขอบ</summary>
        A4,
        /// <summary>Letter (8.5×11 นิ้ว) แนวตั้ง/แนวนอนตามรูป มีขอบ</summary>
        Letter,
        /// <summary>หน้ากระดาษเท่าสัดส่วนรูป ไม่มีขอบ</summary>
        FitImage,
    }

    public static class PdfPageSizes
    {
        public static readonly PdfPageSize[] All = [PdfPageSize.A4, PdfPageSize.Letter, PdfPageSize.FitImage];

        public static string DisplayName(this PdfPageSize size) => size switch
        {
            PdfPageSize.A4 => "A4",
            PdfPageSize.Letter => "Letter",
            PdfPageSize.FitImage => "พอดีรูป",
            _ => size.ToString(),
        };

        public static string ToExtraValue(this PdfPageSize size) => size switch
        {
            PdfPageSize.FitImage => "FIT",
            _ => size.ToString().ToUpperInvariant(),
        };

        public static PdfPageSize? ParseExtraValue(string? value)
            => All.Cast<PdfPageSize?>().FirstOrDefault(s => string.Equals(s!.Value.ToExtraValue(), value?.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>ตัวเลือกตอนสร้าง PDF — <paramref name="FileName"/> ไม่มีนามสกุล (null = ตั้งชื่อตามเวลา)</summary>
    public sealed record PdfOptions(PdfQuality Quality, PdfPageSize PageSize, string? FileName = null)
    {
        /// <summary>
        /// ลำดับหน้าที่ผู้ใช้เรียงใหม่ในหน้า Export: PageOrder[i] = ตำแหน่งเดิมของรูปที่เป็นหน้า i+1 — null = ตามลำดับเดิม
        /// </summary>
        public IReadOnlyList<int>? PageOrder { get; init; }

        /// <summary>เรียง <paramref name="items"/> ตาม <see cref="PageOrder"/></summary>
        public IReadOnlyList<T> Arrange<T>(IReadOnlyList<T> items) =>
            PageOrder is { } order && order.Count == items.Count ? order.Select(i => items[i]).ToList() : items;
    }
}
