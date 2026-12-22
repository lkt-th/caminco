using Caminco.Services;

namespace Caminco.Views
{
    /// <summary>
    /// หน้าตั้งค่าก่อน "Export เป็น PDF" จากหน้ารวมรูป: ชื่อไฟล์ ขนาดกระดาษ ขนาดไฟล์
    /// เปิดแบบ modal แล้วรอ <see cref="Result"/> — null = ยกเลิก; ค่าที่เลือกถูกจำไว้ใช้ครั้งหน้า
    /// </summary>
    public class PdfExportPage : ContentPage
    {
        private readonly TaskCompletionSource<PdfOptions?> result = new();
        private readonly Entry nameEntry;
        private readonly List<(PdfPageSize Size, Button Button)> sizeButtons = [];
        private readonly List<(PdfQuality Quality, Label Check)> qualityRows = [];
        private PdfPageSize pageSize = AppSettings.PdfPageSize;
        private PdfQuality quality = AppSettings.PdfQuality;
        private bool closing;

        /// <summary>ตัวเลือกที่ผู้ใช้ยืนยัน — null = ยกเลิก</summary>
        public Task<PdfOptions?> Result => result.Task;

        public PdfExportPage(ImageSource? firstPage, int pageCount)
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
                Text = "Export เป็น PDF",
                Style = (Style)resources["SectionTitle"],
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            };
            var header = new Grid
            {
                Padding = new Thickness(8, 10),
                Margin = new Thickness(0, 30, 0, 0),
                Children = { title, cancel }
            };

