namespace Caminco.Services
{
    /// <summary>การตั้งค่าของผู้ใช้ เก็บใน Preferences (เฉพาะในเครื่อง)</summary>
    public static class AppSettings
    {
        private const string EditAfterCaptureKey = "edit_after_capture";
        private const string PhotoSizeKey = "photo_size";
        private const string PdfQualityKey = "pdf_quality";
        private const string PdfPageSizeKey = "pdf_page_size";
        private const string AutoSaveToGalleryKey = "auto_save_to_gallery";
        private const string ShowZoomControlKey = "show_zoom_control";
        private const string ScanAimModeKey = "scan_aim_mode";
        private const string ScanZoomKey = "scan_zoom";
        private const string ShowExposureControlKey = "show_exposure_control";
        private const string PhotoFilterKey = "photo_filter";
        private const string BatchCaptureKey = "batch_capture";
        private const string StampHeaderKey = "stamp_header";
        private const string StampFooterKey = "stamp_footer";
        private const string StampDateTimeKey = "stamp_date_time";

        /// <summary>ข้อความ header ที่ประทับบนรูปที่ถ่ายจากหน้าแรก — ว่าง = ไม่มีแถบด้านบน</summary>
        public static string StampHeader
        {
            get => Preferences.Default.Get(StampHeaderKey, "");
            set => Preferences.Default.Set(StampHeaderKey, value ?? "");
        }

        /// <summary>ข้อความ footer ที่ประทับบนรูปที่ถ่ายจากหน้าแรก</summary>
        public static string StampFooter
        {
            get => Preferences.Default.Get(StampFooterKey, "");
            set => Preferences.Default.Set(StampFooterKey, value ?? "");
        }

        /// <summary>ใส่วันที่และเวลาที่ถ่ายใน footer ของรูปที่ถ่ายจากหน้าแรก</summary>
        public static bool StampDateTime
        {
            get => Preferences.Default.Get(StampDateTimeKey, false);
            set => Preferences.Default.Set(StampDateTimeKey, value);
        }

        /// <summary>
        /// header/footer ของรูปที่ถ่ายจากหน้าแรก — null = ไม่ได้ตั้งไว้
        /// (ไม่ใช้กับแอพอื่นที่เรียกผ่าน Intent: แอพนั้นส่ง HEADER_TEXT / FOOTER_TEXT เอง)
        /// </summary>
        public static PhotoStamp? Stamp => PhotoStamp.Create(StampHeader, StampFooter, StampDateTime);

        /// <summary>โหมดถ่ายหลายรูปต่อเนื่องที่เลือกล่าสุดบนหน้ากล้อง (เปิดจากหน้าแรกของแอพ)</summary>
        public static bool BatchCapture
        {
            get => Preferences.Default.Get(BatchCaptureKey, false);
            set => Preferences.Default.Set(BatchCaptureKey, value);
        }

        /// <summary>ฟิลเตอร์ที่เลือกล่าสุดในหน้าแก้ไขรูป — ใช้เป็นค่าเริ่มต้นของรูปถัดไป (ถ่ายเอกสารหลายแผ่นต่อกัน)</summary>
        public static PhotoFilter LastPhotoFilter
        {
            get => Enum.IsDefined(typeof(PhotoFilter), Preferences.Default.Get(PhotoFilterKey, 0))
                ? (PhotoFilter)Preferences.Default.Get(PhotoFilterKey, 0)
                : PhotoFilter.None;
            set => Preferences.Default.Set(PhotoFilterKey, (int)value);
        }

        /// <summary>แสดงแถบซูมบนหน้ากล้อง (ถ่ายรูป/สแกน) — เปิด/ปิดจากปุ่มเมนูบนหน้ากล้อง</summary>
        public static bool ShowZoomControl
        {
            get => Preferences.Default.Get(ShowZoomControlKey, true);
            set => Preferences.Default.Set(ShowZoomControlKey, value);
        }

        /// <summary>โหมดเล็งเป้าของหน้าสแกน: อ่านเฉพาะ barcode ที่ตรงจุดแดงกลางจอ — ปิด (ค่าเริ่มต้น) = อ่านทุกตัวที่เห็นในจอ</summary>
        public static bool ScanAimMode
        {
            get => Preferences.Default.Get(ScanAimModeKey, false);
            set => Preferences.Default.Set(ScanAimModeKey, value);
        }

        /// <summary>เท่าซูมล่าสุดของหน้าสแกน — ใช้ตอนเปิดหน้าสแกนครั้งถัดไป ค่าเริ่มต้น 2x</summary>
        public static double ScanZoom
        {
            get => Preferences.Default.Get(ScanZoomKey, 2.0);
            set => Preferences.Default.Set(ScanZoomKey, value);
        }

        /// <summary>แสดงแถบปรับแสงบนหน้ากล้อง (ถ่ายรูป/สแกน) — เปิด/ปิดจากปุ่มเมนูบนหน้ากล้อง</summary>
        public static bool ShowExposureControl
        {
            get => Preferences.Default.Get(ShowExposureControlKey, true);
            set => Preferences.Default.Set(ShowExposureControlKey, value);
        }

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

        /// <summary>ขนาดกระดาษ PDF ที่เลือกล่าสุดในหน้า Export — ค่าเริ่มต้น A4</summary>
        public static PdfPageSize PdfPageSize
        {
            get => PdfPageSizes.ParseExtraValue(Preferences.Default.Get(PdfPageSizeKey, "")) ?? PdfPageSize.A4;
            set => Preferences.Default.Set(PdfPageSizeKey, value.ToExtraValue());
        }

        /// <summary>ขนาดรูปในไฟล์ PDF ที่เลือกล่าสุดในหน้า Export — ค่าเริ่มต้น มาตรฐาน (ย่อให้ไฟล์เล็กลง) ใช้กับ Intent ที่ไม่ส่ง PDF_QUALITY ด้วย</summary>
        public static PdfQuality PdfQuality
        {
            get => PdfQualities.ParseExtraValue(Preferences.Default.Get(PdfQualityKey, "")) ?? PdfQuality.Standard;
            set => Preferences.Default.Set(PdfQualityKey, value.ToExtraValue());
        }

        /// <summary>
        /// เปิดหน้าแก้ไขรูป (หมุน/ครอบตัด/ฟิลเตอร์เอกสาร) หลังถ่ายทุกครั้ง — ใช้ทั้งการถ่ายจากหน้าแรกและจากแอพอื่นที่เรียกผ่าน Intent
        /// (เมื่อแอพที่เรียกส่ง REVIEW = false จะไม่มีขั้นตรวจ/แก้ไขรูป)
        /// </summary>
        public static bool EditAfterCapture
        {
            get => Preferences.Default.Get(EditAfterCaptureKey, false);
            set => Preferences.Default.Set(EditAfterCaptureKey, value);
        }
    }
}
