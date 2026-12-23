using Android.Content;

namespace Caminco.Platforms.Android
{
    public static class PdfViewer
    {
        /// <summary>เปิด PDF ในประวัติด้วยแอพอื่น — ตัดแอพนี้ออกจากตัวเลือก เพราะแอพนี้รับ PDF ไปสแกน ไม่ได้แสดงไฟล์</summary>
        public static void Open(string path)
        {
            var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("ไม่มีหน้าจอที่เปิดอยู่");
            using var file = new Java.IO.File(path);
            var view = new Intent(Intent.ActionView);
            view.SetDataAndType(AndroidX.Core.Content.FileProvider.GetUriForFile(activity, PhotoIntentContract.Authority(activity), file), "application/pdf");
            view.AddFlags(ActivityFlags.GrantReadUriPermission);

            var chooser = Intent.CreateChooser(view, "เปิด PDF")!;
            chooser.PutExtra(Intent.ExtraExcludeComponents,
                new global::Android.OS.IParcelable[] { new ComponentName(activity, Java.Lang.Class.FromType(typeof(ShareTargetActivity))) });
            activity.StartActivity(chooser);
        }
    }
}
