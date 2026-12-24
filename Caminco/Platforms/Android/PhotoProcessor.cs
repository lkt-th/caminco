using Android.Content;
using Android.Graphics;
using Android.Media;
using Android.Provider;
using Caminco.Services;

namespace Caminco.Platforms.Android
{
    /// <summary>จัดการไฟล์รูปด้วย API ของ Android (Bitmap/ExifInterface/MediaStore)</summary>
    public static class PhotoProcessor
    {
        /// <summary>
        /// เขียน JPEG จากกล้องลง <paramref name="outPath"/> ให้ตั้งตรง
        ///  - maxSize > 0: ถอดภาพแบบย่อ (inSampleSize) → ย่อให้พอดี → หมุนพิกเซลจริง → บีบอัดใหม่
        ///  - maxSize = 0: เขียนภาพเดิมทั้งไฟล์ (ไม่ถอดภาพ ไม่กิน RAM) แล้วบอกการหมุนผ่าน EXIF orientation
        /// คืนขนาดของภาพที่ตั้งตรงแล้ว
        /// </summary>
        public static (int Width, int Height) Process(byte[] jpeg, int rotationDegrees, int maxSize, int quality, string outPath)
        {
            rotationDegrees = ((rotationDegrees % 360) + 360) % 360;

            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            BitmapFactory.DecodeByteArray(jpeg, 0, jpeg.Length, bounds);
            var swap = rotationDegrees is 90 or 270;

            if (maxSize <= 0)
            {
                File.WriteAllBytes(outPath, jpeg);
                if (rotationDegrees != 0)
                {
                    var exif = new ExifInterface(outPath);
                    exif.SetAttribute(ExifInterface.TagOrientation, rotationDegrees switch
                    {
                        90 => ((int)global::Android.Media.Orientation.Rotate90).ToString(),
                        180 => ((int)global::Android.Media.Orientation.Rotate180).ToString(),
                        270 => ((int)global::Android.Media.Orientation.Rotate270).ToString(),
                        _ => ((int)global::Android.Media.Orientation.Normal).ToString(),
                    });
                    exif.SaveAttributes();
                }
                return swap ? (bounds.OutHeight, bounds.OutWidth) : (bounds.OutWidth, bounds.OutHeight);
            }

            // ถอดภาพแบบย่อเป็นเท่าของ 2 ก่อน — ภาพ 50MP ไม่ต้องถอดเต็ม ๆ (~200MB)
            var longest = Math.Max(bounds.OutWidth, bounds.OutHeight);
            var sample = 1;
            while (longest / (sample * 2) >= maxSize)
                sample *= 2;
            // RAM ไม่พอสำหรับภาพที่ถอด + ภาพที่หมุน/ย่อแล้ว — ถอดเล็กลงอีก (รูปเล็กกว่า maxSize แต่ไม่เด้ง)
            sample = FitBudget((long)bounds.OutWidth * bounds.OutHeight, sample, rotationDegrees != 0 || longest / sample > maxSize ? 2 : 1);

            Bitmap decoded;
            try
            {
                decoded = BitmapFactory.DecodeByteArray(jpeg, 0, jpeg.Length, new BitmapFactory.Options { InSampleSize = sample })
                    ?? throw new InvalidOperationException("อ่านภาพจากกล้องไม่ได้ กรุณาถ่ายใหม่อีกครั้ง");
            }
            catch (Java.Lang.OutOfMemoryError)
            {
                throw new InvalidOperationException("หน่วยความจำไม่พอสำหรับบันทึกรูปนี้ ลองปิดแอพอื่นหรือลดความละเอียดในตั้งค่า");
            }
            using var _ = decoded;

            var scale = Math.Min(1f, maxSize / (float)Math.Max(decoded.Width, decoded.Height));
            using var matrix = new Matrix();
            if (scale < 1f)
                matrix.PostScale(scale, scale);
            if (rotationDegrees != 0)
                matrix.PostRotate(rotationDegrees);

            Bitmap output;
            try
            {
                output = matrix.IsIdentity
                    ? decoded
                    : Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, matrix, true)!;
            }
            catch (Java.Lang.OutOfMemoryError)
            {
                decoded.Recycle();
                throw new InvalidOperationException("หน่วยความจำไม่พอสำหรับบันทึกรูปนี้ ลองปิดแอพอื่นหรือลดความละเอียดในตั้งค่า");
            }
            try
            {
                using (var stream = File.Create(outPath))
                    output.Compress(Bitmap.CompressFormat.Jpeg!, quality, stream);
                return (output.Width, output.Height);
            }
            finally
            {
                if (!ReferenceEquals(output, decoded))
                {
                    output.Recycle();
                    output.Dispose();
                }
                decoded.Recycle();
            }
        }

