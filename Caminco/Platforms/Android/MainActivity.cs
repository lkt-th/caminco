using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace Caminco.Platforms.Android
{
    /// <summary>หน้าแรกของแอพ (เปิดจาก launcher) — การเรียกจากแอพอื่นดู <see cref="ScanIntentActivity"/> / <see cref="PhotoIntentActivity"/></summary>
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
        ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            // ก่อน base.OnCreate — หน้าแรกที่ถูกสร้างระหว่างนั้นจะหยิบไฟล์ไปอ่านเอง (สร้างใหม่หลังระบบปิดแอพ = อ่านไปแล้ว)
            if (savedInstanceState == null)
                SharedFile.TryReceive(Intent);
            base.OnCreate(savedInstanceState);
            StatusBarStyle.ApplyLightIcons(this);
        }

        protected override void OnResume()
        {
            base.OnResume();
            _ = PlayAppUpdate.CheckAsync(this);
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (requestCode == PlayAppUpdate.RequestCode)
                PlayAppUpdate.OnFlowResult(resultCode);
        }

        protected override void OnDestroy()
        {
            PlayAppUpdate.ReleaseListener();
            base.OnDestroy();
        }

        /// <summary>แชร์ไฟล์มาระหว่างที่แอพเปิดอยู่แล้ว</summary>
        protected override void OnNewIntent(Intent? intent)
        {
            base.OnNewIntent(intent);
            if (SharedFile.TryReceive(intent))
                SharedFile.Received?.Invoke();
        }
    }
}
