using Android.App;
using Android.Content;
using Caminco.Services;

namespace Caminco.Platforms.Android
{
    /// <summary>
    /// สัญญาการเรียกสแกนจากแอพอื่นผ่าน Android Intent (startActivityForResult / ActivityResultLauncher)
    ///
    /// Action (เลือกอย่างใดอย่างหนึ่ง):
    ///   th.co.inisis.caminco.SCAN               — action ของแอพนี้
    ///   com.google.zxing.client.android.SCAN    — ใช้แทน ZXing Barcode Scanner ได้ทันที
    ///
    /// Extras ขาเข้า (ไม่บังคับ):
    ///   PROMPT_MESSAGE      string  ข้อความบนหน้าสแกน
    ///   SCAN_FORMATS        string  รูปแบบที่อ่าน คั่นด้วย , เช่น "QR_CODE,CODE_128" (ไม่ระบุ = ทุกแบบ)
    ///   SCAN_MODE           string  QR_CODE_MODE | PRODUCT_MODE | ONE_D_MODE | DATA_MATRIX_MODE | ...
    ///   ALLOW_MANUAL_INPUT  bool    แสดงปุ่ม "ป้อนด้วยตนเอง" (ค่าเริ่มต้น true)
    ///   TORCH_ON            bool    เปิดไฟฉายตั้งแต่เริ่ม (ค่าเริ่มต้น false)
    ///   SAVE_HISTORY        bool    บันทึกผลลงประวัติของแอพนี้ (ค่าเริ่มต้น true)
    ///
    /// ผลลัพธ์: RESULT_OK พร้อม extras
    ///   SCAN_RESULT         string  ข้อความที่สแกนได้
    ///   SCAN_RESULT_FORMAT  string  เช่น QR_CODE, CODE_128, EAN_13 — ป้อนเอง = MANUAL
    ///   SCAN_RESULT_BYTES   byte[]  ข้อมูลดิบ (ถ้ามี)
    ///   SCAN_RESULT_SOURCE  string  CAMERA | MANUAL
    /// หรือ RESULT_CANCELED เมื่อผู้ใช้กดย้อนกลับ / ไม่ให้สิทธิ์กล้อง
    /// </summary>
    public static class ScanIntentContract
    {
        public const string ActionScan = "th.co.inisis.caminco.SCAN";
        public const string ZXingActionScan = "com.google.zxing.client.android.SCAN";

        public const string ExtraPromptMessage = "PROMPT_MESSAGE";
        public const string ExtraScanFormats = "SCAN_FORMATS";
        public const string ExtraScanMode = "SCAN_MODE";
        public const string ExtraAllowManualInput = "ALLOW_MANUAL_INPUT";
        public const string ExtraTorchOn = "TORCH_ON";
        public const string ExtraSaveHistory = "SAVE_HISTORY";

        public const string ExtraResult = "SCAN_RESULT";
        public const string ExtraResultFormat = "SCAN_RESULT_FORMAT";
        public const string ExtraResultBytes = "SCAN_RESULT_BYTES";
        public const string ExtraResultSource = "SCAN_RESULT_SOURCE";

        public static ScanRequest ParseRequest(Intent? intent, string? callerPackage)
        {
            if (intent == null)
                return new ScanRequest { FromIntent = true, CallerPackage = callerPackage };

            return new ScanRequest
            {
                FromIntent = true,
                CallerPackage = callerPackage,
                Prompt = intent.GetStringExtra(ExtraPromptMessage),
                Formats = BarcodeFormatMap.ParseRequested(GetStringOrArray(intent, ExtraScanFormats), intent.GetStringExtra(ExtraScanMode)),
                AllowManualInput = intent.GetBooleanExtra(ExtraAllowManualInput, true),
                TorchOn = intent.GetBooleanExtra(ExtraTorchOn, false),
            };
        }

        public static bool ShouldSaveHistory(Intent? intent) => intent?.GetBooleanExtra(ExtraSaveHistory, true) ?? true;

        public static Intent BuildResultIntent(ScanResult result)
        {
            var data = new Intent(ActionScan);
            data.PutExtra(ExtraResult, result.Value);
            data.PutExtra(ExtraResultFormat, result.Format);
            data.PutExtra(ExtraResultSource, result.IsManual ? "MANUAL" : "CAMERA");
            if (result.RawBytes is { Length: > 0 })
                data.PutExtra(ExtraResultBytes, result.RawBytes);
            return data;
        }

        /// <summary>SCAN_FORMATS รับได้ทั้ง string ("QR_CODE,CODE_128") และ string[]</summary>
        private static string? GetStringOrArray(Intent intent, string key)
        {
            var text = intent.GetStringExtra(key);
            if (!string.IsNullOrEmpty(text))
                return text;
            var array = intent.GetStringArrayExtra(key);
            return array is { Length: > 0 } ? string.Join(',', array) : null;
        }
    }
}
