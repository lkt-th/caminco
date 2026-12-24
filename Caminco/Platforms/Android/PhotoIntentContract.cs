using Android.Content;
using Android.Provider;
using Caminco.Services;

namespace Caminco.Platforms.Android
{
    /// <summary>
    /// สัญญาการเรียกถ่ายรูปจากแอพอื่นผ่าน Android Intent (startActivityForResult / ActivityResultLauncher)
    ///
    /// Action:
    ///   th.co.inisis.caminco.CAPTURE          — action ของแอพนี้
    ///   android.media.action.IMAGE_CAPTURE    — action มาตรฐานของ Android (MediaStore.ACTION_IMAGE_CAPTURE)
    ///                                           Android 11+ ต้องระบุ setPackage("th.co.inisis.caminco") ด้วย
    ///                                           (ระบบส่ง IMAGE_CAPTURE แบบไม่ระบุแอพให้เฉพาะกล้องที่ติดมากับเครื่อง)
    ///
    /// Extras ขาเข้า (ไม่บังคับ):
    ///   output              Uri     (MediaStore.EXTRA_OUTPUT) ให้เขียน JPEG ลง Uri นี้ — ต้องให้สิทธิ์เขียน (FLAG_GRANT_WRITE_URI_PERMISSION)
    ///   PROMPT_MESSAGE      string  ข้อความบนหน้าถ่ายรูป
    ///   MAX_SIZE            int     ย่อให้ด้านยาวสุดไม่เกินค่านี้ (px) ค่าเริ่มต้น 4000 — 0 = ไม่ย่อ (หมุนด้วย EXIF)
    ///   JPEG_QUALITY        int     1-100 ค่าเริ่มต้น 90
    ///   REVIEW              bool    แสดงรูปให้ตรวจก่อนส่ง (ถ่ายใหม่ได้) ค่าเริ่มต้น true
    ///   TORCH_ON            bool    เปิดไฟฉายตั้งแต่เริ่ม
    ///   SAVE_HISTORY        bool    เก็บรูปในประวัติของแอพนี้ ค่าเริ่มต้น true
    ///   FILTER              string  ฟิลเตอร์เอกสาร: NONE / DOCUMENT / GRAYSCALE / BLACK_WHITE (ไม่ส่ง = ฟิลเตอร์ล่าสุดของผู้ใช้ในหน้าแก้ไข)
    ///                               เปิด "แก้ไขรูปหลังถ่าย": เลือกไว้ก่อน ผู้ใช้เปลี่ยนได้ / ไม่ได้เปิดหรือ REVIEW = false: ใส่ให้เลย
    ///   EDIT                bool    เปิด/ปิดหน้าแก้ไขหลังถ่าย (หมุน/ครอบตัด/ฟิลเตอร์) ครั้งนี้ ไม่สนค่าในหน้าตั้งค่า
    ///                               ไม่ส่ง = ใช้ค่าในหน้าตั้งค่า / ไม่มีผลเมื่อ REVIEW = false
    ///   MULTIPLE            bool    ถ่ายหลายรูปต่อเนื่อง แล้วส่งกลับทีเดียว (รับ android.intent.extra.ALLOW_MULTIPLE ด้วย)
    ///                               ใช้ไม่ได้กับ output (Uri เดียว) — ส่ง output มาด้วยจะได้รูปเดียว
    ///   MAX_PHOTOS          int     จำนวนรูปสูงสุดเมื่อ MULTIPLE (ค่าเริ่มต้น 20, ไม่เกิน 100)
    ///   OUTPUT_FORMAT       string  JPEG (ค่าเริ่มต้น) / PDF = รวมทุกรูปเป็น PDF ไฟล์เดียว หน้าละรูป ขนาด A4
    ///                               ใช้กับ MULTIPLE ได้แม้ส่ง output มา (PDF เขียนลง output ไฟล์เดียว)
    ///   PDF_QUALITY         string  ขนาดรูปใน PDF: ORIGINAL (ไม่ย่อ) / STANDARD (2000px, JPEG 80) / SMALL (1400px, JPEG 70)
    ///                               ไม่ส่ง = ค่าที่ผู้ใช้เลือกล่าสุดในหน้า Export เป็น PDF (เริ่มต้น STANDARD)
    ///   PDF_PAGE_SIZE       string  ขนาดกระดาษ PDF: A4 / LETTER (มีขอบ แนวตามรูป) / FIT (หน้าเท่ารูป ไม่มีขอบ)
    ///                               ไม่ส่ง = ค่าที่ผู้ใช้เลือกล่าสุด (เริ่มต้น A4)
    ///   HEADER_TEXT         string  ข้อความแถบบนที่ประทับลงในรูป (ต่อเพิ่มจากขอบรูป ไม่บังรูป) บรรทัดเดียว ไม่เกิน 200 ตัวอักษร
    ///   FOOTER_TEXT         string  ข้อความแถบล่างที่ประทับลงในรูป
    ///   STAMP_DATE_TIME     bool    ใส่วันที่และเวลาที่ถ่ายในแถบล่าง (ชิดขวาเมื่อมี FOOTER_TEXT ด้วย)
    ///                               ไม่ส่งทั้งสามค่า = ไม่ประทับ (ค่า header/footer ในหน้าตั้งค่าใช้กับการถ่ายจากหน้าแรกเท่านั้น)
    ///                               ใช้กับทุกโหมด รวมถึง REVIEW = false และ OUTPUT_FORMAT = PDF (ประทับก่อนรวมเป็น PDF)
    ///
    /// ผลลัพธ์: RESULT_OK
    ///   data (Intent.getData)  content:// Uri ของรูป (อ่านได้ด้วยสิทธิ์ชั่วคราวที่แนบมา) — หรือ Uri ของ output ถ้าส่งมา
    ///   PHOTO_URI           string  Uri เดียวกับ data
    ///   PHOTO_WIDTH / PHOTO_HEIGHT  int
    ///   PHOTO_MIME_TYPE     string  image/jpeg
    ///   PHOTO_FILTER        string  ฟิลเตอร์ที่ใส่ในรูปจริง (ผู้ใช้อาจเปลี่ยนจากที่ขอ) NONE / DOCUMENT / GRAYSCALE / BLACK_WHITE
    ///   (ค่าข้างบนเป็นของรูปแรก — ทุกรูปตามลำดับที่ถ่าย หรือที่ผู้ใช้เรียงใหม่ ทั้งโหมดรูปเดียวและหลายรูป:)
    ///   ClipData            Uri ทุกรูป (สิทธิ์อ่านชั่วคราวเหมือน data)
    ///   PHOTO_COUNT         int
    ///   PHOTO_URIS          string[]
    ///   PHOTO_WIDTHS / PHOTO_HEIGHTS  int[]
    ///   PHOTO_FILTERS       string[]
    ///   data (extra)        Bitmap  รูปย่อ — เฉพาะ IMAGE_CAPTURE ที่ไม่ได้ส่ง output (ตามมาตรฐาน Android)
    ///
    /// ผลลัพธ์เมื่อ OUTPUT_FORMAT = PDF: RESULT_OK (ไม่มี PHOTO_* — รูปฝังอยู่ใน PDF แล้ว)
    ///   data (Intent.getData)  content:// Uri ของ PDF (type application/pdf, ClipData มี Uri เดียวกัน) — หรือ Uri ของ output ถ้าส่งมา
    ///   PDF_URI             string  Uri เดียวกับ data
    ///   PDF_PAGE_COUNT      int     จำนวนหน้า (= จำนวนรูป)
    /// หรือ RESULT_CANCELED เมื่อผู้ใช้ปิด / ไม่ให้สิทธิ์กล้อง / บันทึกไม่สำเร็จ
    /// </summary>
    public static class PhotoIntentContract
    {
        public const string ActionCapture = "th.co.inisis.caminco.CAPTURE";
        public const string ActionImageCapture = MediaStore.ActionImageCapture; // android.media.action.IMAGE_CAPTURE

