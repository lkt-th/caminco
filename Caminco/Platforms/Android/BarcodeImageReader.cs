using Android.Graphics;
using BarcodeScanning;
using Caminco.Services;
using File = Java.IO.File;
using Paint = Android.Graphics.Paint;

namespace Caminco.Platforms.Android
{
    /// <summary>อ่าน barcode จากไฟล์ภาพ (ภาพจากคลังภาพ / screenshot)</summary>
    public static class BarcodeImageReader
    {
        /// <summary>ย่อภาพให้ด้านยาวไม่เกินค่านี้ก่อนอ่าน — ภาพ 50-200 MP ถอดเต็มขนาดแล้วหน่วยความจำไม่พอ</summary>
        private const int MaxSize = 4000;

        /// <summary>barcode ทุกตัวในภาพ เรียงจากบนลงล่าง (ว่าง = ไม่พบ)</summary>
        public static async Task<IReadOnlyList<ScanResult>> ReadAsync(string path)
        {
            var image = await Task.Run(() => LoadNormalized(path));
            return await ReadAsync(image);
        }

        /// <summary>barcode ทุกตัวในภาพ (JPEG ที่ย่อและรองพื้นขาวแล้ว)</summary>
        internal static async Task<IReadOnlyList<ScanResult>> ReadAsync(byte[] image)
        {
            var barcodes = await Methods.ScanFromImageAsync(image);
            return barcodes
                .Where(b => !string.IsNullOrEmpty(b.DisplayValue))
                .OrderBy(b => b.ImageBoundingBox.Top)
                .Select(b => new ScanResult(b.DisplayValue, BarcodeFormatMap.ToZxingName(b.BarcodeFormat), b.RawBytes, false))
                .DistinctBy(r => (r.Value, r.Format))
                .ToList();
        }

        /// <summary>ถอดภาพ (JPEG/PNG/WebP/HEIC หมุนตาม EXIF แล้ว) ย่อ และรองพื้นขาว แล้วคืนเป็น JPEG</summary>
        private static byte[] LoadNormalized(string path)
        {
            using var file = new File(path);
            using var source = ImageDecoder.CreateSource(file);
            using var listener = new HeaderListener();
            using var decoded = ImageDecoder.DecodeBitmap(source, listener);
            try
            {
                // QR แบบ PNG พื้นโปร่งใส: JPEG ไม่มีความโปร่งใส พื้นจะกลายเป็นสีดำกลืนกับลาย
                using var flat = decoded.HasAlpha ? FlattenOnWhite(decoded) : null;
                try
                {
                    using var stream = new MemoryStream();
                    (flat ?? decoded).Compress(Bitmap.CompressFormat.Jpeg!, 95, stream);
                    return stream.ToArray();
                }
                finally
                {
                    flat?.Recycle();
                }
            }
            finally
            {
                decoded.Recycle();
            }
        }

        private static Bitmap FlattenOnWhite(Bitmap source)
        {
            var flat = Bitmap.CreateBitmap(source.Width, source.Height, Bitmap.Config.Argb8888!)!;
            using var canvas = new Canvas(flat);
            canvas.DrawColor(global::Android.Graphics.Color.White);
            canvas.DrawBitmap(source, 0, 0, (Paint?)null);
            return flat;
        }

        private sealed class HeaderListener : Java.Lang.Object, ImageDecoder.IOnHeaderDecodedListener
        {
            public void OnHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source)
            {
                // bitmap แบบ hardware อ่าน pixel ไม่ได้
                decoder.Allocator = ImageDecoderAllocator.Software;
                var longest = Math.Max(info.Size.Width, info.Size.Height);
                if (longest > MaxSize)
                {
                    var scale = (double)MaxSize / longest;
                    decoder.SetTargetSize(Math.Max(1, (int)(info.Size.Width * scale)), Math.Max(1, (int)(info.Size.Height * scale)));
                }
            }
        }
    }
}