        /// <summary>
        /// แก้ไขรูป: หมุนเพิ่ม <paramref name="rotationDegrees"/> (ทวีคูณของ 90) แล้วครอบตัดตาม <paramref name="crop"/>
        /// (สัดส่วน 0..1 ของรูปที่หมุนแล้ว — null = ไม่ครอบตัด) เขียนเป็น JPEG ใหม่ที่ <paramref name="outPath"/>
        /// ทำจากไฟล์ต้นฉบับทุกครั้ง (หมุนหลายรอบไม่ถูกบีบอัดซ้ำหลายรุ่น) — อ่าน EXIF orientation ของต้นฉบับด้วย (กรณี MAX_SIZE = 0)
        /// <paramref name="filter"/> ใช้หลังครอบตัด (ประมาณพื้นกระดาษจากส่วนที่เหลือเท่านั้น)
        /// <paramref name="stamp"/> ต่อแถบ header/footer เป็นขั้นสุดท้าย (<paramref name="takenAt"/> = วันเวลาที่ใส่ใน footer)
        /// </summary>
        public static (int Width, int Height) Edit(string srcPath, int rotationDegrees, global::Android.Graphics.RectF? crop, int quality, string outPath,
            PhotoFilter filter = PhotoFilter.None, PhotoStamp? stamp = null, DateTime takenAt = default)
        {
            var bitmaps = new List<Bitmap>();
            try
            {
                var total = ((ExifRotation(srcPath) + rotationDegrees) % 360 + 360) % 360;
                var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
                BitmapFactory.DecodeFile(srcPath, bounds);
                if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
                    throw new InvalidOperationException("อ่านรูปไม่ได้");

                // ถอดเฉพาะส่วนที่ครอบตัด (BitmapRegionDecoder) — ไม่ต้องถอดภาพเต็มทั้งที่จะตัดทิ้ง
                // ถ้ายังเกินงบ RAM (เช่นภาพ 200MP ~800MB) ถอดแบบย่อ: ได้รูปเล็กลงแทนที่จะเด้ง
                var region = SourceRegion(crop, total, bounds.OutWidth, bounds.OutHeight);
                // ภาพที่ถอด + ภาพหมุน/สำเนาสำหรับฟิลเตอร์ + ภาพที่ต่อแถบ header/footer
                var copies = (total != 0 || filter != PhotoFilter.None ? 2 : 1) + (stamp != null ? 1 : 0);
                var sample = FitBudget((long)region.Width() * region.Height(), 1, copies);

                var current = DecodeRegion(srcPath, region, sample, bounds.OutWidth, bounds.OutHeight);
                bitmaps.Add(current);

                if (total != 0)
                {
                    using var matrix = new Matrix();
                    matrix.PostRotate(total);
                    var rotated = Bitmap.CreateBitmap(current, 0, 0, current.Width, current.Height, matrix, true)!;
                    // คืนภาพก่อนหมุนทันที — ฟิลเตอร์ทำงานต่อโดยไม่มีภาพเต็มสองชุดค้าง
                    bitmaps.Remove(current);
                    Release([current]);
                    current = rotated;
                    bitmaps.Add(current);
                }

                if (filter != PhotoFilter.None)
                {
                    current = EnsureMutable(current, bitmaps);
                    ApplyDocumentFilter(current, filter);
                }

                if (stamp != null)
                {
                    var stamped = DrawStamp(current, stamp, takenAt);
                    bitmaps.Remove(current);
                    Release([current]);
                    current = stamped;
                    bitmaps.Add(current);
                }

                using (var stream = File.Create(outPath))
                    current.Compress(Bitmap.CompressFormat.Jpeg!, Math.Clamp(quality, 1, 100), stream);
                return (current.Width, current.Height);
            }
            catch (Java.Lang.OutOfMemoryError)
            {
                throw new InvalidOperationException("รูปใหญ่เกินกว่าจะแก้ไขบนเครื่องนี้ได้");
            }
            finally
            {
                Release(bitmaps);
            }
        }

        // ===== header / footer =====

        private static Typeface? stampTypeface;