            // ===== ตัวอย่างหน้าแรก =====
            var preview = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                BackgroundColor = (Color)resources["PhotoBackdrop"],
                HeightRequest = 150,
                Content = new Grid
                {
                    Children =
                    {
                        new Image { Source = firstPage, Aspect = Aspect.AspectFit, Margin = new Thickness(8) },
                        new Border
                        {
                            StrokeThickness = 0,
                            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                            BackgroundColor = Color.FromArgb("#80000000"),
                            Padding = new Thickness(10, 4),
                            Margin = new Thickness(8),
                            HorizontalOptions = LayoutOptions.End,
                            VerticalOptions = LayoutOptions.End,
                            Content = new Label { Text = $"{pageCount} หน้า", TextColor = Colors.White, FontSize = 13 }
                        }
                    }
                }
            };

            // ===== ชื่อไฟล์ =====
            nameEntry = new Entry
            {
                Text = $"Caminco_{DateTime.Now:yyyyMMdd_HHmmss}",
                FontSize = 15,
                TextColor = (Color)resources["TextPrimary"],
                ClearButtonVisibility = ClearButtonVisibility.WhileEditing,
                ReturnType = ReturnType.Done,
                VerticalOptions = LayoutOptions.Center
            };
            // Enter = ปิดแป้นพิมพ์ (ไม่อย่างนั้นแป้นพิมพ์บังปุ่ม "สร้าง PDF")
            nameEntry.ReturnType = ReturnType.Done;
            nameEntry.Completed += async (_, _) =>
            {
                try { await nameEntry.HideSoftInputAsync(CancellationToken.None); } catch { }
                nameEntry.Unfocus();
            };
            var extension = new Label
            {
                Text = ".pdf",
                Style = (Style)resources["Caption"],
                FontSize = 15,
                VerticalOptions = LayoutOptions.Center
            };
            Grid.SetColumn(extension, 1);
            var nameCard = Card(new Grid
            {
                Padding = new Thickness(16, 4),
                ColumnSpacing = 4,
                ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
                Children = { nameEntry, extension }
            });

            // ===== ขนาดกระดาษ =====
            var sizeBar = new Grid { ColumnSpacing = 8 };
            foreach (var size in PdfPageSizes.All)
            {
                var button = new Button
                {
                    Text = size.DisplayName(),
                    FontSize = 15,
                    HeightRequest = 44,
                    CornerRadius = 22,
                    BorderWidth = 1,
                    Command = new Command(() => { pageSize = size; UpdateChoices(); })
                };
                sizeBar.ColumnDefinitions.Add(new(GridLength.Star));
                Grid.SetColumn(button, sizeButtons.Count);
                sizeBar.Children.Add(button);
                sizeButtons.Add((size, button));
            }
            var sizeHint = new Label
            {
                Text = "A4 / Letter: แนวตั้งหรือแนวนอนตามรูป มีขอบ · พอดีรูป: หน้าเท่ารูป ไม่มีขอบ",
                Style = (Style)resources["Caption"],
                Margin = new Thickness(4, 0)
            };

            // ===== ขนาดไฟล์ =====
            var qualityList = new VerticalStackLayout();
            foreach (var level in PdfQualities.All)
            {
                if (qualityList.Children.Count > 0)
                    qualityList.Children.Add(new BoxView { HeightRequest = 1, Margin = new Thickness(16, 0), Color = (Color)resources["SurfaceStroke"] });
                qualityList.Children.Add(QualityRow(level, resources));
            }

            // ===== ปุ่มสร้าง =====
            var create = new Button
            {
                Text = "สร้าง PDF",
                Style = (Style)resources["PrimaryButton"],
                HeightRequest = 52,
                ImageSource = new FontImageSource { FontFamily = "Material", Glyph = "\ue415", Color = Colors.White, Size = 22 },
                Command = new Command(async () => await CloseAsync(new PdfOptions(quality, pageSize, PhotoStore.SafeFileName(nameEntry.Text))))
            };
            var bottom = new Border
            {
                BackgroundColor = (Color)resources["Surface"],
                StrokeThickness = 0,
                Padding = new Thickness(16, 12, 16, 40),
                Content = create
            };
            Grid.SetRow(bottom, 2);

            var scroll = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(16, 4, 16, 16),
                    Spacing = 8,
                    Children =
                    {
                        preview,
                        SectionHeader("ชื่อไฟล์"), nameCard,
                        SectionHeader("ขนาดกระดาษ"), sizeBar, sizeHint,
                        SectionHeader("ขนาดไฟล์"), Card(qualityList),
                    }
                }
            };
            Grid.SetRow(scroll, 1);

            Content = new Grid
            {
                RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
                Children = { header, scroll, bottom }
            };
            UpdateChoices();
        }

        private Grid QualityRow(PdfQuality level, ResourceDictionary resources)
        {
            var (maxSize, _) = level.Parameters();
            var check = new Label
            {
                FontFamily = "Material",
                Text = "\ue86c", // check_circle
                FontSize = 24,
                TextColor = (Color)resources["Primary"],
                VerticalOptions = LayoutOptions.Center
            };
            var texts = new VerticalStackLayout
            {
                Spacing = 0,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = level.DisplayName() + (level == PdfQuality.Standard ? " (แนะนำ)" : ""), FontSize = 15, TextColor = (Color)resources["TextPrimary"] },
                    new Label
                    {
                        Text = level switch
                        {
                            PdfQuality.Original => "ไม่ย่อรูป คมที่สุด ไฟล์ใหญ่ที่สุด",
                            PdfQuality.Small => $"ย่อเหลือด้านยาว {maxSize}px สำหรับส่งทางแชท/อีเมล",
                            _ => $"ย่อเหลือด้านยาว {maxSize}px อ่านเอกสารได้ชัด ไฟล์เล็กลงมาก",
                        },
                        Style = (Style)resources["Caption"]
                    }
                }
            };
            // วงกลมเลือกอยู่หน้าชื่อ (แบบ radio)
            Grid.SetColumn(texts, 1);
            var row = new Grid
            {
                Padding = new Thickness(16, 12),
                ColumnSpacing = 12,
                ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
                Children = { check, texts }
            };
            row.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => { quality = level; UpdateChoices(); }) });
            qualityRows.Add((level, check));
            return row;
        }

        private void UpdateChoices()
        {
            var resources = Application.Current!.Resources;
            foreach (var (size, button) in sizeButtons)
            {
                var selected = size == pageSize;
                button.Background = selected ? (Color)resources["Primary"] : (Color)resources["Surface"];
                button.TextColor = selected ? Colors.White : (Color)resources["TextPrimary"];
                button.BorderColor = selected ? (Color)resources["Primary"] : (Color)resources["SurfaceStroke"];
            }
            foreach (var (level, check) in qualityRows)
            {
                var selected = level == quality;
                check.Text = selected ? "\ue86c" : "\ue836"; // check_circle / radio_button_unchecked
                check.TextColor = selected ? (Color)resources["Primary"] : (Color)resources["TextMuted"];
            }
        }

        private async Task CloseAsync(PdfOptions? options)
        {
            if (closing)
                return;
            closing = true;
            if (options != null)
            {
                // จำไว้ใช้ครั้งหน้า (และเป็นค่าเริ่มต้นของแอพอื่นที่ขอ PDF ผ่าน Intent)
                AppSettings.PdfPageSize = options.PageSize;
                AppSettings.PdfQuality = options.Quality;
            }
            result.TrySetResult(options);
            try
            {
                await Navigation.PopModalAsync(animated: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"close pdf export failed: {ex}");
            }
        }

        protected override bool OnBackButtonPressed()
        {
            _ = CloseAsync(null);
            return true;
        }

        private static Border Card(View content) => new()
        {
            Style = (Style)Application.Current!.Resources["Card"],
            Padding = 0,
            Content = content
        };

        private static Label SectionHeader(string text) => new()
        {
            Text = text,
            Style = (Style)Application.Current!.Resources["Overline"],
            Margin = new Thickness(4, 8, 0, 0)
        };
    }
}
