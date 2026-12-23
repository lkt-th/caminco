using Android.Content;
using AndroidX.Core.Content;
using Uri = Android.Net.Uri;

namespace Caminco.Platforms.Android
{
    /// <summary>ไฟล์ที่แอพอื่นแชร์มาให้สแกน: <see cref="ShareTargetActivity"/> → <see cref="MainActivity"/> → หน้าแรก</summary>
    public static class SharedFile
    {
        private const string ExtraShared = "th.co.inisis.caminco.SHARED_FILE";

        private static Uri? pending;

        /// <summary>หน้าแรกที่ใช้งานอยู่ — ถูกเรียกเมื่อมีไฟล์ใหม่ระหว่างที่แอพเปิดอยู่แล้ว</summary>
        public static Action? Received { get; set; }

        public static bool HasPending => pending != null;

        /// <summary>Uri ของไฟล์จาก Intent SEND / VIEW — รับเฉพาะ content:// (file:// อาจชี้ไปไฟล์ภายในของแอพนี้เอง)</summary>
        public static Uri? GetUri(Intent? intent)
        {
            if (intent == null)
                return null;
            var uri = intent.Action == Intent.ActionSend
                ? IntentCompat.GetParcelableExtra(intent, Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Uri))) as Uri
                : intent.Data;
            return uri?.Scheme == ContentResolver.SchemeContent ? uri : null;
        }

        public static Intent CreateForwardIntent(Context context, Uri uri)
        {
            // หน้าตาเหมือน Intent จาก launcher: ถ้าเป็นตัวเปิด task กดไอคอนแอพภายหลังจะได้กลับมาหน้าเดิม ไม่เปิดซ้อน
            // Uri จึงอยู่ใน ClipData (ไม่ใช้ตอนเทียบ Intent) ซึ่งส่งต่อสิทธิ์อ่านไฟล์ได้ด้วย
            var intent = new Intent(Intent.ActionMain);
            intent.AddCategory(Intent.CategoryLauncher);
            intent.SetClass(context, typeof(MainActivity));
            intent.PutExtra(ExtraShared, true);
            intent.ClipData = ClipData.NewRawUri("", uri);
            intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop | ActivityFlags.GrantReadUriPermission);
            return intent;
        }

        /// <summary>เก็บไฟล์จาก Intent ที่ MainActivity ได้รับไว้รอหน้าแรก — false = ไม่ใช่ Intent ที่แชร์ไฟล์มา</summary>
        public static bool TryReceive(Intent? intent)
        {
            // เปิดจากรายการแอพล่าสุด ระบบส่ง Intent เดิมมาซ้ำ — ไม่สแกนไฟล์เดิมอีกรอบ
            if (intent == null || intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory) || !intent.GetBooleanExtra(ExtraShared, false))
                return false;
            var uri = intent.ClipData is { ItemCount: > 0 } clip ? clip.GetItemAt(0)?.Uri : null;
            if (uri?.Scheme != ContentResolver.SchemeContent)
                return false;
            pending = uri;
            return true;
        }

        /// <summary>คัดลอกไฟล์ที่รออยู่มาไว้ใน cache ของแอพ (ผู้เรียกลบเมื่อใช้เสร็จ)</summary>
        public static async Task<(string Path, bool IsPdf)> CopyPendingAsync()
        {
            var uri = pending ?? throw new InvalidOperationException("ไม่มีไฟล์ที่แชร์มา");
            pending = null;

            var path = Path.Combine(FileSystem.CacheDirectory, $"shared_{Guid.NewGuid():N}");
            try
            {
                return await Task.Run(async () =>
                {
                    // ไฟล์บน cloud ถูกดาวน์โหลดตอนเปิดอ่าน — อาจใช้เวลานาน
                    using (var input = Platform.AppContext.ContentResolver!.OpenInputStream(uri) ?? throw new IOException("เปิดไฟล์ไม่ได้"))
                    using (var output = File.Create(path))
                        await input.CopyToAsync(output);
                    return (path, IsPdf(path));
                });
            }
            catch (Exception ex)
            {
                File.Delete(path);
                throw new InvalidOperationException($"เปิดไฟล์ที่แชร์มาไม่ได้\n{ex.Message}", ex);
            }
        }

        /// <summary>ดูจากเนื้อไฟล์ เพราะแอพที่แชร์อาจระบุชนิดไฟล์ผิด — "%PDF-" อยู่ภายใน 1024 byte แรก</summary>
        private static bool IsPdf(string path)
        {
            using var file = File.OpenRead(path);
            var header = new byte[1024];
            var length = file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            return header.AsSpan(0, length).IndexOf("%PDF-"u8) >= 0;
        }
    }
}
