using Android.App;
using AndroidX.Core.View;

namespace Caminco.Platforms.Android
{
    /// <summary>ไอคอนบนแถบสถานะ (เวลา, แบต, สัญญาณ) เป็นสีขาว ให้อ่านง่ายบนพื้นสีฟ้า #17A2B8</summary>
    internal static class StatusBarStyle
    {
        /// <summary>เรียกหลัง base.OnCreate — ธีมสว่าง (UserAppTheme = Light) ตั้งไอคอนเป็นสีเข้มไว้ก่อน</summary>
        public static void ApplyLightIcons(Activity activity)
        {
            var window = activity.Window;
            if (window == null)
                return;
            WindowCompat.GetInsetsController(window, window.DecorView).AppearanceLightStatusBars = false;
        }
    }
}
