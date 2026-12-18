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
    }

    /// <summary>ตัวเลือกของการถ่ายรูป 1 ครั้ง (จากหน้าแรกของแอพ หรือจาก Intent ของแอพอื่น)</summary>
    public sealed class PhotoRequest
    {
        /// <summary>ด้านยาวสุดของรูปมีค่าเริ่มต้น 4000px ใช้ได้กับงานเอกสาร/หลักฐาน และไม่ใช้ RAM มากเกินไป</summary>
        public const int DefaultMaxSize = 4000;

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
    }
}
