using Caminco.Controls;
using Caminco.Services;

namespace Caminco.Views
{
    /// <summary>
    /// ดูรูปเต็มจอ — บีบ/ถ่างสองนิ้วเพื่อซูม, ลากเพื่อเลื่อน, แตะสองครั้งเพื่อซูม/กลับขนาดเดิม
    /// (ใช้ <see cref="CropOverlay"/> แบบปิดกรอบครอบตัด เหมือนการซูมในหน้าแก้ไขรูป)
    /// </summary>
    public class PhotoViewerPage : ContentPage
    {
        private readonly CropOverlay zoomOverlay;
        private bool closing;

        public PhotoViewerPage(string path, Func<Task>? share = null)
        {
            NavigationPage.SetHasNavigationBar(this, false);
            BackgroundColor = Colors.Black;

            var overlay = (Color)Application.Current!.Resources["CameraOverlay"];

            var image = new Image { Source = ImageSource.FromFile(path), Aspect = Aspect.AspectFit };
            // กรอบซูมต้องรู้ขนาดรูปเพื่อคำนวณตำแหน่งรูปแบบ AspectFit
            var (width, height) = PhotoStore.GetDisplaySize(path);
            zoomOverlay = new CropOverlay { CropEnabled = false, ZoomTarget = image, ImageSize = new Size(width, height) };
            var imageArea = new Grid
            {
                IsClippedToBounds = true,
                Children = { image, zoomOverlay }
            };
            Grid.SetRow(imageArea, 1);

            var close = CreateIconButton("\ue5cd", "ปิด", async () => await CloseAsync());
            var bar = new Grid
            {
                ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
                Padding = new Thickness(8, 6),
                Margin = new Thickness(0, 30, 0, 0),
                BackgroundColor = overlay,
                Children = { close }
            };
            if (share != null)
            {
                var shareButton = CreateIconButton("\ue80d", "แชร์", async () => await share());
                Grid.SetColumn(shareButton, 2);
                bar.Children.Add(shareButton);
            }

            var hint = new Label
            {
                Text = "บีบนิ้วหรือแตะสองครั้งเพื่อซูม",
                TextColor = Color.FromArgb("#B3FFFFFF"),
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 8, 0, 38)
            };
            Grid.SetRow(hint, 2);

            Content = new Grid
            {
                RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
                Children = { bar, imageArea, hint }
            };
        }

        protected override bool OnBackButtonPressed()
        {
            // ซูมอยู่: ย้อนกลับ = กลับขนาดเดิมก่อน
            if (zoomOverlay.IsZoomed)
                zoomOverlay.ResetZoom();
            else
                _ = CloseAsync();
            return true;
        }

        private async Task CloseAsync()
        {
            if (closing)
                return;
            closing = true;
            await Navigation.PopModalAsync(animated: true);
        }

        private static Button CreateIconButton(string glyph, string text, Action action) => new()
        {
            Text = text,
            FontSize = 14,
            TextColor = Colors.White,
            Background = Colors.Transparent,
            ImageSource = new FontImageSource { FontFamily = "Material", Glyph = glyph, Color = Colors.White, Size = 24 },
            Padding = new Thickness(8, 0),
            Command = new Command(action)
        };
    }
}
