using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Caminco.Services;

namespace Caminco.Platforms.Android
{
    /// <summary>
    /// Activity สำหรับแอพอื่นเรียกสแกนผ่าน Intent — แยกจาก MainActivity เพื่อให้เปิดใน task ของแอพที่เรียก
    /// แล้วส่งผลกลับด้วย setResult + finish ได้ถูกต้อง (หน้าแรกของแอพนี้ไม่ถูกเปิดขึ้นมา)
    /// App.CreateWindow เห็น activity นี้แล้วสร้าง Window ที่มีแต่ ScanPage
    /// </summary>
    [Activity(
        Name = "th.co.inisis.caminco.ScanIntentActivity",
        Label = "สแกน Barcode",
        Theme = "@style/Maui.SplashTheme",
        Exported = true,
        LaunchMode = LaunchMode.Multiple, // = standard: เปิดใน task ของแอพที่เรียก
        ExcludeFromRecents = true,
        ScreenOrientation = ScreenOrientation.Portrait,
        ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    [IntentFilter([ScanIntentContract.ActionScan, ScanIntentContract.ZXingActionScan], Categories = [Intent.CategoryDefault])]
    public class ScanIntentActivity : MauiAppCompatActivity
    {
        private bool completed;
        private bool saveHistory = true;

        /// <summary>ตัวเลือกจาก Intent — อ่านก่อน base.OnCreate เพราะ MAUI เรียก App.CreateWindow ระหว่างนั้น</summary>
        public ScanRequest Request { get; private set; } = new() { FromIntent = true };

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            // แอพที่เรียกด้วย startActivity เฉยๆ (ไม่ใช่ forResult) จะไม่มี CallingPackage — ยังสแกนได้ แต่ไม่ได้รับผล
            Request = ScanIntentContract.ParseRequest(Intent, CallingPackage);
            saveHistory = ScanIntentContract.ShouldSaveHistory(Intent);
            SetResult(Result.Canceled);

            base.OnCreate(savedInstanceState);
            StatusBarStyle.ApplyLightIcons(this);
        }

        /// <summary>ส่งผลกลับให้แอพที่เรียก แล้วปิด (null = ยกเลิก)</summary>
        public void Complete(ScanResult? result)
        {
            if (completed)
                return;
            completed = true;

            if (result == null)
            {
                SetResult(Result.Canceled);
            }
            else
            {
                if (saveHistory)
                    ScanHistory.Add(result, Request.CallerPackage ?? "Intent");
                SetResult(Result.Ok, ScanIntentContract.BuildResultIntent(result));
            }

            Finish();
        }
    }
}
