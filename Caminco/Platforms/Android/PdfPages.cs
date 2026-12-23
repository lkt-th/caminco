using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
using Android.OS.Ext;

// ตัวตรวจดูแค่ API level (35) แต่ class เหล่านี้มากับ SDK extension 13 บน Android 12+ ด้วย — ตรวจตอนรันที่ SupportsPassword
#pragma warning disable CA1416

namespace Caminco.Platforms.Android
{
    /// <summary>
    /// ไฟล์ PDF ที่เปิดไว้วาดเป็นภาพ — ไฟล์ทั่วไปใช้ <see cref="PdfRenderer"/>
    /// ไฟล์ที่ตั้งรหัสผ่านใช้ PdfRendererPreV ซึ่งรับรหัสผ่านได้ (Android 12+ ที่อัปเดตระบบ Google Play แล้ว)
    /// </summary>
    internal sealed class PdfPages : IDisposable
    {
        /// <summary>SDK extension ของ Android 12 (S) รุ่นแรกที่มี PdfRendererPreV</summary>
        private const int PasswordExtension = 13;

        private readonly PdfRenderer? standard;
        private readonly PdfRendererPreV? withPassword;

        private PdfPages(PdfRenderer renderer) => standard = renderer;

        private PdfPages(PdfRendererPreV renderer) => withPassword = renderer;

        public int Count => standard?.PageCount ?? withPassword!.PageCount;

        private static bool SupportsPassword => OperatingSystem.IsAndroidVersionAtLeast(31)
            && SdkExtensions.GetExtensionVersion((int)BuildVersionCodes.S) >= PasswordExtension;

        /// <param name="askPassword">ไฟล์ตั้งรหัสผ่านไว้: รับ true เมื่อรหัสที่ป้อนก่อนหน้าผิด คืนรหัสผ่าน — null = ยกเลิก</param>
        public static async Task<PdfPages> OpenAsync(string path, Func<bool, Task<string?>> askPassword)
        {
            try
            {
                return new PdfPages(Open(path, d => new PdfRenderer(d)));
            }
            catch (Java.Lang.SecurityException ex)
            {
                if (!SupportsPassword)
                    throw new InvalidOperationException("ไฟล์นี้ตั้งรหัสผ่านไว้ และ Android ในเครื่องนี้ไม่รองรับการป้อนรหัส — ปลดรหัสผ่านก่อนแล้วลองอีกครั้ง", ex);
            }

            for (var wrong = false; ; wrong = true)
            {
                var password = await askPassword(wrong) ?? throw new System.OperationCanceledException();
                if (password.Length == 0)
                    continue;
                try
                {
                    using var builder = new LoadParams.Builder();
                    using var load = builder.SetPassword(password)!.Build()!;
                    return new PdfPages(Open(path, d => new PdfRendererPreV(d, load)));
                }
                catch (Java.Lang.SecurityException)
                {
                    // รหัสผิด — ถามใหม่
                }
            }
        }

        /// <summary>เปิดไฟล์ใหม่ทุกครั้ง: ตัวอ่าน PDF ปิด descriptor เองเมื่อเลิกใช้</summary>
        private static T Open<T>(string path, Func<ParcelFileDescriptor, T> create)
        {
            using var file = new Java.IO.File(path);
            var descriptor = ParcelFileDescriptor.Open(file, ParcelFileMode.ReadOnly)!;
            try
            {
                return create(descriptor);
            }
            catch (Exception ex)
            {
                descriptor.Close();
                if (ex is Java.IO.IOException)
                    throw new InvalidOperationException("ไฟล์เสียหรือไม่ใช่ PDF", ex);
                throw;
            }
        }

        /// <param name="draw">รับขนาดหน้า (point) และฟังก์ชันวาดหน้านั้นลง bitmap</param>
        public T WithPage<T>(int index, Func<int, int, Action<Bitmap, Matrix>, T> draw)
        {
            if (standard != null)
            {
                using var page = standard.OpenPage(index)!;
                try
                {
                    return draw(page.Width, page.Height, (bitmap, matrix) => page.Render(bitmap, null, matrix, PdfRenderMode.ForDisplay));
                }
                finally
                {
                    page.Close();
                }
            }

            using var protectedPage = withPassword!.OpenPage(index)!;
            try
            {
                using var builder = new RenderParams.Builder((int)RenderParamsRenderMode.ForDisplay);
                using var render = builder.Build()!;
                return draw(protectedPage.Width, protectedPage.Height, (bitmap, matrix) => protectedPage.Render(bitmap, null, matrix, render));
            }
            finally
            {
                protectedPage.Close();
            }
        }

        public void Dispose()
        {
            standard?.Close();
            standard?.Dispose();
            withPassword?.Close();
            withPassword?.Dispose();
        }
    }
}
