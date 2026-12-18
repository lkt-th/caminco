using Caminco.Controls;

namespace Caminco.Services
{
    /// <summary>บันทึกรูปจากกล้องเป็นไฟล์ JPEG (หมุน/ย่อ), ลบรูป และบันทึกลงคลังภาพของเครื่อง</summary>
    public static class PhotoStore
    {
        private const string Folder = "photos";

        /// <summary>โฟลเดอร์รูปที่เก็บในประวัติ (files/photos)</summary>
        public static string HistoryDirectory => Path.Combine(FileSystem.AppDataDirectory, Folder);

        /// <summary>โฟลเดอร์รูปชั่วคราว (cache/photos) — ระบบลบเองได้เมื่อพื้นที่เหลือน้อย</summary>
        public static string TempDirectory => Path.Combine(FileSystem.CacheDirectory, Folder);

        /// <summary>หมุนให้ตั้งตรง ย่อขนาด แล้วเขียนเป็นไฟล์ JPEG (ทำงานบน thread แยก)</summary>
        public static Task<PhotoResult> SaveAsync(CapturedPhoto photo, PhotoRequest request)
        {
            CleanupTemp();
            var directory = request.SaveHistory ? HistoryDirectory : TempDirectory;
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"IMG_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg");
            var quality = Math.Clamp(request.Quality, 1, 100);
            var maxSize = Math.Max(0, request.MaxSize);

            return Task.Run(() =>
            {
#if ANDROID
                var (width, height) = Platforms.Android.PhotoProcessor.Process(photo.Jpeg, photo.RotationDegrees, maxSize, quality, path);
                return new PhotoResult(path, width, height);
#else
                File.WriteAllBytes(path, photo.Jpeg);
                return new PhotoResult(path, 0, 0);
#endif
            });
        }

        /// <summary>ภาพตัวอย่างสำหรับหน้าแก้ไข (หมุนแล้ว ย่อให้พอดีจอ) — คืน path และขนาด</summary>
        public static Task<PhotoResult> CreateEditPreviewAsync(string sourcePath, int rotation)
        {
            Directory.CreateDirectory(TempDirectory);
            var path = Path.Combine(TempDirectory, $"preview_{Guid.NewGuid():N}.jpg");
            return Task.Run(() =>
            {
#if ANDROID
                var (w, h) = Platforms.Android.PhotoProcessor.Edit(sourcePath, rotation, null, 85, path, maxSize: 1600);
                return new PhotoResult(path, w, h);
#else
                File.Copy(sourcePath, path, true);
                return new PhotoResult(path, 0, 0);
#endif
            });
        }

        /// <summary>
        /// ใช้การแก้ไขกับรูปต้นฉบับ (หมุน + ครอบตัด) เขียนเป็นไฟล์ใหม่ในโฟลเดอร์เดียวกัน แล้วลบไฟล์เดิม
        /// <paramref name="crop"/> = สัดส่วน 0..1 ของรูปที่หมุนแล้ว (null = ไม่ครอบตัด)
        /// </summary>
        public static Task<PhotoResult> ApplyEditAsync(PhotoResult source, int rotation, Microsoft.Maui.Graphics.RectF? crop, int quality)
        {
            var directory = Path.GetDirectoryName(source.FilePath)!;
            var path = Path.Combine(directory, $"IMG_{DateTime.Now:yyyyMMdd_HHmmss_fff}_edit.jpg");
            return Task.Run(() =>
            {
#if ANDROID
                var androidCrop = crop is { } c ? new Android.Graphics.RectF(c.Left, c.Top, c.Right, c.Bottom) : null;
                var (w, h) = Platforms.Android.PhotoProcessor.Edit(source.FilePath, rotation, androidCrop, Math.Clamp(quality, 1, 100), path);
#else
                File.Copy(source.FilePath, path, true);
                var (w, h) = (source.Width, source.Height);
#endif
                Delete(source.FilePath);
                return source with { FilePath = path, Width = w, Height = h };
            });
        }

        /// <summary>
        /// ลบรูปชั่วคราวที่เก่ากว่า 1 วัน — รูปที่ส่งให้แอพอื่นแบบไม่เก็บประวัติลบทันทีไม่ได้
        /// (แอพที่เรียกอาจยังอ่านอยู่) จึงลบทีหลัง
        /// </summary>
        private static void CleanupTemp()
        {
            try
            {
                if (!Directory.Exists(TempDirectory))
                    return;
                foreach (var file in Directory.EnumerateFiles(TempDirectory))
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(1))
                        Delete(file);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"cleanup temp photos failed: {ex}");
            }
        }

        public static void Delete(string? path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"delete photo failed: {ex}");
            }
        }

        /// <summary>
        /// บันทึกลงคลังภาพถ้าเปิด "บันทึกลงคลังภาพอัตโนมัติ" ในตั้งค่า — ไม่โยน exception (รูปยังอยู่ในประวัติ บันทึกเองทีหลังได้)
        /// คืน null = ไม่ได้เปิดตัวเลือกนี้, true = บันทึกแล้ว, false = บันทึกไม่สำเร็จ
        /// </summary>
        public static async Task<bool?> AutoSaveToGalleryAsync(string path)
        {
            if (!AppSettings.AutoSaveToGallery)
                return null;
            try
            {
                await SaveToGalleryAsync(path);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"auto save to gallery failed: {ex}");
                return false;
            }
        }

        /// <summary>บันทึกลงคลังภาพของเครื่อง (Pictures/Caminco)</summary>
        public static Task SaveToGalleryAsync(string path)
        {
#if ANDROID
            return Platforms.Android.PhotoProcessor.SaveToGalleryAsync(path);
#else
            return Task.CompletedTask;
#endif
        }
    }
}
