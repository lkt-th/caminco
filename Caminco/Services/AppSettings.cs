namespace Caminco.Services
{
    /// <summary>การตั้งค่าของผู้ใช้ เก็บใน Preferences (เฉพาะในเครื่อง)</summary>
    public static class AppSettings
    {
        private const string EditAfterCaptureKey = "edit_after_capture";
        private const string PhotoSizeKey = "photo_size";
        private const string AutoSaveToGalleryKey = "auto_save_to_gallery";

        /// <summary>
        /// บันทึกสำเนารูปลงคลังภาพ (Pictures/Caminco) ทันทีหลังกด "ใช้รูปนี้"
        /// ไม่ใช้กับรูปชั่วคราวที่แอพอื่นขอด้วย SAVE_HISTORY = false
        /// </summary>
        public static bool AutoSaveToGallery
        {
            get => Preferences.Default.Get(AutoSaveToGalleryKey, false);
            set => Preferences.Default.Set(AutoSaveToGalleryKey, value);
        }

        /// <summary>
        /// ความละเอียดภาพถ่ายที่ผู้ใช้เลือก (จากรายการที่กล้องรองรับ) — null = อัตโนมัติ
        /// (จำกัด ~12MP บนเครื่อง RAM น้อย แล้วย่อให้ด้านยาวไม่เกิน 4000px)
        /// </summary>
        public static Controls.CameraSize? PhotoSize
        {
            get => Controls.CameraSize.Parse(Preferences.Default.Get(PhotoSizeKey, ""));
            set => Preferences.Default.Set(PhotoSizeKey, value?.ToString() ?? "");
        }

        /// <summary>
        /// เปิดหน้าแก้ไขรูป (หมุน/ครอบตัด) หลังถ่ายทุกครั้ง — ใช้ทั้งการถ่ายจากหน้าแรกและจากแอพอื่นที่เรียกผ่าน Intent
        /// (เมื่อแอพที่เรียกส่ง REVIEW = false จะไม่มีขั้นตรวจ/แก้ไขรูป)
        /// </summary>
        public static bool EditAfterCapture
        {
            get => Preferences.Default.Get(EditAfterCaptureKey, false);
            set => Preferences.Default.Set(EditAfterCaptureKey, value);
        }
    }
}
