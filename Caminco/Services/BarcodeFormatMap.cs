using BarcodeScanning;

namespace Caminco.Services
{
    /// <summary>
    /// แปลงชื่อรูปแบบ barcode ระหว่าง enum ของ BarcodeScanning.Native.Maui กับชื่อมาตรฐานแบบ ZXing
    /// (QR_CODE, CODE_128, EAN_13, ...) ที่ใช้ใน Intent — แอพที่เคยเรียก ZXing Barcode Scanner ใช้ต่อได้เลย
    /// จับคู่ด้วยชื่อ enum เป็น string เพื่อไม่ผูกกับค่าตัวเลขของไลบรารี
    /// </summary>
    public static class BarcodeFormatMap
    {
        public const string ManualFormat = "MANUAL";
        public const string UnknownFormat = "UNKNOWN";

        /// <summary>ชื่อ enum ของไลบรารี → ชื่อแบบ ZXing</summary>
        private static readonly Dictionary<string, string> LibToZxing = new(StringComparer.OrdinalIgnoreCase)
        {
            ["QRCode"] = "QR_CODE",
            ["MicroQR"] = "MICRO_QR_CODE",
            ["DataMatrix"] = "DATA_MATRIX",
            ["Aztec"] = "AZTEC",
            ["Pdf417"] = "PDF_417",
            ["MicroPdf417"] = "MICRO_PDF_417",
            ["Code128"] = "CODE_128",
            ["Code39"] = "CODE_39",
            ["Code93"] = "CODE_93",
            ["CodaBar"] = "CODABAR",
            ["Ean13"] = "EAN_13",
            ["Ean8"] = "EAN_8",
            ["Itf"] = "ITF",
            ["Upca"] = "UPC_A",
            ["Upce"] = "UPC_E",
            ["GS1DataBar"] = "RSS_14",
        };

        private static readonly Dictionary<string, string> ZxingToLib =
            LibToZxing.ToDictionary(kv => kv.Value, kv => kv.Key, StringComparer.OrdinalIgnoreCase);

        /// <summary>SCAN_MODE แบบ ZXing → รายการรูปแบบ</summary>
        private static readonly Dictionary<string, string[]> ZxingModes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["QR_CODE_MODE"] = ["QR_CODE"],
            ["DATA_MATRIX_MODE"] = ["DATA_MATRIX"],
            ["AZTEC_MODE"] = ["AZTEC"],
            ["PDF417_MODE"] = ["PDF_417"],
            ["PRODUCT_MODE"] = ["UPC_A", "UPC_E", "EAN_8", "EAN_13"],
            ["ONE_D_MODE"] = ["UPC_A", "UPC_E", "EAN_8", "EAN_13", "CODE_39", "CODE_93", "CODE_128", "ITF", "CODABAR", "RSS_14"],
        };

        public static IEnumerable<string> SupportedFormats => LibToZxing.Values;

        public static string ToZxingName(BarcodeFormats format)
        {
            var name = format.ToString();
            return LibToZxing.TryGetValue(name, out var zxing) ? zxing : (string.IsNullOrEmpty(name) ? UnknownFormat : name.ToUpperInvariant());
        }

        /// <summary>
        /// แยกค่า SCAN_FORMATS ("QR_CODE,CODE_128") และ/หรือ SCAN_MODE ("PRODUCT_MODE") เป็นรายการชื่อแบบ ZXing
        /// ชื่อที่ไม่รู้จักถูกข้าม — คืน null ถ้าไม่ได้ระบุ/ไม่มีชื่อที่รู้จักเลย (= อ่านทุกแบบ)
        /// </summary>
        public static IReadOnlyCollection<string>? ParseRequested(string? formats, string? mode)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(mode) && ZxingModes.TryGetValue(mode.Trim(), out var modeFormats))
                result.UnionWith(modeFormats);

            if (!string.IsNullOrWhiteSpace(formats))
            {
                foreach (var part in formats.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
                {
                    if (ZxingToLib.ContainsKey(part))
                        result.Add(part.ToUpperInvariant());
                    else if (LibToZxing.TryGetValue(part, out var zxing)) // รับชื่อ enum ของไลบรารีด้วย เช่น QRCode
                        result.Add(zxing);
                }
            }

            return result.Count == 0 ? null : result;
        }

        /// <summary>รายการชื่อแบบ ZXing → flags ของไลบรารี (null = ทุกแบบ)</summary>
        public static BarcodeFormats? ToSymbologies(IReadOnlyCollection<string>? formats)
        {
            if (formats == null || formats.Count == 0)
                return null;

            long flags = 0;
            foreach (var zxing in formats)
            {
                if (ZxingToLib.TryGetValue(zxing, out var libName)
                    && Enum.TryParse<BarcodeFormats>(libName, ignoreCase: true, out var value))
                {
                    flags |= Convert.ToInt64(value);
                }
            }

            return flags == 0 ? null : (BarcodeFormats)Enum.ToObject(typeof(BarcodeFormats), flags);
        }
    }
}
