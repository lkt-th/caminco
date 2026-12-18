namespace Caminco.Services
{
    /// <summary>ข้อความแจ้งสั้น ๆ ที่หายไปเอง (แทน dialog ที่ต้องกดปิด)</summary>
    public static class Toast
    {
        public static void Show(string message)
        {
#if ANDROID
            MainThread.BeginInvokeOnMainThread(() =>
                Android.Widget.Toast.MakeText(Platform.AppContext, message, Android.Widget.ToastLength.Short)?.Show());
#endif
        }

        /// <summary>
        /// แจ้งว่าคัดลอกแล้ว — Android 13+ ระบบแสดงแถบยืนยันการคัดลอกเองอยู่แล้ว จึงไม่แสดงซ้ำ
        /// </summary>
        public static void ShowCopied()
        {
#if ANDROID
            if (!OperatingSystem.IsAndroidVersionAtLeast(33))
                Show("คัดลอกแล้ว");
#endif
        }
    }
}