        public const string ExtraPromptMessage = "PROMPT_MESSAGE";
        public const string ExtraMaxSize = "MAX_SIZE";
        public const string ExtraJpegQuality = "JPEG_QUALITY";
        public const string ExtraReview = "REVIEW";
        public const string ExtraTorchOn = "TORCH_ON";
        public const string ExtraSaveHistory = "SAVE_HISTORY";
        public const string ExtraFilter = "FILTER";
        public const string ExtraEdit = "EDIT";
        public const string ExtraMultiple = "MULTIPLE";
        public const string ExtraMaxPhotos = "MAX_PHOTOS";
        public const string ExtraOutputFormat = "OUTPUT_FORMAT";
        public const string ExtraPdfQuality = "PDF_QUALITY";
        public const string ExtraPdfPageSize = "PDF_PAGE_SIZE";
        public const string ExtraHeaderText = "HEADER_TEXT";
        public const string ExtraFooterText = "FOOTER_TEXT";
        public const string ExtraStampDateTime = "STAMP_DATE_TIME";
        public const string ExtraPdfUri = "PDF_URI";
        public const string ExtraPdfPageCount = "PDF_PAGE_COUNT";

        public const string ExtraPhotoUri = "PHOTO_URI";
        public const string ExtraPhotoWidth = "PHOTO_WIDTH";
        public const string ExtraPhotoHeight = "PHOTO_HEIGHT";
        public const string ExtraPhotoMimeType = "PHOTO_MIME_TYPE";
        public const string ExtraPhotoFilter = "PHOTO_FILTER";
        public const string ExtraPhotoCount = "PHOTO_COUNT";
        public const string ExtraPhotoUris = "PHOTO_URIS";
        public const string ExtraPhotoWidths = "PHOTO_WIDTHS";
        public const string ExtraPhotoHeights = "PHOTO_HEIGHTS";
        public const string ExtraPhotoFilters = "PHOTO_FILTERS";

