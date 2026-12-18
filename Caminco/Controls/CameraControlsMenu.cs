using Caminco.Services;

namespace Caminco.Controls
{
    /// <summary>
    /// ปุ่มเมนู (⋮) มุมขวาบนของหน้ากล้อง — เปิด/ปิดแถบซูมและแถบปรับแสง จำค่าไว้ใช้ทั้งหน้าถ่ายรูปและหน้าสแกน
    /// </summary>
    public static class CameraControlsMenu
    {
        /// <summary>ตั้งแถบตามค่าที่จำไว้ แล้วคืนปุ่มเมนูสำหรับวางมุมขวาบนของ Grid หลักของหน้า</summary>
        public static Button Create(ZoomSlider zoom, ExposureSlider exposure)
        {
            zoom.Enabled = AppSettings.ShowZoomControl;
            exposure.Enabled = AppSettings.ShowExposureControl;

            var button = new Button
            {
                WidthRequest = 48,
                HeightRequest = 48,
                Padding = 0,
                Background = Colors.Transparent,
                ImageSource = new FontImageSource { FontFamily = "Material", Glyph = "\ue5d4", Color = Colors.White, Size = 26 }, // more_vert
                HorizontalOptions = LayoutOptions.End,
                VerticalOptions = LayoutOptions.Start,
                Margin = new Thickness(0, 30, 4, 0) // แนวเดียวกับแถบหัวของหน้ากล้อง
            };
            SemanticProperties.SetDescription(button, "เมนูกล้อง");
            button.Command = new Command(async () =>
            {
                // async void ผ่าน Command: exception ที่หลุดจะทำให้แอปเด้ง
                try
                {
                    await ShowAsync(button, zoom, exposure);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"camera menu failed: {ex}");
                }
            });
            return button;
        }

        private static async Task ShowAsync(Button button, ZoomSlider zoom, ExposureSlider exposure)
        {
            if (CameraStallWatchdog.FindPage(button) is not { } page)
                return;

            var zoomItem = zoom.Enabled ? "ซ่อนแถบซูม" : "แสดงแถบซูม";
            var exposureItem = exposure.Enabled ? "ซ่อนแถบปรับแสง" : "แสดงแถบปรับแสง";
            var choice = await page.DisplayActionSheetAsync("เครื่องมือกล้อง", "ยกเลิก", null, zoomItem, exposureItem);

            if (choice == zoomItem)
                AppSettings.ShowZoomControl = zoom.Enabled = !zoom.Enabled;
            else if (choice == exposureItem)
                AppSettings.ShowExposureControl = exposure.Enabled = !exposure.Enabled;
        }
    }
}
