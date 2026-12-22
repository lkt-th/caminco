using System.Text.Json;
using System.Text.Json.Serialization;

namespace Caminco.Services
{
    /// <summary>รายการในประวัติ — ผลสแกน หรือรูปถ่าย (มี <see cref="PhotoPath"/>)</summary>
    public sealed class ScanHistoryItem
    {
        public const string PhotoFormat = "PHOTO";
        public const string PdfFormat = "PDF";

        public string Value { get; set; } = "";
        public string Format { get; set; } = "";
        public DateTime ScannedAt { get; set; }
        /// <summary>แอพที่เรียกผ่าน Intent (ว่าง = ทำจากหน้าแรก)</summary>
        public string? Caller { get; set; }
        /// <summary>ไฟล์รูป (รายการที่เป็นรูปถ่าย) หรือรูปย่อหน้าแรก (รายการที่เป็น PDF — อาจว่าง)</summary>
        public string? PhotoPath { get; set; }
        /// <summary>ไฟล์ PDF (เฉพาะรายการที่เป็น PDF)</summary>
        public string? PdfPath { get; set; }

        [JsonIgnore]
        public bool IsPdf => !string.IsNullOrEmpty(PdfPath);

        [JsonIgnore]
        public bool IsPhoto => !IsPdf && !string.IsNullOrEmpty(PhotoPath);

        [JsonIgnore]
        public bool IsText => !IsPhoto && !IsPdf;

        /// <summary>PDF ที่มีรูปย่อหน้าแรก</summary>
        [JsonIgnore]
        public bool HasPdfThumb => IsPdf && !string.IsNullOrEmpty(PhotoPath);

        /// <summary>PDF ที่ไม่มีรูปย่อ (แสดงไอคอนแทน)</summary>
        [JsonIgnore]
        public bool IsPdfWithoutThumb => IsPdf && string.IsNullOrEmpty(PhotoPath);

        /// <summary>ข้อความเป็นลิงก์ http/https (เปิดในเบราว์เซอร์ได้)</summary>
        [JsonIgnore]
        public bool IsLink => IsText
            && Uri.TryCreate(Value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

        /// <summary>ไอคอน (Material Icons Round) ตามชนิดของรายการ</summary>
        [JsonIgnore]
        public string IconGlyph => IsPdf ? "\ue415"            // picture_as_pdf
            : IsPhoto ? "\ue412"                                // photo_camera
            : Format == BarcodeFormatMap.ManualFormat ? "\ue312" // keyboard
            : IsLink ? "\ue157"                                  // link
            : Is2D(Format) ? "\ue00a"                            // qr_code_2
            : "\ue8f3";                                          // view_week (barcode 1 มิติ)

        /// <summary>ชื่อรูปแบบสำหรับแสดงผล เช่น QR_CODE → QR Code</summary>
        [JsonIgnore]
        public string FormatDisplay => DisplayFormat(Format);

        [JsonIgnore]
        public string TimeDisplay
        {
            get
            {
                var day = ScannedAt.Date;
                var today = DateTime.Today;
                if (day == today)
                    return $"วันนี้ {ScannedAt:HH:mm}";
                if (day == today.AddDays(-1))
                    return $"เมื่อวาน {ScannedAt:HH:mm}";
                return ScannedAt.ToString("d MMM yyyy HH:mm", ThaiCulture);
            }
        }

        [JsonIgnore]
        public string Subtitle => string.IsNullOrEmpty(Caller)
            ? $"{FormatDisplay} · {TimeDisplay}"
            : $"{FormatDisplay} · {TimeDisplay} · {Caller}";

        /// <summary>เทียบว่าเป็นรายการเดียวกัน (รายการถูกโหลดใหม่จาก Preferences ทุกครั้ง จึงเทียบ reference ไม่ได้)</summary>
        public bool SameAs(ScanHistoryItem other)
            => ScannedAt == other.ScannedAt && Value == other.Value && Format == other.Format && PhotoPath == other.PhotoPath && PdfPath == other.PdfPath;

        /// <summary>ลบไฟล์ของรายการนี้ (รูป / PDF และรูปย่อ)</summary>
        internal void DeleteFiles()
        {
            PhotoStore.Delete(PhotoPath);
            PhotoStore.Delete(PdfPath);
        }

        private static readonly System.Globalization.CultureInfo ThaiCulture = CreateThaiCulture();

        /// <summary>เดือนภาษาไทย ปี ค.ศ. (ปฏิทินเกรกอเรียน) — ตรงกับรูปแบบวันที่เดิมของแอพ</summary>
        private static System.Globalization.CultureInfo CreateThaiCulture()
        {
            var culture = new System.Globalization.CultureInfo("th-TH");
            culture.DateTimeFormat.Calendar = new System.Globalization.GregorianCalendar();
            return culture;
        }

        private static bool Is2D(string format) => format is "QR_CODE" or "MICRO_QR_CODE" or "DATA_MATRIX" or "AZTEC" or "PDF_417" or "MICRO_PDF_417";

        private static string DisplayFormat(string format) => format switch
        {
            PhotoFormat => "รูปถ่าย",
            PdfFormat => "PDF",
            BarcodeFormatMap.ManualFormat => "ป้อนเอง",
            "QR_CODE" => "QR Code",
            "MICRO_QR_CODE" => "Micro QR",
            "DATA_MATRIX" => "Data Matrix",
            "AZTEC" => "Aztec",
            "PDF_417" => "PDF417",
            "MICRO_PDF_417" => "MicroPDF417",
            "CODE_128" => "Code 128",
            "CODE_39" => "Code 39",
            "CODE_93" => "Code 93",
            "CODABAR" => "Codabar",
            "EAN_13" => "EAN-13",
            "EAN_8" => "EAN-8",
            "ITF" => "ITF",
            "UPC_A" => "UPC-A",
            "UPC_E" => "UPC-E",
            "RSS_14" => "GS1 DataBar",
            _ => format
        };
    }

