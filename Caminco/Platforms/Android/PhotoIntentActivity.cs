using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.Content;
using Caminco.Services;

namespace Caminco.Platforms.Android
{
    /// <summary>
    /// Activity สำหรับแอพอื่นเรียกถ่ายรูปผ่าน Intent — เปิดใน task ของแอพที่เรียก แล้วส่งผลกลับด้วย setResult + finish
    /// App.CreateWindow เห็น activity นี้แล้วสร้าง Window ที่มีแต่ PhotoPage (ดูสัญญาที่ <see cref="PhotoIntentContract"/>)
    /// </summary>
    [Activity(
        Name = "th.co.inisis.caminco.PhotoIntentActivity",
        Label = "ถ่ายรูป",
        Theme = "@style/Maui.SplashTheme",
        Exported = true,
        LaunchMode = LaunchMode.Multiple, // = standard: เปิดใน task ของแอพที่เรียก
        ExcludeFromRecents = true,
        ScreenOrientation = ScreenOrientation.Portrait,
        ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    [IntentFilter([PhotoIntentContract.ActionCapture, PhotoIntentContract.ActionImageCapture], Categories = [Intent.CategoryDefault])]
    public class PhotoIntentActivity : MauiAppCompatActivity
    {
        private bool completed;
        private global::Android.Net.Uri? outputUri;

        /// <summary>ตัวเลือกจาก Intent — อ่านก่อน base.OnCreate เพราะ MAUI เรียก App.CreateWindow ระหว่างนั้น</summary>
        public PhotoRequest Request { get; private set; } = new();

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            Request = PhotoIntentContract.ParseRequest(Intent);
            outputUri = PhotoIntentContract.GetOutputUri(Intent);
            SetResult(Result.Canceled);

            base.OnCreate(savedInstanceState);
            StatusBarStyle.ApplyLightIcons(this);
        }

        /// <summary>ส่งรูปกลับให้แอพที่เรียก แล้วปิด (null/ว่าง = ยกเลิก)</summary>
        public async void Complete(IReadOnlyList<PhotoResult>? photos)
        {
            // async void: exception ที่หลุดจากตรงนี้จะทำให้แอปเด้ง
            if (completed)
                return;
            completed = true;

            try
            {
                if (photos is { Count: > 0 })
                    SetResult(Result.Ok, Request.OutputPdf ? await BuildPdfResultAsync(photos) : await BuildResultAsync(photos));
                else
                    SetResult(Result.Canceled);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"return photo failed: {ex}");
                SetResult(Result.Canceled);
                if (!Request.SaveHistory && photos != null)
                    foreach (var photo in photos)
                        PhotoStore.Delete(photo.FilePath);
            }

            Finish();
        }

        /// <summary>OUTPUT_FORMAT = PDF: รวมทุกรูปเป็น PDF ไฟล์เดียว แล้วส่ง Uri ของ PDF กลับ</summary>
        private async Task<Intent> BuildPdfResultAsync(IReadOnlyList<PhotoResult> photos)
        {
            var pdf = await PhotoStore.CreatePdfAsync(photos, Request.SaveHistory,
                new PdfOptions(Request.PdfQuality ?? AppSettings.PdfQuality, Request.PdfPageSize ?? AppSettings.PdfPageSize));
            if (Request.SaveHistory)
                ScanHistory.AddPdf(pdf, CallingPackage ?? "Intent");

            global::Android.Net.Uri uri;
            if (outputUri != null)
            {
                await PhotoProcessor.CopyToUriAsync(this, pdf.FilePath, outputUri);
                if (!Request.SaveHistory)
                    PhotoStore.Delete(pdf.FilePath);
                uri = outputUri;
            }
            else
                uri = AndroidX.Core.Content.FileProvider.GetUriForFile(this, PhotoIntentContract.Authority(this), new Java.IO.File(pdf.FilePath))!;

            var data = new Intent(PhotoIntentContract.ActionCapture);
            data.SetDataAndType(uri, "application/pdf");
            data.ClipData = ClipData.NewRawUri("pdf", uri);
            data.PutExtra(PhotoIntentContract.ExtraPdfUri, uri.ToString());
            data.PutExtra(PhotoIntentContract.ExtraPdfPageCount, pdf.PageCount);
            data.AddFlags(ActivityFlags.GrantReadUriPermission);
            return data;
        }

        /// <summary>ข้อมูลของทุกรูป (ตามลำดับที่ถ่าย หรือที่ผู้ใช้เรียงใหม่) — มีทั้งโหมดรูปเดียวและหลายรูป แอพที่เรียกอ่านแบบเดียวกันได้</summary>
        private static void PutAllPhotos(Intent data, IReadOnlyList<PhotoResult> photos, IReadOnlyList<global::Android.Net.Uri> uris)
        {
            data.PutExtra(PhotoIntentContract.ExtraPhotoCount, photos.Count);
            data.PutExtra(PhotoIntentContract.ExtraPhotoUris, uris.Select(u => u.ToString()!).ToArray());
            data.PutExtra(PhotoIntentContract.ExtraPhotoWidths, photos.Select(p => p.Width).ToArray());
            data.PutExtra(PhotoIntentContract.ExtraPhotoHeights, photos.Select(p => p.Height).ToArray());
            data.PutExtra(PhotoIntentContract.ExtraPhotoFilters, photos.Select(p => p.Filter.ToExtraValue()).ToArray());
        }

        private async Task<Intent> BuildResultIntent(PhotoResult photo, global::Android.Net.Uri uri)
        {
            var data = new Intent(PhotoIntentContract.ActionCapture);
            data.SetDataAndType(uri, "image/jpeg");
            data.PutExtra(PhotoIntentContract.ExtraPhotoUri, uri.ToString());
            data.PutExtra(PhotoIntentContract.ExtraPhotoWidth, photo.Width);
            data.PutExtra(PhotoIntentContract.ExtraPhotoHeight, photo.Height);
            data.PutExtra(PhotoIntentContract.ExtraPhotoMimeType, "image/jpeg");
            data.PutExtra(PhotoIntentContract.ExtraPhotoFilter, photo.Filter.ToExtraValue());

            // IMAGE_CAPTURE แบบไม่ส่ง output: มาตรฐานคือรูปย่อใน extra "data"
            if (outputUri == null && Intent?.Action == PhotoIntentContract.ActionImageCapture)
            {
                var thumbnail = await Task.Run(() => PhotoProcessor.CreateThumbnail(photo.FilePath));
                if (thumbnail != null)
                    data.PutExtra("data", thumbnail);
            }
            return data;
        }

        private async Task<Intent> BuildResultAsync(IReadOnlyList<PhotoResult> photos)
        {
            if (outputUri != null)
            {
                // ส่ง output มา = รูปเดียวเสมอ (ParseRequest ปิดโหมดหลายรูปไว้แล้ว)
                var photo = photos[0];
                // แอพที่เรียกเตรียมที่เก็บไว้เอง — เขียนลงไป (รูปในเครื่องเราเก็บไว้เฉพาะเมื่อบันทึกประวัติ)
                await PhotoProcessor.CopyToUriAsync(this, photo.FilePath, outputUri);
                if (Request.SaveHistory)
                {
                    ScanHistory.AddPhoto(photo, CallingPackage ?? "Intent");
                    await PhotoStore.AutoSaveToGalleryAsync(photo.FilePath);
                }
                else
                    PhotoStore.Delete(photo.FilePath);
                var single = await BuildResultIntent(photo, outputUri);
                PutAllPhotos(single, [photo], [outputUri]);
                return single;
            }

            // ส่ง content:// ของไฟล์เราเอง พร้อมสิทธิ์อ่านชั่วคราว
            var uris = new List<global::Android.Net.Uri>();
            foreach (var photo in photos)
            {
                uris.Add(AndroidX.Core.Content.FileProvider.GetUriForFile(this, PhotoIntentContract.Authority(this), new Java.IO.File(photo.FilePath))!);
                if (Request.SaveHistory)
                {
                    ScanHistory.AddPhoto(photo, CallingPackage ?? "Intent");
                    // SAVE_HISTORY = false = แอพที่เรียกขอเป็นรูปชั่วคราว — ไม่บันทึกลงคลังภาพแม้เปิดตัวเลือกนี้
                    await PhotoStore.AutoSaveToGalleryAsync(photo.FilePath);
                }
            }

            var data = await BuildResultIntent(photos[0], uris[0]);
            // ClipData: สิทธิ์อ่านชั่วคราวครอบทุก Uri ในนี้ (ไม่ใช่แค่ data)
            var clip = ClipData.NewRawUri("photo", uris[0])!;
            foreach (var uri in uris.Skip(1))
                clip.AddItem(new ClipData.Item(uri));
            data.ClipData = clip;
            PutAllPhotos(data, photos, uris);
            data.AddFlags(ActivityFlags.GrantReadUriPermission);
            return data;
        }
    }
}
