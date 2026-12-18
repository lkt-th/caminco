using BarcodeScanning;
using Caminco.Controls;
using Caminco.Services;

namespace Caminco.Views
{
    /// <summary>
    /// หน้ากล้องสแกนแบบเต็มจอ — ใช้ทั้งตอนเปิดจากหน้าแรกของแอพ และตอนแอพอื่นเรียกผ่าน Android Intent
    /// แจ้งผลครั้งเดียวผ่าน <see cref="Completed"/> (null = ยกเลิก: กดย้อนกลับ / ไม่ให้สิทธิ์กล้อง)
    /// </summary>
    public class ScanPage : ContentPage
    {
        public event EventHandler<ScanResult?>? Completed;

        private readonly ScanRequest request;
        private readonly SdBarcodeScanner scanner;
        private bool completed;
        private bool started;
        private readonly OrientationLock orientationLock = new();

        public ScanPage(ScanRequest request)
        {
            this.request = request;
            NavigationPage.SetHasNavigationBar(this, false);
            BackgroundColor = Colors.Black;
            Shell.SetNavBarIsVisible(this, false);

            scanner = new SdBarcodeScanner
            {
                AllowManualInput = request.AllowManualInput,
                Symbologies = BarcodeFormatMap.ToSymbologies(request.Formats)
            };
            if (!string.IsNullOrWhiteSpace(request.Prompt))
                scanner.CaptionMessage = request.Prompt;
            else if (!request.AllowManualInput)
                scanner.CaptionMessage = "";

            scanner.Detected += (_, result) => Complete(result);
            Content = scanner;
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            // หน้ากล้องใช้แนวตั้งเสมอ (ปุ่ม/กรอบครอบตัดจัดไว้สำหรับแนวตั้ง)
            orientationLock.LockPortrait(this);
            // async void: exception ที่หลุดจากตรงนี้จะทำให้แอปเด้ง
            try
            {
                if (completed || started)
                    return;

                if (!await Methods.AskForRequiredPermissionAsync())
                {
                    await DisplayAlertAsync("ไม่ได้รับสิทธิ์กล้อง", "กรุณาอนุญาตให้แอพใช้กล้องเพื่อสแกน Barcode (ตั้งค่า > แอพ > สิทธิ์)", "ตกลง");
                    Complete(null);
                    return;
                }

                started = true;
                scanner.Start();
                if (request.TorchOn)
                {
                    // ไฟฉายติดได้หลังกล้องเปิดแล้วเท่านั้น
                    await Task.Delay(500);
                    scanner.TorchOn = true;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"start scanner failed: {ex}");
                Complete(null);
            }
        }

        protected override void OnDisappearing()
        {
            scanner.Stop();
            started = false;
            orientationLock.Unlock();
            base.OnDisappearing();
        }

        protected override bool OnBackButtonPressed()
        {
            Complete(null);
            return true;
        }

        private void Complete(ScanResult? result)
        {
            if (completed)
                return;
            completed = true;
            scanner.Stop();
            Completed?.Invoke(this, result);
        }
    }
}
