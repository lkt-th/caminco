namespace Caminco.Services
{
    /// <summary>ผลการสแกน 1 ครั้ง (จากกล้อง หรือป้อนด้วยตนเอง)</summary>
    /// <param name="Value">ข้อความของ barcode (DisplayValue)</param>
    /// <param name="Format">ชื่อรูปแบบแบบ ZXing เช่น QR_CODE, CODE_128 — ป้อนเอง = MANUAL</param>
    /// <param name="RawBytes">ข้อมูลดิบของ barcode (ถ้ามี)</param>
    /// <param name="IsManual">true = ผู้ใช้พิมพ์เอง</param>
    public sealed record ScanResult(string Value, string Format, byte[]? RawBytes, bool IsManual)
    {
        public DateTime ScannedAt { get; init; } = DateTime.Now;

        public static ScanResult Manual(string value) => new(value, BarcodeFormatMap.ManualFormat, null, true);
    }

    /// <summary>ตัวเลือกของการสแกน 1 ครั้ง (จากหน้าแรกของแอพ หรือจาก Intent ของแอพอื่น)</summary>
    public sealed class ScanRequest
    {
        /// <summary>ข้อความใต้หัวข้อบนหน้าสแกน</summary>
        public string? Prompt { get; init; }

        /// <summary>รูปแบบ barcode ที่อ่าน — null = ทุกแบบ</summary>
        public IReadOnlyCollection<string>? Formats { get; init; }

        /// <summary>แสดงปุ่ม "ป้อนด้วยตนเอง"</summary>
        public bool AllowManualInput { get; init; } = true;

        /// <summary>เปิดไฟฉายตั้งแต่เริ่ม</summary>
        public bool TorchOn { get; init; }

        /// <summary>มาจากแอพอื่นผ่าน Intent (ส่งผลกลับแล้วปิดหน้าทันที)</summary>
        public bool FromIntent { get; init; }

        /// <summary>package ของแอพที่เรียก (ถ้าทราบ) — ใช้แสดงผลเท่านั้น</summary>
        public string? CallerPackage { get; init; }
    }
}

namespace Caminco.Services
{
    /// <summary>รูปที่ถ่ายแล้ว (หมุนให้ตั้งตรง/ย่อขนาดแล้ว) เก็บเป็นไฟล์ JPEG ในเครื่อง</summary>
    public sealed record PhotoResult(string FilePath, int Width, int Height)
    {
        public DateTime TakenAt { get; init; } = DateTime.Now;

        /// <summary>ฟิลเตอร์ที่ใส่ในรูปนี้แล้ว</summary>
        public PhotoFilter Filter { get; init; }
    }

    /// <summary>ไฟล์ PDF ที่สร้างจากรูปถ่าย (หน้าละรูป ตามลำดับที่ถ่าย)</summary>
    /// <param name="ThumbPath">รูปย่อของหน้าแรก (สำหรับประวัติ) — null = ไม่ได้สร้าง</param>
    public sealed record PdfResult(string FilePath, int PageCount, string? ThumbPath)
    {
        public DateTime CreatedAt { get; init; } = DateTime.Now;
    }

    /// <summary>ตัวเลือกของการถ่ายรูป 1 ครั้ง (จากหน้าแรกของแอพ หรือจาก Intent ของแอพอื่น)</summary>
    public sealed class PhotoRequest
    {
        /// <summary>ด้านยาวสุดของรูปมีค่าเริ่มต้น 4000px ใช้ได้กับงานเอกสาร/หลักฐาน และไม่ใช้ RAM มากเกินไป</summary>
        public const int DefaultMaxSize = 4000;

        /// <summary>จำนวนรูปสูงสุดต่อครั้งในโหมดหลายรูป (ค่าเริ่มต้น)</summary>
        public const int DefaultMaxPhotos = 20;

        /// <summary>เพดานของ MAX_PHOTOS ที่แอพอื่นขอได้</summary>
        public const int MaxPhotosLimit = 100;

        /// <summary>ถ่ายได้สูงสุดกี่รูปต่อครั้ง — 1 = รูปเดียว (ค่าเริ่มต้น)</summary>
        public int MaxPhotos { get; init; } = 1;

        /// <summary>
        /// ให้ผู้ใช้สลับ "รูปเดียว / หลายรูป" เองบนหน้ากล้อง (เปิดจากหน้าแรกของแอพ)
        /// false และ <see cref="MaxPhotos"/> > 1 = โหมดหลายรูปเสมอ (แอพอื่นขอ MULTIPLE)
        /// </summary>
        public bool AllowModeSwitch { get; init; }

        /// <summary>ข้อความบนหน้าถ่ายรูป</summary>
        public string? Prompt { get; init; }