    [JsonSerializable(typeof(List<ScanHistoryItem>))]
    internal partial class ScanHistoryJsonContext : JsonSerializerContext;

    /// <summary>ประวัติการสแกน/ถ่ายรูปล่าสุด เก็บใน Preferences (เฉพาะในเครื่อง) — ไฟล์รูปถูกลบตามเมื่อหลุดจากประวัติ</summary>
    public static class ScanHistory
    {
        private const string Key = "scan_history";
        private const int MaxItems = 100;
        private static readonly object Gate = new();

        public static event EventHandler? Changed;

        public static List<ScanHistoryItem> Load()
        {
            lock (Gate)
            {
                try
                {
                    var json = Preferences.Default.Get(Key, "");
                    if (string.IsNullOrEmpty(json))
                        return [];
                    return JsonSerializer.Deserialize(json, ScanHistoryJsonContext.Default.ListScanHistoryItem) ?? [];
                }
                catch
                {
                    // ข้อมูลเสีย — เริ่มใหม่ ดีกว่าแอพเด้ง
                    return [];
                }
            }
        }

        public static void Add(ScanResult result, string? caller = null) => Add(new ScanHistoryItem
        {
            Value = result.Value,
            Format = result.Format,
            ScannedAt = result.ScannedAt,
            Caller = caller
        });

        public static void AddPhoto(PhotoResult photo, string? caller = null) => Add(new ScanHistoryItem
        {
            Value = $"รูปภาพ {photo.Width}×{photo.Height}",
            Format = ScanHistoryItem.PhotoFormat,
            ScannedAt = photo.TakenAt,
            Caller = caller,
            PhotoPath = photo.FilePath
        });

        public static void AddPdf(PdfResult pdf, string? caller = null) => Add(new ScanHistoryItem
        {
            Value = $"{Path.GetFileNameWithoutExtension(pdf.FilePath)} · {pdf.PageCount} หน้า",
            Format = ScanHistoryItem.PdfFormat,
            ScannedAt = pdf.CreatedAt,
            Caller = caller,
            PhotoPath = pdf.ThumbPath,
            PdfPath = pdf.FilePath
        });

        private static void Add(ScanHistoryItem item)
        {
            lock (Gate)
            {
                var items = Load();
                items.Insert(0, item);
                if (items.Count > MaxItems)
                {
                    foreach (var removed in items.Skip(MaxItems))
                        removed.DeleteFiles();
                    items.RemoveRange(MaxItems, items.Count - MaxItems);
                }
                Save(items);
            }
            Changed?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>ลบรายการเดียว (และไฟล์รูปของรายการนั้น)</summary>
        public static void Remove(ScanHistoryItem item)
        {
            lock (Gate)
            {
                var items = Load();
                var index = items.FindIndex(i => i.SameAs(item));
                if (index < 0)
                    return;
                items[index].DeleteFiles();
                items.RemoveAt(index);
                Save(items);
            }
            Changed?.Invoke(null, EventArgs.Empty);
        }

        public static void Clear()
        {
            lock (Gate)
            {
                foreach (var item in Load())
                    item.DeleteFiles();
                Preferences.Default.Remove(Key);
            }
            Changed?.Invoke(null, EventArgs.Empty);
        }

        private static void Save(List<ScanHistoryItem> items)
            => Preferences.Default.Set(Key, JsonSerializer.Serialize(items, ScanHistoryJsonContext.Default.ListScanHistoryItem));
    }
}
