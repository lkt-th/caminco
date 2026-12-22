using Caminco.Services;

namespace Caminco.Views
{
    /// <summary>
    /// "Export เป็น PDF" จากหน้าหลัก: เลือกรูปถ่ายในประวัติ (ลำดับที่แตะ = ลำดับหน้า) แล้วเปิด <see cref="PdfExportPage"/>
    /// เปิดแบบ modal แล้วรอ <see cref="Result"/> — null = ยกเลิก
    /// </summary>
    public class HistoryPhotoPickerPage : ContentPage
    {
        private const int Columns = 3;
        private const double Spacing = 8;

        private readonly TaskCompletionSource<(IReadOnlyList<ScanHistoryItem> Photos, PdfOptions Options)?> result = new();
        private readonly List<Tile> tiles = [];
        private readonly List<ScanHistoryItem> selected = [];
        private readonly Grid grid;
        private readonly Button selectAllButton;
        private readonly Button nextButton;
        private readonly Label countLabel;
        private bool closing;

        public Task<(IReadOnlyList<ScanHistoryItem> Photos, PdfOptions Options)?> Result => result.Task;

        /// <param name="photos">รูปในประวัติ เรียงใหม่สุดก่อน (เหมือนหน้าหลัก)</param>
        public HistoryPhotoPickerPage(IReadOnlyList<ScanHistoryItem> photos)
        {
            var resources = Application.Current!.Resources;
            BackgroundColor = (Color)resources["PageBackground"];
            Shell.SetNavBarIsVisible(this, false);

            // ===== หัว =====
            var cancel = new Button
            {
                Text = "ยกเลิก",
                FontSize = 15,
                TextColor = (Color)resources["PrimaryDark"],
                Background = Colors.Transparent,
                Padding = new Thickness(8, 0),
                HorizontalOptions = LayoutOptions.Start,
                Command = new Command(async () => await CloseAsync(null))
            };
            var title = new Label
            {
                Text = "เลือกรูปสำหรับ PDF",
                Style = (Style)resources["SectionTitle"],
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            };
            selectAllButton = new Button
            {
                FontSize = 15,
                TextColor = (Color)resources["PrimaryDark"],
                Background = Colors.Transparent,
                Padding = new Thickness(8, 0),
                HorizontalOptions = LayoutOptions.End,
                Command = new Command(ToggleAll)
            };
            var header = new Grid
            {
                Padding = new Thickness(8, 10),
                Margin = new Thickness(0, 30, 0, 0),
                Children = { title, cancel, selectAllButton }
            };
            var hint = new Label
            {
                Text = "แตะรูปตามลำดับหน้าที่ต้องการ",
                Style = (Style)resources["Caption"],
                HorizontalOptions = LayoutOptions.Center,
                Margin = new Thickness(0, 0, 0, 4)
            };

            // ===== ตารางรูป =====
            grid = new Grid { ColumnSpacing = Spacing, RowSpacing = Spacing, Padding = new Thickness(16, 4, 16, 16) };
            for (var c = 0; c < Columns; c++)
                grid.ColumnDefinitions.Add(new(GridLength.Star));
            for (var i = 0; i < photos.Count; i++)
            {
                if (i % Columns == 0)
                    grid.RowDefinitions.Add(new(GridLength.Auto));
                var tile = new Tile(photos[i], resources);
                tile.View.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => Toggle(tile)) });
                Grid.SetColumn(tile.View, i % Columns);
                Grid.SetRow(tile.View, i / Columns);
                grid.Children.Add(tile.View);
                tiles.Add(tile);
            }
            // ช่องสี่เหลี่ยม 3:4 ตามความกว้างคอลัมน์
            grid.SizeChanged += (_, _) =>
            {
                var width = (grid.Width - grid.Padding.HorizontalThickness - Spacing * (Columns - 1)) / Columns;
                if (width <= 0)
                    return;
                foreach (var tile in tiles)
                    tile.View.HeightRequest = width * 4 / 3;
            };

            // ===== ล่าง =====
            countLabel = new Label
            {
                Style = (Style)resources["Caption"],
                HorizontalOptions = LayoutOptions.Center
            };
            nextButton = new Button
            {
                Style = (Style)resources["PrimaryButton"],
                HeightRequest = 52,
                ImageSource = new FontImageSource { FontFamily = "Material", Glyph = "\ue415", Color = Colors.White, Size = 22 },
                Command = new Command(async () => await NextAsync())
            };
            var bottom = new Border
            {
                BackgroundColor = (Color)resources["Surface"],
                StrokeThickness = 0,
                Padding = new Thickness(16, 8, 16, 40),
                Content = new VerticalStackLayout { Spacing = 6, Children = { countLabel, nextButton } }
            };

            var top = new VerticalStackLayout { Children = { header, hint } };
            var scroll = new ScrollView { Content = grid };
            Grid.SetRow(scroll, 1);
            Grid.SetRow(bottom, 2);
            Content = new Grid
            {
                RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
                Children = { top, scroll, bottom }
            };
            UpdateSelection();
        }

        private void Toggle(Tile tile)
        {
            if (!selected.Remove(tile.Item))
                selected.Add(tile.Item);
            UpdateSelection();
        }

        /// <summary>เลือกทั้งหมด (เรียงตามเวลาที่ถ่าย เก่าสุดเป็นหน้าแรก) / ไม่เลือกเลย</summary>
        private void ToggleAll()
        {
            var all = selected.Count == tiles.Count;
            selected.Clear();
            if (!all)
                selected.AddRange(tiles.Select(t => t.Item).OrderBy(i => i.ScannedAt));
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            foreach (var tile in tiles)
                tile.SetOrder(selected.IndexOf(tile.Item) + 1);
            var count = selected.Count;
            nextButton.Text = count > 0 ? $"Export เป็น PDF ({count} หน้า)" : "Export เป็น PDF";
            nextButton.IsEnabled = count > 0;
            nextButton.Opacity = count > 0 ? 1 : 0.5;
            countLabel.Text = count > 0 ? $"เลือก {count} จาก {tiles.Count} รูป" : "ยังไม่ได้เลือกรูป";
            selectAllButton.Text = count == tiles.Count && count > 0 ? "ไม่เลือก" : "ทั้งหมด";
        }

        private async Task NextAsync()
        {
            // async void ผ่าน Command: exception ที่หลุดจะทำให้แอปเด้ง
            try
            {
                if (selected.Count == 0 || closing)
                    return;
                var page = new PdfExportPage(selected.Select(i => (ImageSource?)ImageSource.FromFile(i.PhotoPath)).ToList());
                await Navigation.PushModalAsync(page, animated: true);
                // ยกเลิกในหน้า export = กลับมาเลือกรูปต่อ
                if (await page.Result is { } options)
                    await CloseAsync((options.Arrange(selected.ToList()), options));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"pdf export failed: {ex}");
            }
        }

        private async Task CloseAsync((IReadOnlyList<ScanHistoryItem>, PdfOptions)? value)
        {
            if (closing)
                return;
            closing = true;
            result.TrySetResult(value);
            try
            {
                await Navigation.PopModalAsync(animated: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"close picker failed: {ex}");
            }
        }

        protected override bool OnBackButtonPressed()
        {
            _ = CloseAsync(null);
            return true;
        }

        /// <summary>ช่องรูปหนึ่งช่อง: รูป + กรอบเมื่อเลือก + เลขลำดับหน้า</summary>
        private sealed class Tile
        {
            private readonly Border frame;
            private readonly Border badge;
            private readonly Label number;
            private readonly Color selectedColor;

            public ScanHistoryItem Item { get; }
            public View View => frame;

            public Tile(ScanHistoryItem item, ResourceDictionary resources)
            {
                Item = item;
                selectedColor = (Color)resources["Primary"];
                number = new Label
                {
                    FontSize = 14,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Colors.White,
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center
                };
                badge = new Border
                {
                    WidthRequest = 30,
                    HeightRequest = 30,
                    StrokeThickness = 2,
                    Stroke = Colors.White,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.Ellipse(),
                    HorizontalOptions = LayoutOptions.End,
                    VerticalOptions = LayoutOptions.Start,
                    Margin = 6,
                    Content = number
                };
                frame = new Border
                {
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                    BackgroundColor = (Color)resources["PhotoBackdrop"],
                    Padding = 0,
                    Content = new Grid
                    {
                        Children =
                        {
                            new Image { Source = ImageSource.FromFile(item.PhotoPath), Aspect = Aspect.AspectFill },
                            badge
                        }
                    }
                };
                SemanticProperties.SetDescription(frame, $"รูป {item.ScannedAt:d MMM HH:mm}");
                SetOrder(0);
            }

            /// <param name="order">ลำดับหน้า 1.. หรือ 0 = ไม่ได้เลือก</param>
            public void SetOrder(int order)
            {
                var on = order > 0;
                number.Text = on ? order.ToString() : "";
                badge.BackgroundColor = on ? selectedColor : Color.FromRgba(0, 0, 0, 0.25);
                frame.Stroke = on ? selectedColor : Colors.Transparent;
                frame.StrokeThickness = on ? 4 : 0;
                frame.Opacity = on ? 1 : 0.85;
            }
        }
    }
}
