using Android.Content;
using Android.Graphics;
using Android.Media;
using Android.Provider;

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

            using var decoded = BitmapFactory.DecodeByteArray(jpeg, 0, jpeg.Length, new BitmapFactory.Options { InSampleSize = sample })
                ?? throw new InvalidOperationException("อ่านภาพจากกล้องไม่ได้ กรุณาถ่ายใหม่อีกครั้ง");

            var scale = Math.Min(1f, maxSize / (float)Math.Max(decoded.Width, decoded.Height));
            using var matrix = new Matrix();
            if (scale < 1f)
                matrix.PostScale(scale, scale);
            if (rotationDegrees != 0)
                matrix.PostRotate(rotationDegrees);

            var output = matrix.IsIdentity
                ? decoded
                : Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, matrix, true)!;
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
        /// <paramref name="maxSize"/> > 0 = ย่อให้ด้านยาวไม่เกินค่านี้ (ใช้ทำภาพตัวอย่างบนจอ)
        /// </summary>
        public static (int Width, int Height) Edit(string srcPath, int rotationDegrees, global::Android.Graphics.RectF? crop, int quality, string outPath, int maxSize = 0)
        {
            var total = (ExifRotation(srcPath) + rotationDegrees) % 360;
            total = (total + 360) % 360;

            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            BitmapFactory.DecodeFile(srcPath, bounds);
            var sample = 1;
            if (maxSize > 0)
            {
                var longest = Math.Max(bounds.OutWidth, bounds.OutHeight);
                while (longest / (sample * 2) >= maxSize)
                    sample *= 2;
            }

            Bitmap? decoded;
            try
            {
                decoded = BitmapFactory.DecodeFile(srcPath, new BitmapFactory.Options { InSampleSize = sample });
            }
            catch (Java.Lang.OutOfMemoryError)
            {
                throw new InvalidOperationException("รูปใหญ่เกินกว่าจะแก้ไขบนเครื่องนี้ได้");
            }
            if (decoded == null)
                throw new InvalidOperationException("อ่านรูปไม่ได้");

            var bitmaps = new List<Bitmap> { decoded };
            try
            {
                var current = decoded;
                if (total != 0 || maxSize > 0)
                {
                    using var matrix = new Matrix();
                    if (maxSize > 0)
                    {
                        var scale = Math.Min(1f, maxSize / (float)Math.Max(current.Width, current.Height));
                        if (scale < 1f)
                            matrix.PostScale(scale, scale);
                    }
                    if (total != 0)
                        matrix.PostRotate(total);
                    if (!matrix.IsIdentity)
                    {
                        current = Bitmap.CreateBitmap(current, 0, 0, current.Width, current.Height, matrix, true)!;
                        bitmaps.Add(current);
                    }
                }

                if (crop is { } c)
                {
                    var x = Math.Clamp((int)Math.Round(c.Left * current.Width), 0, current.Width - 1);
                    var y = Math.Clamp((int)Math.Round(c.Top * current.Height), 0, current.Height - 1);
                    var w = Math.Clamp((int)Math.Round(c.Width() * current.Width), 1, current.Width - x);
                    var h = Math.Clamp((int)Math.Round(c.Height() * current.Height), 1, current.Height - y);
                    if (x != 0 || y != 0 || w != current.Width || h != current.Height)
                    {
                        current = Bitmap.CreateBitmap(current, x, y, w, h)!;
                        bitmaps.Add(current);
                    }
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
                foreach (var bitmap in bitmaps.Distinct())
                {
                    bitmap.Recycle();
                    bitmap.Dispose();
                }
            }
        }

        /// <summary>องศาจาก EXIF orientation (0 ถ้าไม่มี/อ่านไม่ได้)</summary>
        private static int ExifRotation(string path)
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