        /// <summary>ฟอนต์ Prompt ของแอพ (อ่านภาษาไทยได้ชัด) — อ่านไม่ได้ใช้ฟอนต์ของระบบ</summary>
        private static Typeface StampTypeface()
        {
            if (stampTypeface != null)
                return stampTypeface;
            try
            {
                stampTypeface = Typeface.CreateFromAsset(global::Android.App.Application.Context.Assets, "Prompt-Regular.ttf");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"load stamp font failed: {ex.Message}");
            }
            return stampTypeface ??= Typeface.Default!;
        }

        /// <summary>
        /// ภาพใหม่ที่ต่อแถบสีขาวด้านบน (header) และด้านล่าง (footer) จาก <paramref name="image"/> — ไม่บังเนื้อรูป
        /// ตัวอักษรสูงราว 3% ของความกว้างรูป แถบละบรรทัดเดียว ยาวเกินความกว้างจะย่อตัวอักษรลงก่อน แล้วค่อยตัดท้ายเป็น "…"
        /// header อยู่กลาง / footer: มีทั้งข้อความและวันเวลา = ข้อความชิดซ้าย วันเวลาชิดขวา มีอย่างเดียว = อยู่กลาง
        /// </summary>
        private static Bitmap DrawStamp(Bitmap image, PhotoStamp stamp, DateTime takenAt)
        {
            var width = image.Width;
            var dateText = stamp.IncludeDateTime ? PhotoStamp.FormatDateTime(takenAt == default ? DateTime.Now : takenAt) : null;
            var hasHeader = stamp.Header != null;
            var hasFooter = stamp.Footer != null || dateText != null;

            var textSize = Math.Clamp(width * 0.03f, 14f, 200f);
            var barHeight = (int)Math.Ceiling(textSize * 2.2f);
            var padding = textSize;
            var top = hasHeader ? barHeight : 0;

            var output = Bitmap.CreateBitmap(width, image.Height + top + (hasFooter ? barHeight : 0), Bitmap.Config.Argb8888!)!;
            try
            {
                using var canvas = new Canvas(output);
                canvas.DrawColor(global::Android.Graphics.Color.White);
                canvas.DrawBitmap(image, 0, top, null);

                // เส้นบาง ๆ คั่นแถบกับรูป (รูปเอกสารพื้นขาวจะได้ไม่กลืนกับแถบ)
                using var line = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.Rgb(0xD0, 0xD0, 0xD0), StrokeWidth = Math.Max(1f, textSize / 16f) };
                using var paint = new global::Android.Text.TextPaint(PaintFlags.AntiAlias) { Color = global::Android.Graphics.Color.Rgb(0x20, 0x20, 0x20) };
                paint.SetTypeface(StampTypeface());

                if (hasHeader)
                {
                    canvas.DrawLine(0, top - line.StrokeWidth / 2, width, top - line.StrokeWidth / 2, line);
                    DrawStampText(canvas, paint, stamp.Header!, textSize, padding, width - padding, barHeight / 2f, global::Android.Graphics.Paint.Align.Center!);
                }

                if (hasFooter)
                {
                    var bottom = top + image.Height;
                    var centerY = bottom + barHeight / 2f;
                    canvas.DrawLine(0, bottom + line.StrokeWidth / 2, width, bottom + line.StrokeWidth / 2, line);
                    if (stamp.Footer != null && dateText != null)
                    {
                        // วันเวลาไม่ย่อ/ไม่ตัด — ข้อความ footer ใช้ที่เหลือ
                        var dateWidth = DrawStampText(canvas, paint, dateText, textSize, padding, width - padding, centerY, global::Android.Graphics.Paint.Align.Right!);
                        DrawStampText(canvas, paint, stamp.Footer, textSize, padding, width - padding * 2 - dateWidth, centerY, global::Android.Graphics.Paint.Align.Left!);
                    }
                    else
                    {
                        DrawStampText(canvas, paint, stamp.Footer ?? dateText!, textSize, padding, width - padding, centerY, global::Android.Graphics.Paint.Align.Center!);
                    }
                }
                return output;
            }
            catch
            {
                Release([output]);
                throw;
            }
        }

        /// <summary>วาดข้อความบรรทัดเดียวในช่วง <paramref name="left"/>..<paramref name="right"/> กึ่งกลางแนวตั้งที่ <paramref name="centerY"/> — คืนความกว้างที่วาดจริง</summary>
        private static float DrawStampText(Canvas canvas, global::Android.Text.TextPaint paint, string text, float textSize, float left, float right, float centerY, global::Android.Graphics.Paint.Align align)
        {
            var available = Math.Max(1f, right - left);
            paint.TextSize = textSize;
            var measured = paint.MeasureText(text);
            if (measured > available)
            {
                // ย่อได้ถึง 70% ก่อนตัดท้าย
                paint.TextSize = Math.Max(textSize * 0.7f, textSize * available / measured);
                text = global::Android.Text.TextUtils.Ellipsize(text, paint, available, global::Android.Text.TextUtils.TruncateAt.End!) ?? "";
                measured = paint.MeasureText(text);
            }
            paint.TextAlign = align;
            var x = align == global::Android.Graphics.Paint.Align.Left ? left : align == global::Android.Graphics.Paint.Align.Right ? right : (left + right) / 2f;
            var baseline = centerY - (paint.Descent() + paint.Ascent()) / 2f;
            canvas.DrawText(text, x, baseline, paint);
            return measured;
        }

        // ===== ภาพตัวอย่างในหน้าแก้ไข =====
        // เก็บภาพที่ถอด/ย่อแล้วของรูปที่กำลังแก้ไว้ในหน่วยความจำ (~8MB ที่ 1600px)
        // หมุน/เปลี่ยนฟิลเตอร์จึงไม่ต้องถอด JPEG จากไฟล์ใหม่ทุกครั้ง

        private static readonly object previewLock = new();
        private static string? previewSource;
        private static int previewMaxSize;
        private static Bitmap? previewBase;

        /// <summary>ภาพตัวอย่างของการแก้ไข (หมุน + ฟิลเตอร์ ย่อให้ด้านยาวไม่เกิน <paramref name="maxSize"/>) เขียนเป็น JPEG ที่ <paramref name="outPath"/></summary>
        public static (int Width, int Height) EditPreview(string srcPath, int rotationDegrees, PhotoFilter filter, int maxSize, int quality, string outPath)
        {
            lock (previewLock)
            {
                var bitmaps = new List<Bitmap>();
                try
                {
                    if (previewBase == null || previewSource != srcPath || previewMaxSize != maxSize)
                    {
                        ReleasePreviewCacheLocked();
                        previewBase = DecodeTransformed(srcPath, 0, maxSize);
                        previewSource = srcPath;
                        previewMaxSize = maxSize;
                    }

                    var current = previewBase;
                    rotationDegrees = ((rotationDegrees % 360) + 360) % 360;
                    if (rotationDegrees != 0)
                    {
                        using var matrix = new Matrix();
                        matrix.PostRotate(rotationDegrees);
                        current = Bitmap.CreateBitmap(current, 0, 0, current.Width, current.Height, matrix, true)!;
                        bitmaps.Add(current);
                    }
                    if (filter != PhotoFilter.None)
                    {
                        // ห้ามเขียนทับ previewBase
                        current = ReferenceEquals(current, previewBase) ? Copy(current, bitmaps) : EnsureMutable(current, bitmaps);
                        ApplyDocumentFilter(current, filter);
                    }

                    using (var stream = File.Create(outPath))
                        current.Compress(Bitmap.CompressFormat.Jpeg!, Math.Clamp(quality, 1, 100), stream);
                    return (current.Width, current.Height);
                }
                catch (Java.Lang.OutOfMemoryError)
                {
                    ReleasePreviewCacheLocked();
                    throw new InvalidOperationException("รูปใหญ่เกินกว่าจะแก้ไขบนเครื่องนี้ได้");
                }
                finally
                {
                    Release(bitmaps.Where(b => !ReferenceEquals(b, previewBase)));
                }
            }
        }

        /// <summary>
        /// ใส่ภาพตัวอย่างของรูปที่จะบันทึกที่ <paramref name="key"/> จาก JPEG ในหน่วยความจำ — ไม่ต้องรอเขียนไฟล์
        /// (ภาพตั้งตรงแล้ว เหมือนกับที่ถอดจากไฟล์ที่บันทึกเสร็จ)
        /// </summary>
        public static void SeedPreview(byte[] jpeg, int rotationDegrees, string key, int maxSize)
        {
            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            BitmapFactory.DecodeByteArray(jpeg, 0, jpeg.Length, bounds);
            var decoded = BitmapFactory.DecodeByteArray(jpeg, 0, jpeg.Length,
                new BitmapFactory.Options { InSampleSize = SampleSize(bounds, maxSize), InMutable = true })
                ?? throw new InvalidOperationException("อ่านภาพจากกล้องไม่ได้ กรุณาถ่ายใหม่อีกครั้ง");
            var bitmap = ScaleRotate(decoded, rotationDegrees, maxSize);
            lock (previewLock)
            {
                ReleasePreviewCacheLocked();
                previewBase = bitmap;
                previewSource = key;
                previewMaxSize = maxSize;
            }
        }

        public static bool HasPreview(string key, int maxSize)
        {
            lock (previewLock)
                return previewBase != null && previewSource == key && previewMaxSize == maxSize;
        }

        /// <summary>คืนหน่วยความจำของภาพตัวอย่างของรูป <paramref name="key"/> (เรียกเมื่อออกจากหน้าแก้ไข/ถ่ายใหม่)</summary>
        public static void ReleasePreviewCache(string key)
        {
            lock (previewLock)
                if (previewSource == key)
                    ReleasePreviewCacheLocked();
        }

        private static void ReleasePreviewCacheLocked()
        {
            if (previewBase != null)
                Release([previewBase]);
            previewBase = null;
            previewSource = null;
        }

        /// <summary>
        /// ถอดภาพจากไฟล์ (ย่อแบบ inSampleSize ถ้า <paramref name="maxSize"/> > 0) แล้วย่อ/หมุนตาม EXIF + <paramref name="rotationDegrees"/>
        /// คืน bitmap ใหม่ 1 ตัว (ตัวกลางถูก recycle แล้ว)
        /// </summary>
        private static Bitmap DecodeTransformed(string srcPath, int rotationDegrees, int maxSize)
        {
            var total = (ExifRotation(srcPath) + rotationDegrees) % 360;
            total = (total + 360) % 360;

            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            BitmapFactory.DecodeFile(srcPath, bounds);

            Bitmap? decoded;
            try
            {
                decoded = BitmapFactory.DecodeFile(srcPath, new BitmapFactory.Options { InSampleSize = SampleSize(bounds, maxSize), InMutable = true });
            }
            catch (Java.Lang.OutOfMemoryError)
            {
                throw new InvalidOperationException("รูปใหญ่เกินกว่าจะแก้ไขบนเครื่องนี้ได้");
            }
            if (decoded == null)
                throw new InvalidOperationException("อ่านรูปไม่ได้");
            return ScaleRotate(decoded, total, maxSize);
        }

        /// <summary>
        /// inSampleSize (เท่าของ 2, ไม่น้อยกว่า <paramref name="sample"/>) ที่ทำให้ภาพ <paramref name="pixels"/> พิกเซล
        /// จำนวน <paramref name="copies"/> ชุด (ARGB 4 ไบต์/พิกเซล) อยู่ในงบ RAM ของเครื่องตอนนี้
        /// </summary>
        private static int FitBudget(long pixels, int sample, int copies)
        {
            var budget = DeviceMemory.ProcessingBudgetBytes();
            while (sample < 64 && pixels / ((long)sample * sample) * 4 * copies > budget)
                sample *= 2;
            return sample;
        }

        /// <summary>
        /// ส่วนของไฟล์ต้นฉบับ (พิกเซล ก่อนหมุน) ที่ตรงกับ <paramref name="crop"/> — crop เป็นสัดส่วนของรูปที่หมุน <paramref name="total"/> องศาตามเข็มแล้ว
        /// </summary>
        private static global::Android.Graphics.Rect SourceRegion(global::Android.Graphics.RectF? crop, int total, int width, int height)
        {
            if (crop is not { } c)
                return new global::Android.Graphics.Rect(0, 0, width, height);
            // หมุนตามเข็ม 90°: จุด (x, y) ของต้นฉบับไปอยู่ที่ (1 - y, x) — ย้อนกลับเพื่อหาส่วนในต้นฉบับ
            var (l, t, r, b) = total switch
            {
                90 => (c.Top, 1 - c.Right, c.Bottom, 1 - c.Left),
                180 => (1 - c.Right, 1 - c.Bottom, 1 - c.Left, 1 - c.Top),
                270 => (1 - c.Bottom, c.Left, 1 - c.Top, c.Right),
                _ => (c.Left, c.Top, c.Right, c.Bottom),
            };
            var x0 = Math.Clamp((int)Math.Round(l * width), 0, width - 1);
            var y0 = Math.Clamp((int)Math.Round(t * height), 0, height - 1);
            var x1 = Math.Clamp((int)Math.Round(r * width), x0 + 1, width);
            var y1 = Math.Clamp((int)Math.Round(b * height), y0 + 1, height);
            return new global::Android.Graphics.Rect(x0, y0, x1, y1);
        }

        /// <summary>ถอดเฉพาะ <paramref name="region"/> ของไฟล์ (ทั้งภาพ = ถอดแบบปกติ)</summary>
        private static Bitmap DecodeRegion(string path, global::Android.Graphics.Rect region, int sample, int width, int height)
        {
            var options = new BitmapFactory.Options { InSampleSize = sample, InMutable = true, InPreferredConfig = Bitmap.Config.Argb8888 };
            if (region.Left == 0 && region.Top == 0 && region.Right == width && region.Bottom == height)
                return BitmapFactory.DecodeFile(path, options) ?? throw new InvalidOperationException("อ่านรูปไม่ได้");

            using var decoder = OperatingSystem.IsAndroidVersionAtLeast(31)
                ? BitmapRegionDecoder.NewInstance(path)
#pragma warning disable CA1422 // Android 10–11 มีแต่เวอร์ชันนี้
                : BitmapRegionDecoder.NewInstance(path, false);
#pragma warning restore CA1422
            if (decoder == null)
                throw new InvalidOperationException("อ่านรูปไม่ได้");
            try
            {
                return decoder.DecodeRegion(region, options) ?? throw new InvalidOperationException("อ่านรูปไม่ได้");
            }
            finally
            {
                decoder.Recycle();
            }
        }

        /// <summary>inSampleSize (เท่าของ 2) ที่ยังได้ด้านยาวไม่น้อยกว่า <paramref name="maxSize"/> — 0 = ไม่ย่อ</summary>
        private static int SampleSize(BitmapFactory.Options bounds, int maxSize)
        {
            var sample = 1;
            if (maxSize > 0)
            {
                var longest = Math.Max(bounds.OutWidth, bounds.OutHeight);
                while (longest / (sample * 2) >= maxSize)
                    sample *= 2;
            }
            return sample;
        }

        /// <summary>ย่อให้ด้านยาวไม่เกิน <paramref name="maxSize"/> (0 = ไม่ย่อ) และหมุน <paramref name="total"/> องศา — recycle <paramref name="decoded"/> ถ้าได้ bitmap ใหม่</summary>
        private static Bitmap ScaleRotate(Bitmap decoded, int total, int maxSize)
        {
            total = ((total % 360) + 360) % 360;
            using var matrix = new Matrix();
            if (maxSize > 0)
            {
                var scale = Math.Min(1f, maxSize / (float)Math.Max(decoded.Width, decoded.Height));
                if (scale < 1f)
                    matrix.PostScale(scale, scale);
            }
            if (total != 0)
                matrix.PostRotate(total);
            if (matrix.IsIdentity)
                return decoded;

            try
            {
                return Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, matrix, true)!;
            }
            finally
            {
                Release([decoded]);
            }
        }

        /// <summary>bitmap ที่เขียนพิกเซลได้ (ARGB_8888) — คัดลอกถ้าจำเป็น สำเนาใส่ใน <paramref name="owned"/></summary>
        private static Bitmap EnsureMutable(Bitmap bitmap, List<Bitmap> owned) =>
            bitmap.IsMutable && bitmap.GetConfig() == Bitmap.Config.Argb8888 ? bitmap : Copy(bitmap, owned);

        private static Bitmap Copy(Bitmap bitmap, List<Bitmap> owned)
        {
            var copy = bitmap.Copy(Bitmap.Config.Argb8888!, true)!;
            owned.Add(copy);
            return copy;
        }

        private static void Release(IEnumerable<Bitmap> bitmaps)
        {
            foreach (var bitmap in bitmaps.Distinct().ToList())
            {
                bitmap.Recycle();
                bitmap.Dispose();
            }
        }

        /// <summary>ด้านยาวของภาพย่อที่ใช้ประมาณสีพื้นกระดาษ</summary>
        private const int BackgroundSize = 96;

        /// <summary>ความละเอียดของตารางค่าฟิลเตอร์ (ค่าเทียบพื้นกระดาษ 0..1)</summary>
        private const int LutSize = 1024;

        /// <summary>
        /// ฟิลเตอร์เอกสาร (เขียนทับใน <paramref name="bitmap"/> ซึ่งต้องเป็น ARGB_8888 แบบแก้ไขได้):
        ///  1. ย่อภาพเหลือ ~96px → max filter (ลบตัวอักษรที่มืดกว่าพื้น) → blur = สีพื้นกระดาษ ณ แต่ละจุด
        ///  2. หารแต่ละพิกเซลด้วยสีพื้น (bilinear) → เงา/แสงเหลือง/แสงไม่ทั่วหายไป พื้นกลายเป็นขาว
        ///  3. แปลงค่าผ่านตาราง (สี / เทา / ขาว-ดำ) ที่คำนวณไว้ครั้งเดียว
        /// เขียนลงหน่วยความจำของ bitmap โดยตรง (LockPixels) แบ่งแถบแถวให้ทุกคอร์ทำพร้อมกัน
        /// </summary>
        private static unsafe void ApplyDocumentFilter(Bitmap bitmap, PhotoFilter filter)
        {
            int w = bitmap.Width, h = bitmap.Height;
            var s = Math.Min(1f, BackgroundSize / (float)Math.Max(w, h));
            int bw = Math.Max(1, (int)Math.Round(w * s)), bh = Math.Max(1, (int)Math.Round(h * s));

            var bgR = new float[bw * bh];
            var bgG = new float[bw * bh];
            var bgB = new float[bw * bh];
            {
                // ภาพเล็กกว่า 96px อยู่แล้ว CreateScaledBitmap คืนตัวเดิม — ห้าม recycle/dispose
                var small = Bitmap.CreateScaledBitmap(bitmap, bw, bh, true)!;
                var px = new int[bw * bh];
                small.GetPixels(px, 0, bw, 0, 0, bw, bh);
                if (!ReferenceEquals(small, bitmap))
                    Release([small]);
                for (var i = 0; i < px.Length; i++)
                {
                    bgR[i] = (px[i] >> 16) & 0xFF;
                    bgG[i] = (px[i] >> 8) & 0xFF;
                    bgB[i] = px[i] & 0xFF;
                }
            }
            foreach (var channel in new[] { bgR, bgG, bgB })
            {
                Separable(channel, bw, bh, 2, max: true);
                Separable(channel, bw, bh, 3, max: false);
                Separable(channel, bw, bh, 3, max: false);
                // คูณ (LutSize - 1) ไว้เลย: ผลคูณกับค่าพิกเซล = ตำแหน่งในตาราง
                // พื้นมืด (ไม่ใช่กระดาษ) ขยายไม่เกิน 4 เท่า — ไม่ขยายสัญญาณรบกวนจนเป็นเม็ดสี
                for (var i = 0; i < channel.Length; i++)
                    channel[i] = (LutSize - 1) / Math.Max(channel[i], 64f);
            }

            // ตำแหน่งในภาพย่อของแต่ละคอลัมน์ (คำนวณครั้งเดียว)
            var x0 = new int[w];
            var x1 = new int[w];
            var tx = new float[w];
            for (var x = 0; x < w; x++)
            {
                var fx = Math.Clamp((x + 0.5f) * bw / w - 0.5f, 0f, bw - 1);
                x0[x] = (int)fx;
                x1[x] = Math.Min(x0[x] + 1, bw - 1);
                tx[x] = fx - x0[x];
            }

            var lut = BuildLut(filter);
            var gray = filter != PhotoFilter.Document;
            var stride = bitmap.RowBytes;
            const int Strip = 64;

            var pixels = bitmap.LockPixels();
            try
            {
                Parallel.For(0, (h + Strip - 1) / Strip, strip =>
                {
                    var rowR = new float[bw];
                    var rowG = new float[bw];
                    var rowB = new float[bw];
                    var end = Math.Min(h, (strip + 1) * Strip);
                    for (var y = strip * Strip; y < end; y++)
                    {
                        var fy = Math.Clamp((y + 0.5f) * bh / h - 0.5f, 0f, bh - 1);
                        var y0 = (int)fy;
                        var y1 = Math.Min(y0 + 1, bh - 1);
                        var ty = fy - y0;
                        for (var i = 0; i < bw; i++)
                        {
                            rowR[i] = bgR[y0 * bw + i] + (bgR[y1 * bw + i] - bgR[y0 * bw + i]) * ty;
                            rowG[i] = bgG[y0 * bw + i] + (bgG[y1 * bw + i] - bgG[y0 * bw + i]) * ty;
                            rowB[i] = bgB[y0 * bw + i] + (bgB[y1 * bw + i] - bgB[y0 * bw + i]) * ty;
                        }

                        // ARGB_8888 ในหน่วยความจำเรียง R,G,B,A → อ่านเป็น uint (little-endian) = 0xAABBGGRR
                        var row = (uint*)((byte*)pixels + (long)y * stride);
                        for (var x = 0; x < w; x++)
                        {
                            int a = x0[x], b = x1[x];
                            var t = tx[x];
                            var p = row[x];
                            // ตำแหน่งในตาราง = ค่าเทียบพื้นกระดาษ × (LutSize - 1)
                            var ir = Index((p & 0xFF) * (rowR[a] + (rowR[b] - rowR[a]) * t));
                            var ig = Index(((p >> 8) & 0xFF) * (rowG[a] + (rowG[b] - rowG[a]) * t));
                            var ib = Index(((p >> 16) & 0xFF) * (rowB[a] + (rowB[b] - rowB[a]) * t));
                            if (gray)
                            {
                                uint l = lut[(ir * 77 + ig * 150 + ib * 29) >> 8];
                                row[x] = 0xFF000000u | (l << 16) | (l << 8) | l;
                            }
                            else
                            {
                                row[x] = 0xFF000000u | ((uint)lut[ib] << 16) | ((uint)lut[ig] << 8) | lut[ir];
                            }
                        }
                    }
                });
            }
            finally
            {
                bitmap.UnlockPixels();
            }
        }

        private static int Index(float v) => v >= LutSize - 1 ? LutSize - 1 : (int)v;

        /// <summary>ตารางค่า: ค่าเทียบพื้นกระดาษ (0..1 แบ่ง <see cref="LutSize"/> ช่อง) → ค่าพิกเซล 0..255</summary>
        private static byte[] BuildLut(PhotoFilter filter)
        {
            var lut = new byte[LutSize];
            for (var i = 0; i < LutSize; i++)
            {
                var v = i / (float)(LutSize - 1);
                float o;
                if (filter == PhotoFilter.BlackWhite)
                {
                    // threshold แบบขอบนุ่ม (ตัวอักษรไม่หยัก)
                    var k = Math.Clamp((v - 0.66f) / 0.16f, 0f, 1f);
                    o = k * k * (3f - 2f * k);
                }
                else
                {
                    // ยืดช่วงค่า: ≤ 0.15 → ดำ, ≥ 0.9 (พื้นกระดาษ) → ขาว, gamma เล็กน้อยให้ตัวอักษรเข้มขึ้น
                    o = MathF.Pow(Math.Clamp((v - 0.15f) / 0.75f, 0f, 1f), 1.25f);
                }
                lut[i] = (byte)Math.Round(o * 255f);
            }
            return lut;
        }

        /// <summary>max filter หรือ box blur รัศมี <paramref name="radius"/> แบบแยกแกน (ทำในที่)</summary>
        private static void Separable(float[] data, int w, int h, int radius, bool max)
        {
            var temp = new float[data.Length];
            Pass(data, temp, w, h, radius, max, horizontal: true);
            Pass(temp, data, w, h, radius, max, horizontal: false);
        }

        private static void Pass(float[] src, float[] dst, int w, int h, int radius, bool max, bool horizontal)
        {
            int outer = horizontal ? h : w, inner = horizontal ? w : h;
            for (var o = 0; o < outer; o++)
            {
                for (var i = 0; i < inner; i++)
                {
                    var acc = max ? float.MinValue : 0f;
                    var count = 0;
                    for (var k = Math.Max(0, i - radius); k <= Math.Min(inner - 1, i + radius); k++)
                    {
                        var v = horizontal ? src[o * w + k] : src[k * w + o];
                        if (max)
                            acc = Math.Max(acc, v);
                        else
                            acc += v;
                        count++;
                    }
                    dst[horizontal ? o * w + i : i * w + o] = max ? acc : acc / count;
                }
            }
        }

        /// <summary>ขนาดรูปตามที่แสดงจริง (หมุนตาม EXIF แล้ว) โดยไม่ถอดภาพ — (0, 0) ถ้าอ่านไม่ได้</summary>
        public static (int Width, int Height) DisplaySize(string path)
        {
            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            BitmapFactory.DecodeFile(path, bounds);
            if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
                return (0, 0);
            return ExifRotation(path) is 90 or 270 ? (bounds.OutHeight, bounds.OutWidth) : (bounds.OutWidth, bounds.OutHeight);
        }

        /// <summary>องศาจาก EXIF orientation (0 ถ้าไม่มี/อ่านไม่ได้)</summary>
        internal static int ExifRotation(string path)
        {
            try
            {
                var exif = new ExifInterface(path);
                return exif.GetAttributeInt(ExifInterface.TagOrientation, (int)global::Android.Media.Orientation.Normal) switch
                {
                    (int)global::Android.Media.Orientation.Rotate90 => 90,
                    (int)global::Android.Media.Orientation.Rotate180 => 180,
                    (int)global::Android.Media.Orientation.Rotate270 => 270,
                    _ => 0
                };
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>รูปย่อ (ด้านยาวไม่เกิน <paramref name="maxSize"/>) สำหรับส่งกลับใน extra "data" ของ IMAGE_CAPTURE</summary>
        public static Bitmap? CreateThumbnail(string path, int maxSize = 320)
        {
            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            BitmapFactory.DecodeFile(path, bounds);
            var longest = Math.Max(bounds.OutWidth, bounds.OutHeight);
            var sample = 1;
            while (longest / (sample * 2) >= maxSize)
                sample *= 2;

            var bitmap = BitmapFactory.DecodeFile(path, new BitmapFactory.Options { InSampleSize = sample });
            if (bitmap == null)
                return null;
            var scale = Math.Min(1f, maxSize / (float)Math.Max(bitmap.Width, bitmap.Height));
            if (scale >= 1f)
                return bitmap;
            var scaled = Bitmap.CreateScaledBitmap(bitmap, (int)(bitmap.Width * scale), (int)(bitmap.Height * scale), true);
            bitmap.Recycle();
            return scaled;
        }

        /// <summary>คัดลอกไฟล์ไปยัง Uri ที่แอพที่เรียกเตรียมไว้ (EXTRA_OUTPUT)</summary>
        public static async Task CopyToUriAsync(Context context, string path, global::Android.Net.Uri uri)
        {
            System.IO.Stream? output;
            try
            {
                // "wt" = เขียนทับทั้งไฟล์ — provider บางตัวไม่รองรับ ใช้ "w" แทน
                output = context.ContentResolver!.OpenOutputStream(uri, "wt");
            }
            catch (Java.Lang.Exception)
            {
                output = context.ContentResolver!.OpenOutputStream(uri, "w");
            }

            if (output == null)
                throw new IOException("เขียนรูปไปยังตำแหน่งที่แอพที่เรียกกำหนดไม่ได้");

            await using (output)
            await using (var input = File.OpenRead(path))
                await input.CopyToAsync(output);
        }

        /// <summary>รูปย่อตั้งตรง (หมุนตาม EXIF) เป็นไฟล์ JPEG — ใช้เป็นภาพตัวอย่างหน้าแรกของ PDF ในประวัติ</summary>
        public static void SaveThumbnail(string path, string outPath, int maxSize)
        {
            var thumbnail = CreateThumbnail(path, maxSize) ?? throw new InvalidOperationException("อ่านรูปไม่ได้");
            var rotation = ExifRotation(path);
            var output = thumbnail;
            if (rotation != 0)
            {
                using var matrix = new Matrix();
                matrix.PostRotate(rotation);
                output = Bitmap.CreateBitmap(thumbnail, 0, 0, thumbnail.Width, thumbnail.Height, matrix, true)!;
            }
            try
            {
                using var stream = File.Create(outPath);
                output.Compress(Bitmap.CompressFormat.Jpeg!, 85, stream);
            }
            finally
            {
                if (output != thumbnail)
                    Release([output]);
                Release([thumbnail]);
            }
        }

        /// <summary>
        /// ย่อรูปสำหรับ PDF: หมุนตาม EXIF ให้ตั้งตรง ย่อให้ด้านยาวไม่เกิน <paramref name="maxSize"/> แล้วบันทึกเป็น JPEG ใหม่
        /// false = รูปเล็กกว่านั้นอยู่แล้ว (ไม่ได้เขียนไฟล์ — ใช้ไฟล์เดิม)
        /// </summary>
        public static bool ShrinkForPdf(string path, string outPath, int maxSize, int quality)
        {
            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            BitmapFactory.DecodeFile(path, bounds);
            if (Math.Max(bounds.OutWidth, bounds.OutHeight) <= maxSize)
                return false;

            var bitmap = DecodeTransformed(path, 0, maxSize);
            try
            {
                using var stream = File.Create(outPath);
                if (!bitmap.Compress(Bitmap.CompressFormat.Jpeg!, quality, stream))
                    throw new IOException("ย่อรูปสำหรับ PDF ไม่สำเร็จ");
            }
            finally
            {
                Release([bitmap]);
            }
            return true;
        }

        /// <summary>เขียนวันเวลาที่ถ่ายลง EXIF — คลังภาพเรียงรูปตามค่านี้</summary>
        public static void SetDateTaken(string path, DateTime time)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture; // ปฏิทินไทยจะได้ปี พ.ศ.
            var date = time.ToString("yyyy:MM:dd HH:mm:ss", culture);
            var subSecond = time.ToString("fff", culture);
            var offset = new DateTimeOffset(time).ToString("zzz", culture);
            var exif = new ExifInterface(path);
            foreach (var suffix in new[] { "", "Original", "Digitized" })
            {
                exif.SetAttribute("DateTime" + suffix, date);
                exif.SetAttribute("SubSecTime" + suffix, subSecond);
                exif.SetAttribute("OffsetTime" + suffix, offset);
            }
            exif.SaveAttributes();
        }

        /// <summary>บันทึก PDF ลงโฟลเดอร์ Download/Caminco ผ่าน MediaStore — ไม่ต้องขอสิทธิ์บน Android 10+</summary>
        public static async Task SaveToDownloadsAsync(string path)
        {
            var resolver = global::Android.App.Application.Context.ContentResolver!;
            var values = new ContentValues();
            values.Put(MediaStore.IMediaColumns.DisplayName, System.IO.Path.GetFileName(path));
            values.Put(MediaStore.IMediaColumns.MimeType, "application/pdf");
            values.Put(MediaStore.IMediaColumns.RelativePath, "Download/Caminco");

#pragma warning disable CA1416 // minSdk 29 = Android 10 มี MediaStore.Downloads แล้ว
            var uri = resolver.Insert(MediaStore.Downloads.ExternalContentUri!, values)
#pragma warning restore CA1416
                ?? throw new IOException("บันทึกไฟล์ไม่สำเร็จ");
            await using var output = resolver.OpenOutputStream(uri) ?? throw new IOException("บันทึกไฟล์ไม่สำเร็จ");
            await using var input = File.OpenRead(path);
            await input.CopyToAsync(output);
        }

        /// <summary>บันทึกลงคลังภาพของเครื่อง (Pictures/Caminco) ผ่าน MediaStore — ไม่ต้องขอสิทธิ์บน Android 10+ (นำมาจาก MediaSaver ของแอพ SDA)</summary>
        public static async Task SaveToGalleryAsync(string path)
        {
            var resolver = global::Android.App.Application.Context.ContentResolver!;
            var values = new ContentValues();
            values.Put(MediaStore.Images.Media.InterfaceConsts.DisplayName, System.IO.Path.GetFileName(path));
            values.Put(MediaStore.Images.Media.InterfaceConsts.MimeType, "image/jpeg");
            values.Put(MediaStore.Images.Media.InterfaceConsts.RelativePath, "Pictures/Caminco");

            var uri = resolver.Insert(MediaStore.Images.Media.ExternalContentUri!, values)
                ?? throw new IOException("บันทึกลงคลังภาพไม่สำเร็จ");
            await using var output = resolver.OpenOutputStream(uri) ?? throw new IOException("บันทึกลงคลังภาพไม่สำเร็จ");
            await using var input = File.OpenRead(path);
            await input.CopyToAsync(output);
        }
    }
}
