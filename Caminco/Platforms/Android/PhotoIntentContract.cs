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
    ///
    /// ผลลัพธ์: RESULT_OK
    ///   data (Intent.getData)  content:// Uri ของรูป (อ่านได้ด้วยสิทธิ์ชั่วคราวที่แนบมา) — หรือ Uri ของ output ถ้าส่งมา
    ///   PHOTO_URI           string  Uri เดียวกับ data
    ///   PHOTO_WIDTH / PHOTO_HEIGHT  int
    ///   PHOTO_MIME_TYPE     string  image/jpeg
    ///   data (extra)        Bitmap  รูปย่อ — เฉพาะ IMAGE_CAPTURE ที่ไม่ได้ส่ง output (ตามมาตรฐาน Android)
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

        public const string ExtraPhotoUri = "PHOTO_URI";
        public const string ExtraPhotoWidth = "PHOTO_WIDTH";
        public const string ExtraPhotoHeight = "PHOTO_HEIGHT";
        public const string ExtraPhotoMimeType = "PHOTO_MIME_TYPE";

        /// <summary>authority ของ FileProvider ที่ประกาศใน AndroidManifest.xml (${applicationId}.photos)</summary>
        public static string Authority(Context context) => $"{context.PackageName}.photos";

        public static PhotoRequest ParseRequest(Intent? intent) => new()
        {
            Prompt = intent?.GetStringExtra(ExtraPromptMessage),
            MaxSize = intent?.GetIntExtra(ExtraMaxSize, PhotoRequest.DefaultMaxSize) ?? PhotoRequest.DefaultMaxSize,
            Quality = intent?.GetIntExtra(ExtraJpegQuality, 90) ?? 90,
            Review = intent?.GetBooleanExtra(ExtraReview, true) ?? true,
            TorchOn = intent?.GetBooleanExtra(ExtraTorchOn, false) ?? false,
            SaveHistory = intent?.GetBooleanExtra(ExtraSaveHistory, true) ?? true,
        };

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
