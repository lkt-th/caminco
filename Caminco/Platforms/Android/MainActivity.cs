using Android.App;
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
            base.OnCreate(savedInstanceState);
            StatusBarStyle.ApplyLightIcons(this);
        }
    }
}
