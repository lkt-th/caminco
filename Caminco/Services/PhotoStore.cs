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

        /// <summary>ด้านยาวของภาพตัวอย่างในหน้าตรวจ/แก้ไขรูป</summary>
        private const int EditPreviewSize = 1600;

        /// <summary>ด้านยาวของรูปย่อในโหมดถ่ายหลายรูป</summary>
        private const int ThumbnailSize = 360;

        /// <summary>
        /// บันทึกทีละรูป — ถ่ายหลายรูปติดกันเร็ว ๆ จะไม่ถอดภาพ 12MP (~50MB ต่อภาพ ×2 ตอนหมุน) พร้อมกันหลายภาพจน RAM ไม่พอ
        /// </summary>
        private static readonly SemaphoreSlim SaveGate = new(1, 1);

        /// <summary>หมุนให้ตั้งตรง ย่อขนาด แล้วเขียนเป็นไฟล์ JPEG (ทำงานบน thread แยก)</summary>
        public static Task<PhotoResult> SaveAsync(CapturedPhoto photo, PhotoRequest request) => StartSave(photo, request).Save;

        /// <summary>
        /// เริ่มบันทึกรูป (หมุน/ย่อ/เขียน JPEG ~1 วินาทีสำหรับ 12MP) บน thread แยก — คืน path ทันที
        /// หน้าถ่ายรูปแสดงภาพตัวอย่างจาก <see cref="SeedEditPreviewAsync"/> ไปก่อนระหว่างที่ไฟล์ยังเขียนไม่เสร็จ
        /// <paramref name="startAfter"/> = เริ่มงานหนักหลังงานนี้เสร็จ (ไม่แย่ง CPU กับการทำภาพตัวอย่างที่ผู้ใช้รอดูอยู่)
        /// </summary>
        public static (string Path, Task<PhotoResult> Save) StartSave(CapturedPhoto photo, PhotoRequest request, Task? startAfter = null)
        {
            CleanupTemp();
            var directory = request.SaveHistory ? HistoryDirectory : TempDirectory;
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"IMG_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg");
            var quality = Math.Clamp(request.Quality, 1, 100);
            var maxSize = Math.Max(0, request.MaxSize);

            var save = Task.Run(async () =>
            {
                if (startAfter != null)
                {
                    try
                    {
                        await startAfter.ConfigureAwait(false);
                    }
                    catch
                    {
                        // งานที่รออยู่ล้มเหลว (เช่นทำภาพตัวอย่างไม่ได้) ก็ยังต้องบันทึกรูป
                    }
                }
                await SaveGate.WaitAsync().ConfigureAwait(false);
                try
                {
#if ANDROID
                    var (width, height) = Platforms.Android.PhotoProcessor.Process(photo.Jpeg, photo.RotationDegrees, maxSize, quality, path);
                    return new PhotoResult(path, width, height);
#else
                    File.WriteAllBytes(path, photo.Jpeg);
                    return new PhotoResult(path, 0, 0);
#endif
                }
                finally
                {
                    SaveGate.Release();
                }
            });
            return (path, save);
        }

        /// <summary>
        /// เตรียมภาพตัวอย่างของรูปที่จะบันทึกที่ <paramref name="path"/> จาก JPEG ในหน่วยความจำ (ไม่ต้องรอไฟล์)
        /// — ถอดแบบย่อ ~100ms แทนการรอบันทึกภาพเต็ม
        /// </summary>
        public static Task SeedEditPreviewAsync(CapturedPhoto photo, string path) => Task.Run(() =>
        {
#if ANDROID
            Platforms.Android.PhotoProcessor.SeedPreview(photo.Jpeg, photo.RotationDegrees, path, EditPreviewSize);
#endif
        });

        /// <summary>รูปย่อตั้งตรง (ไม่มีฟิลเตอร์) จาก JPEG ในหน่วยความจำ สำหรับโหมดถ่ายหลายรูป — คืน path ไฟล์ชั่วคราว</summary>
        public static Task<string> CreateThumbnailAsync(CapturedPhoto photo)
        {
            Directory.CreateDirectory(TempDirectory);
            var path = Path.Combine(TempDirectory, $"thumb_{Guid.NewGuid():N}.jpg");
            return Task.Run(() =>
            {
#if ANDROID
                Platforms.Android.PhotoProcessor.Process(photo.Jpeg, photo.RotationDegrees, ThumbnailSize, 80, path);
#else
                File.WriteAllBytes(path, photo.Jpeg);
#endif
                return path;
            });
        }

        /// <summary>รูปย่อตามการแก้ไข (หมุน/ครอบตัด/ฟิลเตอร์) จากรูปย่อตั้งตรง <paramref name="basePath"/> — คืน path ไฟล์ชั่วคราวใหม่</summary>
        public static Task<string> RenderThumbnailAsync(string basePath, int rotation, Microsoft.Maui.Graphics.RectF? crop, PhotoFilter filter)
        {
            var path = Path.Combine(TempDirectory, $"thumb_{Guid.NewGuid():N}.jpg");
            return Task.Run(() =>
            {
#if ANDROID
                var androidCrop = crop is { } c ? new Android.Graphics.RectF(c.Left, c.Top, c.Right, c.Bottom) : null;
                Platforms.Android.PhotoProcessor.Edit(basePath, rotation, androidCrop, 80, path, filter);
#else
                File.Copy(basePath, path, true);
#endif
                return path;
            });
        }

        /// <summary>มีภาพตัวอย่างของ <paramref name="path"/> ในหน่วยความจำแล้ว (สร้างภาพตัวอย่างได้โดยไม่ต้องอ่านไฟล์)</summary>
        public static bool HasEditPreview(string path)
        {
#if ANDROID
            return Platforms.Android.PhotoProcessor.HasPreview(path, EditPreviewSize);
#else
            return false;
#endif
        }

        /// <summary>ภาพตัวอย่างสำหรับหน้าแก้ไข (หมุน + ฟิลเตอร์ ย่อให้พอดีจอ) — คืน path และขนาด</summary>
        public static Task<PhotoResult> CreateEditPreviewAsync(string sourcePath, int rotation, PhotoFilter filter)
        {
            Directory.CreateDirectory(TempDirectory);
            var path = Path.Combine(TempDirectory, $"preview_{Guid.NewGuid():N}.jpg");
            return Task.Run(() =>
            {
#if ANDROID
                var (w, h) = Platforms.Android.PhotoProcessor.EditPreview(sourcePath, rotation, filter, EditPreviewSize, quality: 85, path);
                return new PhotoResult(path, w, h);
#else
                File.Copy(sourcePath, path, true);
                return new PhotoResult(path, 0, 0);
#endif
            });
        }

        /// <summary>
        /// คืนหน่วยความจำของภาพตัวอย่างของรูป <paramref name="path"/> (ทำบน thread แยก — อาจรอภาพตัวอย่างที่กำลังสร้างอยู่)
        /// ไม่ล้างถ้าภาพในหน่วยความจำเป็นของรูปอื่นแล้ว (ถ่ายใหม่เร็วกว่าที่งานนี้ได้ทำ)
        /// </summary>
        public static void ReleaseEditPreview(string? path)
        {
#if ANDROID
            if (path != null)
                Task.Run(() => Platforms.Android.PhotoProcessor.ReleasePreviewCache(path));
#endif
        }

        /// <summary>
        /// ใช้การแก้ไขกับรูปต้นฉบับ (หมุน + ครอบตัด + ฟิลเตอร์) เขียนเป็นไฟล์ใหม่ในโฟลเดอร์เดียวกัน แล้วลบไฟล์เดิม
        /// <paramref name="crop"/> = สัดส่วน 0..1 ของรูปที่หมุนแล้ว (null = ไม่ครอบตัด)
        /// <paramref name="stamp"/> = ต่อแถบ header/footer ในขั้นเดียวกัน (ถอด/บีบอัด JPEG ครั้งเดียว) — ไฟล์เดิมลบหลังเขียนไฟล์ใหม่สำเร็จเท่านั้น
        /// </summary>
        public static Task<PhotoResult> ApplyEditAsync(PhotoResult source, int rotation, Microsoft.Maui.Graphics.RectF? crop, PhotoFilter filter, int quality, PhotoStamp? stamp = null)
        {
            var directory = Path.GetDirectoryName(source.FilePath)!;
            var path = Path.Combine(directory, $"IMG_{DateTime.Now:yyyyMMdd_HHmmss_fff}_edit.jpg");
            return Task.Run(async () =>
            {
                // ทีละรูป ร่วมกับการบันทึก — ไม่ถอดภาพเต็มหลายภาพพร้อมกัน
                await SaveGate.WaitAsync().ConfigureAwait(false);
                try
                {
#if ANDROID
                    var androidCrop = crop is { } c ? new Android.Graphics.RectF(c.Left, c.Top, c.Right, c.Bottom) : null;
                    var (w, h) = Platforms.Android.PhotoProcessor.Edit(source.FilePath, rotation, androidCrop, Math.Clamp(quality, 1, 100), path, filter, stamp, source.TakenAt);
#else
                    File.Copy(source.FilePath, path, true);
                    var (w, h) = (source.Width, source.Height);
#endif
                    Delete(source.FilePath);
                    return source with { FilePath = path, Width = w, Height = h, Filter = filter };
                }
                finally
                {
                    SaveGate.Release();
                }
            });
        }

        /// <summary>
        /// ตั้งเวลาของรูปใหม่ (ผู้ใช้เรียงลำดับรูปในชุด): ชื่อไฟล์ EXIF และวันที่แก้ไขไฟล์ — ภาพไม่ถูกบีบอัดซ้ำ
        /// </summary>
        /// <param name="reserved">path ที่ห้ามใช้ แม้ไม่มีไฟล์อยู่แล้ว</param>
        public static Task<PhotoResult> RetimeAsync(PhotoResult photo, DateTime time, IReadOnlySet<string> reserved) => Task.Run(() =>
        {
            var directory = Path.GetDirectoryName(photo.FilePath)!;
            string path;
            while (File.Exists(path = Path.Combine(directory, $"IMG_{time:yyyyMMdd_HHmmss_fff}.jpg")) || reserved.Contains(path))
                time = time.AddMilliseconds(1);
#if ANDROID
            Platforms.Android.PhotoProcessor.SetDateTaken(photo.FilePath, time);
#endif
            File.SetLastWriteTime(photo.FilePath, time);
            File.Move(photo.FilePath, path);
            return photo with { FilePath = path, TakenAt = time };
        });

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

        /// <summary>ขนาดรูปตามที่แสดงจริง (หมุนตาม EXIF แล้ว) — อ่านแค่ส่วนหัวไฟล์ (ไม่กี่ ms) — (0, 0) ถ้าอ่านไม่ได้</summary>
        public static (int Width, int Height) GetDisplaySize(string path)
        {
#if ANDROID
            try
            {
                return Platforms.Android.PhotoProcessor.DisplaySize(path);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"read photo size failed: {ex}");
            }
