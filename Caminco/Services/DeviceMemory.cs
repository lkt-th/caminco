namespace Caminco.Services
{
    /// <summary>ข้อมูลหน่วยความจำของเครื่อง (ค่าคงที่ตลอดอายุแอป อ่านครั้งเดียว) — นำมาจากแอพ SDA</summary>
    public static class DeviceMemory
    {
        private static readonly Lazy<bool> isLow = new(ReadIsLow);

        /// <summary>
        /// เครื่อง RAM ต่ำกว่า 6GB (เครื่อง 6GB รายงานได้ราว 5.5GB จึงตัดที่ 5GB) หรือระบบจัดเป็นเครื่อง low-RAM
        /// อ่านไม่ได้ = false
        /// </summary>
        public static bool IsLow => isLow.Value;

        /// <summary>
        /// พิกเซลสูงสุดที่ถ่ายในโหมดความละเอียด "อัตโนมัติ" — ~12MP บนเครื่อง RAM น้อย, ~50MP บนเครื่องอื่น
        /// กล้องเซ็นเซอร์ใหญ่ (100–200MP) ถ่ายเต็มเซ็นเซอร์ได้ JPEG หลายสิบ MB และถอดภาพได้ ~800MB ต่อรูป
        /// ทั้งที่รูปถูกย่อเหลือด้านยาว 4000px อยู่แล้ว
        /// </summary>
        public static long AutoCapturePixels => IsLow ? 12_500_000 : 50_000_000;

        /// <summary>
        /// หน่วยความจำ (ไบต์) ที่ยอมให้ bitmap ของการประมวลผลรูปหนึ่งครั้งใช้ — ไม่เกินครึ่งของ RAM ที่ว่างตอนนี้
        /// และไม่เกิน 1/4 ของ RAM ทั้งเครื่อง (bitmap อยู่ใน native heap ตั้งแต่ Android 8 จำกัดด้วย RAM จริง ไม่ใช่ Java heap)
        /// ไม่ต่ำกว่า 64MB; อ่านไม่ได้ = 256MB
        /// </summary>
        public static long ProcessingBudgetBytes()
        {
#if ANDROID
            try
            {
                var context = Android.App.Application.Context;
                if (context.GetSystemService(Android.Content.Context.ActivityService) is Android.App.ActivityManager manager)
                {
                    var info = new Android.App.ActivityManager.MemoryInfo();
                    manager.GetMemoryInfo(info);
                    return Math.Max(Math.Min(info.AvailMem / 2, info.TotalMem / 4), 64L << 20);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"read available memory failed: {ex}");
            }
#endif
            return 256L << 20;
        }

        private static bool ReadIsLow()
        {
#if ANDROID
            try
            {
                var context = Android.App.Application.Context;
                if (context.GetSystemService(Android.Content.Context.ActivityService) is not Android.App.ActivityManager manager)
                    return false;

                var info = new Android.App.ActivityManager.MemoryInfo();
                manager.GetMemoryInfo(info);
                return manager.IsLowRamDevice || info.TotalMem < 5L * 1024 * 1024 * 1024;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"read device memory failed: {ex}");
                return false;
            }
#else
            return false;
#endif
        }
    }
}
