namespace Caminco.Services
{
    /// <summary>
    /// ฟิลเตอร์สำหรับรูปเอกสาร — ทุกแบบ (ยกเว้น <see cref="None"/>) ประมาณสีพื้นกระดาษจากภาพย่อ
    /// แล้วหารออก เพื่อลบเงา/แสงไม่สม่ำเสมอ และทำให้พื้นกระดาษเป็นสีขาว
    /// </summary>
    public enum PhotoFilter
    {
        /// <summary>ไม่ใส่ฟิลเตอร์</summary>
        None = 0,

        /// <summary>เอกสารสี: ลบเงา พื้นขาว ตัวอักษรเข้มขึ้น คงสีหมึก/ตราประทับไว้</summary>
        Document = 1,

        /// <summary>เอกสารขาวดำแบบมีเฉดเทา</summary>
        Grayscale = 2,

        /// <summary>ขาว-ดำ (เหมือนสแกน/ถ่ายเอกสาร) ไฟล์เล็ก อ่านง่าย</summary>
        BlackWhite = 3,
    }

    public static class PhotoFilters
    {
        public static readonly IReadOnlyList<PhotoFilter> All =
            [PhotoFilter.None, PhotoFilter.Document, PhotoFilter.Grayscale, PhotoFilter.BlackWhite];

        public static string DisplayName(this PhotoFilter filter) => filter switch
        {
            PhotoFilter.Document => "เอกสาร",
            PhotoFilter.Grayscale => "ขาวดำเทา",
            PhotoFilter.BlackWhite => "ขาว-ดำ",
            _ => "ต้นฉบับ",
        };

        /// <summary>ค่าใน Intent extra FILTER / PHOTO_FILTER</summary>
        public static string ToExtraValue(this PhotoFilter filter) => filter switch
        {
            PhotoFilter.Document => "DOCUMENT",
            PhotoFilter.Grayscale => "GRAYSCALE",
            PhotoFilter.BlackWhite => "BLACK_WHITE",
            _ => "NONE",
        };

        /// <summary>อ่านค่าจาก Intent extra FILTER (ไม่สนตัวพิมพ์เล็ก/ใหญ่) — null = ไม่ได้ส่งมาหรือไม่รู้จัก</summary>
        public static PhotoFilter? ParseExtraValue(string? value) => value?.Trim().ToUpperInvariant() switch
        {
            "NONE" => PhotoFilter.None,
            "DOCUMENT" => PhotoFilter.Document,
            "GRAYSCALE" => PhotoFilter.Grayscale,
            "BLACK_WHITE" => PhotoFilter.BlackWhite,
            _ => null,
        };
    }
}
