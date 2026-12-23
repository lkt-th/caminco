using Android.App;
using Android.Content;
using Android.OS;

namespace Caminco.Platforms.Android
{
    /// <summary>
    /// รับรูป / PDF จากเมนู "แชร์" (SEND) หรือ "เปิดด้วย" (VIEW) ของแอพอื่น — ไม่มีหน้าจอของตัวเอง
    /// ส่งต่อให้ <see cref="MainActivity"/> ใน task ของแอพนี้แล้วปิดทันที
    /// (ให้ MainActivity รับเอง จะเกิดหน้าแรกซ้อนอีกหน้าใน task ของแอพที่แชร์)
    /// </summary>
    [Activity(
        Name = "th.co.inisis.caminco.ShareTargetActivity",
        Label = "สแกน Barcode",
        Theme = "@android:style/Theme.NoDisplay",
        Exported = true,
        NoHistory = true,
        ExcludeFromRecents = true,
        TaskAffinity = "")]
    [IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeTypes = ["image/*", "application/pdf"])]
    [IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataScheme = "content", DataMimeTypes = ["image/*", "application/pdf"])]
    public class ShareTargetActivity : Activity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            try
            {
                if (SharedFile.GetUri(Intent) is { } uri)
                    StartActivity(SharedFile.CreateForwardIntent(this, uri));
                else
                    Services.Toast.Show("เปิดไฟล์ที่แชร์มาไม่ได้");
            }
            catch (Exception ex)
            {
                // เช่น แอพที่แชร์ไม่ได้ให้สิทธิ์อ่านไฟล์มา
                System.Diagnostics.Debug.WriteLine($"forward shared file failed: {ex}");
                Services.Toast.Show("เปิดไฟล์ที่แชร์มาไม่ได้");
            }
            Finish(); // Theme.NoDisplay ต้องปิดก่อน OnResume
        }
    }
}
