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