#endif
            return (0, 0);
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

        /// <summary>
        /// สร้าง PDF จากรูป (หน้าละรูป ตามลำดับ) แล้วลบไฟล์รูป — หน้ากระดาษ A4 ดู <see cref="PdfWriter"/>
        /// <paramref name="saveHistory"/> = เก็บในโฟลเดอร์ประวัติ พร้อมรูปย่อหน้าแรก / false = ไฟล์ชั่วคราวใน cache
        /// </summary>
        /// <param name="keepPhotos">true = ไม่ลบไฟล์รูปหลังใส่ PDF (รูปจากประวัติ — ยังอยู่ในประวัติต่อ)</param>
        public static Task<PdfResult> CreatePdfAsync(IReadOnlyList<PhotoResult> photos, bool saveHistory, PdfOptions options, bool keepPhotos = false) => Task.Run(() =>
        {
            var quality = options.Quality;
            if (photos.Count == 0)
                throw new ArgumentException("ไม่มีรูปสำหรับสร้าง PDF", nameof(photos));
            var directory = saveHistory ? HistoryDirectory : TempDirectory;
            Directory.CreateDirectory(directory);

            var stamp = DateTime.Now;
            var name = SafeFileName(options.FileName) ?? $"Caminco_{stamp:yyyyMMdd_HHmmss}";
            var path = Path.Combine(directory, name + ".pdf");
            for (var n = 2; File.Exists(path); n++)
                path = Path.Combine(directory, $"{name}_{n}.pdf");

            // ย่อทีละรูป (ไม่ถอดหลายรูปพร้อมกัน) เป็นไฟล์ชั่วคราว — ลบทิ้งหลังเขียน PDF
            var (maxSize, jpegQuality) = quality.Parameters();
            var shrunk = new List<string>();
            try
            {
                var pages = new List<PdfWriter.Page>();
                foreach (var photo in photos)
                {
#if ANDROID
                    if (maxSize > 0)
                    {
                        Directory.CreateDirectory(TempDirectory);
                        var small = Path.Combine(TempDirectory, $"pdf_{Guid.NewGuid():N}.jpg");
                        if (Platforms.Android.PhotoProcessor.ShrinkForPdf(photo.FilePath, small, maxSize, jpegQuality))
                        {
                            shrunk.Add(small);
                            pages.Add(new PdfWriter.Page(small, 0)); // หมุนให้ตั้งตรงแล้ว
                            continue;
                        }
                    }
                    pages.Add(new PdfWriter.Page(photo.FilePath, Platforms.Android.PhotoProcessor.ExifRotation(photo.FilePath)));
#else
                    pages.Add(new PdfWriter.Page(photo.FilePath, 0));
#endif
                }
                PdfWriter.Write(pages, path, options.PageSize);
            }
            finally
            {
                foreach (var file in shrunk)
                    Delete(file);
            }

            string? thumb = null;
            if (saveHistory)
            {
                try
                {
                    thumb = Path.ChangeExtension(path, ".jpg");
#if ANDROID
                    Platforms.Android.PhotoProcessor.SaveThumbnail(photos[0].FilePath, thumb, 720);
#else
                    File.Copy(photos[0].FilePath, thumb, true);
#endif
                }
                catch (Exception ex)
                {
                    // ไม่มีรูปย่อ = แสดงไอคอนแทน ไม่ต้องล้มทั้ง PDF
                    System.Diagnostics.Debug.WriteLine($"pdf thumbnail failed: {ex}");
                    Delete(thumb);
                    thumb = null;
                }
            }

            // ฝังใน PDF แล้ว ไม่ต้องเก็บรูปแยก
            if (!keepPhotos)
            {
                foreach (var photo in photos)
                    Delete(photo.FilePath);
            }
            return new PdfResult(path, photos.Count, thumb) { CreatedAt = stamp };
        });

        /// <summary>ชื่อไฟล์ที่ใช้ได้ (ตัดอักขระต้องห้ามและ .pdf ท้ายชื่อ) — ว่าง = null</summary>
        public static string? SafeFileName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;
            var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
            var clean = new string(name.Trim().Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray());
            if (clean.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                clean = clean[..^4];
            clean = clean.Trim().TrimEnd('.');
            if (clean.Length > 100)
                clean = clean[..100];
            return clean.Length == 0 ? null : clean;
        }

        /// <summary>บันทึก PDF ลงโฟลเดอร์ Download/Caminco ของเครื่อง</summary>
        public static Task SaveToDownloadsAsync(string path)
        {
#if ANDROID
            return Platforms.Android.PhotoProcessor.SaveToDownloadsAsync(path);
#else
            return Task.CompletedTask;
#endif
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
