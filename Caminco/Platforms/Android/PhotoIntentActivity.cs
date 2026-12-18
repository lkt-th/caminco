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

        /// <summary>ส่งรูปกลับให้แอพที่เรียก แล้วปิด (null = ยกเลิก)</summary>
        public async void Complete(PhotoResult? photo)
        {
            // async void: exception ที่หลุดจากตรงนี้จะทำให้แอปเด้ง
            if (completed)
                return;
            completed = true;

            try
            {
                if (photo != null)
                    SetResult(Result.Ok, await BuildResultAsync(photo));
                else
                    SetResult(Result.Canceled);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"return photo failed: {ex}");
                SetResult(Result.Canceled);
                if (!Request.SaveHistory && photo != null)
                    PhotoStore.Delete(photo.FilePath);
            }

            Finish();
        }

        private async Task<Intent> BuildResultIntent(PhotoResult photo, global::Android.Net.Uri uri)
        {
            var data = new Intent(PhotoIntentContract.ActionCapture);
            data.SetDataAndType(uri, "image/jpeg");
            data.PutExtra(PhotoIntentContract.ExtraPhotoUri, uri.ToString());
            data.PutExtra(PhotoIntentContract.ExtraPhotoWidth, photo.Width);
            data.PutExtra(PhotoIntentContract.ExtraPhotoHeight, photo.Height);
            data.PutExtra(PhotoIntentContract.ExtraPhotoMimeType, "image/jpeg");

            // IMAGE_CAPTURE แบบไม่ส่ง output: มาตรฐานคือรูปย่อใน extra "data"
            if (outputUri == null && Intent?.Action == PhotoIntentContract.ActionImageCapture)
            {
                var thumbnail = await Task.Run(() => PhotoProcessor.CreateThumbnail(photo.FilePath));
                if (thumbnail != null)
                    data.PutExtra("data", thumbnail);
            }
            return data;
        }

        private async Task<Intent> BuildResultAsync(PhotoResult photo)
        {
            if (outputUri != null)
            {
                // แอพที่เรียกเตรียมที่เก็บไว้เอง — เขียนลงไป (รูปในเครื่องเราเก็บไว้เฉพาะเมื่อบันทึกประวัติ)
                await PhotoProcessor.CopyToUriAsync(this, photo.FilePath, outputUri);
                if (Request.SaveHistory)
                {
                    ScanHistory.AddPhoto(photo, CallingPackage ?? "Intent");
                    await PhotoStore.AutoSaveToGalleryAsync(photo.FilePath);
                }
                else
                    PhotoStore.Delete(photo.FilePath);
                return await BuildResultIntent(photo, outputUri);
            }

            // ส่ง content:// ของไฟล์เราเอง พร้อมสิทธิ์อ่านชั่วคราว
            var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(this, PhotoIntentContract.Authority(this), new Java.IO.File(photo.FilePath))!;
            if (Request.SaveHistory)
            {
                ScanHistory.AddPhoto(photo, CallingPackage ?? "Intent");
                // SAVE_HISTORY = false = แอพที่เรียกขอเป็นรูปชั่วคราว — ไม่บันทึกลงคลังภาพแม้เปิดตัวเลือกนี้
                await PhotoStore.AutoSaveToGalleryAsync(photo.FilePath);
            }

            var data = await BuildResultIntent(photo, uri);
            data.ClipData = ClipData.NewRawUri("photo", uri);
            data.AddFlags(ActivityFlags.GrantReadUriPermission);
            return data;
        }
    }
}
