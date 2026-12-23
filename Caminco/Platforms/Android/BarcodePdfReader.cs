using Android.Graphics;
using Caminco.Services;

namespace Caminco.Platforms.Android
{
    /// <summary>อ่าน barcode จากไฟล์ PDF — แปลงทีละหน้าเป็นภาพด้วยตัวอ่าน PDF ของ Android</summary>
    public static class BarcodePdfReader
    {
        /// <summary>ด้านยาวของภาพแต่ละหน้า (px) — A4 ได้ประมาณ 300 dpi</summary>
        private const int PageSize = 3500;

        /// <summary>
        /// รอบสองของหน้าที่ไม่พบ barcode: แบ่งเป็น 2x2 ส่วน แต่ละส่วนกว้าง/สูง 60% ของหน้า (ซ้อนกัน กัน barcode โดนตัดครึ่ง)
        /// ขยายให้เต็มขนาดภาพเดิม — barcode เล็ก (ต่ำกว่า ~10 มม. บน A4) เล็กเกินไปเมื่อดูทั้งหน้า
        /// </summary>
        private const float TilePart = 0.6f;

        /// <param name="askPassword">ไฟล์ที่ตั้งรหัสผ่าน: รับ true เมื่อรหัสก่อนหน้าผิด คืนรหัสผ่าน — null = ยกเลิก</param>
        /// <param name="choosePages">ไฟล์ที่มีหลายหน้า: รับจำนวนหน้า คืนเลขหน้าที่จะอ่าน (เริ่มที่ 1) — null = ยกเลิก</param>
        /// <param name="progress">แจ้ง (เลขหน้าที่กำลังอ่าน, ลำดับที่, จำนวนหน้าที่จะอ่าน)</param>
        /// <returns>barcode ทุกตัวพร้อมเลขหน้า (เริ่มที่ 1) เรียงตามหน้า — ว่าง = ไม่พบ</returns>
        public static async Task<IReadOnlyList<(int Page, ScanResult Result)>> ReadAsync(string path, Func<bool, Task<string?>> askPassword,
            Func<int, Task<IReadOnlyList<int>?>> choosePages, Action<int, int, int> progress, CancellationToken cancel)
        {
            using var pdf = await PdfPages.OpenAsync(path, askPassword);
            var found = new List<(int, ScanResult)>();
            var count = pdf.Count;
            var pages = count > 1 ? await choosePages(count) ?? throw new System.OperationCanceledException() : [1];
            for (var i = 0; i < pages.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                progress(pages[i], i + 1, pages.Count);
                foreach (var result in await ReadPageAsync(pdf, pages[i] - 1, cancel))
                    found.Add((pages[i], result));
            }
            cancel.ThrowIfCancellationRequested();
            return found;
        }

        private static async Task<IReadOnlyList<ScanResult>> ReadPageAsync(PdfPages pdf, int index, CancellationToken cancel)
        {
            var results = await BarcodeImageReader.ReadAsync(await Task.Run(() => RenderPage(pdf, index, 1, 0, 0)));
            if (results.Count > 0)
                return results;

            var tiles = new List<ScanResult>();
            foreach (var (x, y) in new[] { (0f, 0f), (1 - TilePart, 0f), (0f, 1 - TilePart), (1 - TilePart, 1 - TilePart) })
            {
                cancel.ThrowIfCancellationRequested();
                tiles.AddRange(await BarcodeImageReader.ReadAsync(await Task.Run(() => RenderPage(pdf, index, TilePart, x, y))));
            }
            // ส่วนที่ซ้อนกันอ่านเจอตัวเดียวกันได้หลายครั้ง
            return tiles.DistinctBy(r => (r.Value, r.Format)).ToList();
        }

        /// <param name="part">สัดส่วนของหน้าที่แสดงในภาพ (1 = ทั้งหน้า)</param>
        /// <param name="left">ขอบซ้ายของส่วนที่แสดง (สัดส่วนของความกว้างหน้า)</param>
        /// <param name="top">ขอบบนของส่วนที่แสดง (สัดส่วนของความสูงหน้า)</param>
        private static byte[] RenderPage(PdfPages pdf, int index, float part, float left, float top)
            => pdf.WithPage(index, (width, height, render) =>
            {
                var scale = (double)PageSize / Math.Max(width, height);
                using var bitmap = Bitmap.CreateBitmap(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)), Bitmap.Config.Argb8888!)!;
                try
                {
                    // หน้า PDF ไม่มีพื้นหลัง — ไม่รองพื้นขาว = ตัวหนังสือดำบนพื้นดำ
                    bitmap.EraseColor(global::Android.Graphics.Color.White);
                    using var matrix = new Matrix();
                    matrix.SetScale(bitmap.Width / (width * part), bitmap.Height / (height * part));
                    matrix.PostTranslate(-left / part * bitmap.Width, -top / part * bitmap.Height);
                    render(bitmap, matrix);
                    using var stream = new MemoryStream();
                    bitmap.Compress(Bitmap.CompressFormat.Jpeg!, 95, stream);
                    return stream.ToArray();
                }
                finally
                {
                    bitmap.Recycle();
                }
            });
    }
}