        /// <summary>ย่อให้ด้านยาวสุดไม่เกินค่านี้ (px) — 0 = ไม่ย่อ ใช้ภาพจากกล้องตรง ๆ (หมุนด้วย EXIF)</summary>
        public int MaxSize { get; init; } = DefaultMaxSize;

        /// <summary>คุณภาพ JPEG 1-100</summary>
        public int Quality { get; init; } = 90;

        /// <summary>แสดงรูปให้ตรวจก่อนใช้ (ถ่ายใหม่ได้)</summary>
        public bool Review { get; init; } = true;

        /// <summary>เปิดไฟฉายตั้งแต่เริ่ม</summary>
        public bool TorchOn { get; init; }

        /// <summary>เก็บรูปไว้ในประวัติของแอพนี้ — false = เก็บชั่วคราวใน cache</summary>
        public bool SaveHistory { get; init; } = true;

        /// <summary>
        /// ฟิลเตอร์ที่แอพที่เรียกขอ — null = ไม่ได้ขอ (ใช้ฟิลเตอร์ล่าสุดของผู้ใช้ในหน้าแก้ไข)
        /// เปิดหน้าแก้ไขอยู่: เลือกฟิลเตอร์นี้ไว้ก่อน ผู้ใช้เปลี่ยนได้ / ไม่มีหน้าแก้ไข: ใส่ฟิลเตอร์นี้ให้เลย
        /// </summary>
        public PhotoFilter? Filter { get; init; }

        /// <summary>
        /// เปิดหน้าแก้ไขหลังถ่าย (หมุน/ครอบตัด/ฟิลเตอร์) ตามที่แอพที่เรียกขอ (EDIT) — null = ไม่ได้ขอ ใช้ค่าในหน้าตั้งค่า
        /// ไม่มีผลเมื่อ <see cref="Review"/> = false (ไม่มีขั้นตอนตรวจรูป)
        /// </summary>
        public bool? Edit { get; init; }

        /// <summary>ส่งผลเป็นไฟล์ PDF ไฟล์เดียว (หน้าละรูป) แทนรูป JPEG — แอพอื่นขอด้วย OUTPUT_FORMAT = PDF</summary>
        public bool OutputPdf { get; init; }

        /// <summary>ขนาดรูปใน PDF ที่แอพที่เรียกขอ (PDF_QUALITY) — null = ใช้ค่าในหน้าตั้งค่า</summary>
        public PdfQuality? PdfQuality { get; init; }

        /// <summary>ขนาดกระดาษ PDF ที่แอพที่เรียกขอ (PDF_PAGE_SIZE) — null = ค่าที่เลือกล่าสุดในหน้า Export</summary>
        public PdfPageSize? PdfPageSize { get; init; }

        /// <summary>
        /// ข้อความ header/footer ที่ประทับลงในรูป — null = ไม่ประทับ
        /// ถ่ายจากหน้าแรกใช้ค่าในหน้าตั้งค่า / แอพอื่นส่งเองด้วย HEADER_TEXT, FOOTER_TEXT, STAMP_DATE_TIME
        /// </summary>
        public PhotoStamp? Stamp { get; init; }
    }

    /// <summary>
    /// ข้อความที่ประทับลงในรูป JPEG: แถบด้านบน (header) และแถบด้านล่าง (footer) ต่อเพิ่มจากขอบรูป ไม่บังเนื้อรูป
    /// </summary>
    /// <param name="IncludeDateTime">ใส่วันที่และเวลาที่ถ่ายไว้ใน footer (ชิดขวาเมื่อมีข้อความ footer ด้วย)</param>
    public sealed record PhotoStamp(string? Header, string? Footer, bool IncludeDateTime)
    {
        /// <summary>ความยาวข้อความสูงสุดต่อแถบ — ยาวกว่านี้ตัดทิ้ง (แถบละบรรทัดเดียว)</summary>
        public const int MaxTextLength = 200;

        /// <summary>null เมื่อไม่มีอะไรให้ประทับ (ข้อความว่างทั้งคู่ และไม่ใส่วันเวลา)</summary>
        public static PhotoStamp? Create(string? header, string? footer, bool includeDateTime)
        {
            var stamp = new PhotoStamp(Clean(header), Clean(footer), includeDateTime);
            return stamp.Header == null && stamp.Footer == null && !includeDateTime ? null : stamp;
        }

        /// <summary>วันเวลาที่แสดงใน footer — ตามภาษาของเครื่อง (ภาษาไทยเป็นปี พ.ศ.)</summary>
        public static string FormatDateTime(DateTime value)
            => value.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.CurrentCulture);

        private static string? Clean(string? text)
        {
            // แถบละบรรทัดเดียว — ขึ้นบรรทัดใหม่กลายเป็นช่องว่าง
            var value = string.Join(' ', (text ?? "").Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
            return value.Length == 0 ? null : value.Length > MaxTextLength ? value[..MaxTextLength] : value;
        }
    }
}