        /// <summary>authority ของ FileProvider ที่ประกาศใน AndroidManifest.xml (${applicationId}.photos)</summary>
        public static string Authority(Context context) => $"{context.PackageName}.photos";

        public static PhotoRequest ParseRequest(Intent? intent)
        {
            // output เป็น Uri เดียว — ส่งหลายรูปกลับทางนั้นไม่ได้ (ยกเว้น PDF ซึ่งเป็นไฟล์เดียวอยู่แล้ว)
            var multiple = intent != null
                && (intent.GetBooleanExtra(ExtraMultiple, false) || intent.GetBooleanExtra(Intent.ExtraAllowMultiple, false))
                && (GetOutputUri(intent) == null || IsPdf(intent));
            return ParseRequest(intent, multiple
                ? Math.Clamp(intent!.GetIntExtra(ExtraMaxPhotos, PhotoRequest.DefaultMaxPhotos), 1, PhotoRequest.MaxPhotosLimit)
                : 1);
        }

        private static PhotoRequest ParseRequest(Intent? intent, int maxPhotos) => new()
        {
            MaxPhotos = maxPhotos,
            Prompt = intent?.GetStringExtra(ExtraPromptMessage),
            MaxSize = intent?.GetIntExtra(ExtraMaxSize, PhotoRequest.DefaultMaxSize) ?? PhotoRequest.DefaultMaxSize,
            Quality = intent?.GetIntExtra(ExtraJpegQuality, 90) ?? 90,
            Review = intent?.GetBooleanExtra(ExtraReview, true) ?? true,
            TorchOn = intent?.GetBooleanExtra(ExtraTorchOn, false) ?? false,
            SaveHistory = intent?.GetBooleanExtra(ExtraSaveHistory, true) ?? true,
            Filter = PhotoFilters.ParseExtraValue(intent?.GetStringExtra(ExtraFilter)),
            // ไม่ส่งมา = null (ใช้ค่าในหน้าตั้งค่า) — GetBooleanExtra แยก "ไม่ส่ง" กับ false ไม่ได้ จึงเช็ก HasExtra ก่อน
            Edit = intent?.HasExtra(ExtraEdit) == true ? intent.GetBooleanExtra(ExtraEdit, false) : null,
            OutputPdf = IsPdf(intent),
            PdfQuality = PdfQualities.ParseExtraValue(intent?.GetStringExtra(ExtraPdfQuality)),
            PdfPageSize = PdfPageSizes.ParseExtraValue(intent?.GetStringExtra(ExtraPdfPageSize)),
            Stamp = PhotoStamp.Create(
                intent?.GetStringExtra(ExtraHeaderText),
                intent?.GetStringExtra(ExtraFooterText),
                intent?.GetBooleanExtra(ExtraStampDateTime, false) ?? false),
        };

        private static bool IsPdf(Intent? intent)
            => string.Equals(intent?.GetStringExtra(ExtraOutputFormat)?.Trim(), "PDF", StringComparison.OrdinalIgnoreCase);

        /// <summary>Uri ปลายทางที่แอพที่เรียกเตรียมไว้ (MediaStore.EXTRA_OUTPUT) — null = ไม่ได้ส่งมา</summary>
        public static global::Android.Net.Uri? GetOutputUri(Intent? intent)
        {
            if (intent == null)
                return null;
#pragma warning disable CA1422 // GetParcelableExtra(string, Class) ใช้ได้ตั้งแต่ API 33 — แบบเดิมยังทำงานบนทุกรุ่น
            return intent.GetParcelableExtra(MediaStore.ExtraOutput) as global::Android.Net.Uri;
#pragma warning restore CA1422
        }
    }
}
