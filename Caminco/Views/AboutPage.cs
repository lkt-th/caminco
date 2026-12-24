namespace Caminco.Views
{
    /// <summary>หน้าเกี่ยวกับ: โลโก้ เวอร์ชัน ข้อมูลแอพ และเครดิตไลบรารี/ฟอนต์ที่ใช้ (แตะเพื่อเปิดหน้าเว็บ)</summary>
    public class AboutPage : ContentPage
    {
        private const string Developer = "Inisis Company Limited";

        /// <summary>ไลบรารี ฟอนต์ และไอคอนที่แอพใช้ — เพิ่ม/เอาแพ็กเกจออกแล้วต้องแก้รายการนี้ด้วย</summary>
        private static readonly (string Name, string Author, string License, string Url)[] Credits =
        [
            (".NET MAUI", "Microsoft", "MIT", "https://github.com/dotnet/maui"),
            ("BarcodeScanning.Native.Maui", "Alen Friščić", "MIT", "https://github.com/afriscic/BarcodeScanning.Native.Maui"),
            ("ML Kit Barcode Scanning", "Google", "ML Kit Terms of Service", "https://developers.google.com/ml-kit/terms"),
            ("AndroidX CameraX", "Google / The Android Open Source Project", "Apache License 2.0", "https://developer.android.com/jetpack/androidx/releases/camera"),
            ("Google Play In-App Updates", "Google", "Play Core SDK Terms of Service", "https://developer.android.com/guide/playcore/license"),
            ("Material Icons (Round)", "Google", "Apache License 2.0", "https://github.com/google/material-design-icons"),
            ("ฟอนต์ Prompt", "Cadson Demak", "SIL Open Font License 1.1", "https://fonts.google.com/specimen/Prompt"),
        ];

        public AboutPage()
        {
            var resources = Application.Current!.Resources;
            Title = "เกี่ยวกับ";
            BackgroundColor = (Color)resources["PageBackground"];

            // ===== โลโก้ + ชื่อ + เวอร์ชัน =====
            var logo = new Border
            {
                WidthRequest = 96,
                HeightRequest = 96,
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 },
                HorizontalOptions = LayoutOptions.Center,
                Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.18f, Radius = 12, Offset = new Point(0, 4) },
                Content = new Image { Source = "about_logo.png", Aspect = Aspect.AspectFill }
            };
            var hero = new VerticalStackLayout
            {
                Spacing = 4,
                Padding = new Thickness(0, 24, 0, 8),
                Children =
                {
                    logo,
                    new Label
                    {
                        Text = AppInfo.Current.Name,
                        Style = (Style)resources["SectionTitle"],
                        FontSize = 24,
                        HorizontalOptions = LayoutOptions.Center,
                        Margin = new Thickness(0, 12, 0, 0)
                    },
                    new Label
                    {
                        Text = $"เวอร์ชัน {AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})",
                        Style = (Style)resources["Caption"],
                        HorizontalOptions = LayoutOptions.Center
                    },
                    new Label
                    {
                        Text = "สแกน Barcode / QR Code และถ่ายรูปเอกสาร\nพร้อมฟิลเตอร์เอกสาร และรวมรูปเป็น PDF",
                        FontSize = 14,
                        TextColor = (Color)resources["TextSecondary"],
                        HorizontalTextAlignment = TextAlignment.Center,
                        HorizontalOptions = LayoutOptions.Center,
                        Margin = new Thickness(24, 8, 24, 0)
                    }
                }
            };

            // ===== ข้อมูลแอพ =====
            var info = Card(new VerticalStackLayout
            {
                Children =
                {
                    InfoRow("\ue7ee", "ผู้พัฒนา", Developer),       // corporate_fare
                    Divider(),
                    InfoRow("\ue88e", "เวอร์ชัน", $"{AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})"), // info
                    Divider(),
                    InfoRow("\ue86f", "แพ็กเกจ", AppInfo.Current.PackageName), // code
                }
            });

            // ===== เครดิต =====
            var credits = new VerticalStackLayout();
            foreach (var credit in Credits)
            {
                if (credits.Children.Count > 0)
                    credits.Children.Add(Divider());
                credits.Children.Add(CreditRow(credit.Name, credit.Author, credit.License, credit.Url));
            }

            var footer = new Label
            {
                Text = $"© {DateTime.Now.Year} {Developer}\nขอขอบคุณผู้พัฒนาโอเพนซอร์สทุกท่าน",
                Style = (Style)resources["Caption"],
                HorizontalTextAlignment = TextAlignment.Center,
                HorizontalOptions = LayoutOptions.Center,
                Margin = new Thickness(0, 16, 0, 24)
            };

            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(16, 0, 16, 16),
                    Spacing = 8,
                    Children =
                    {
                        hero,
                        SectionHeader("ข้อมูลแอพ"), info,
                        SectionHeader("เครดิต"),
                        new Label
                        {
                            Text = "Caminco สร้างด้วยซอฟต์แวร์โอเพนซอร์สและบริการเหล่านี้ แตะเพื่อดูรายละเอียดและสัญญาอนุญาต",
                            Style = (Style)resources["Caption"],
                            Margin = new Thickness(4, 0)
                        },
                        Card(credits),
                        footer
                    }
                }
            };
        }

        private static Grid InfoRow(string glyph, string title, string value)
        {
            var resources = Application.Current!.Resources;
            var icon = IconChip(glyph);
            var name = new Label { Text = title, FontSize = 15, TextColor = (Color)resources["TextPrimary"], VerticalOptions = LayoutOptions.Center };
            var text = new Label
            {
                Text = value,
                FontSize = 14,
                TextColor = (Color)resources["TextSecondary"],
                HorizontalTextAlignment = TextAlignment.End,
                VerticalOptions = LayoutOptions.Center
            };
            Grid.SetColumn(name, 1);
            Grid.SetColumn(text, 2);
            return new Grid
            {
                Padding = new Thickness(16, 12),
                ColumnSpacing = 12,
                ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
                Children = { icon, name, text }
            };
        }

        private static Grid CreditRow(string name, string author, string license, string url)
        {
            var resources = Application.Current!.Resources;
            var texts = new VerticalStackLayout
            {
                Spacing = 0,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = name, FontSize = 15, TextColor = (Color)resources["TextPrimary"] },
                    new Label { Text = author, Style = (Style)resources["Caption"] },
                    new Label { Text = license, FontSize = 12, TextColor = (Color)resources["PrimaryDark"] }
                }
            };
            var open = new Label
            {
                FontFamily = "Material",
                Text = "\ue89e", // open_in_new
                FontSize = 20,
                TextColor = (Color)resources["TextMuted"],
                VerticalOptions = LayoutOptions.Center
            };
            Grid.SetColumn(open, 1);
            var row = new Grid
            {
                Padding = new Thickness(16, 12),
                ColumnSpacing = 12,
                ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
                Children = { texts, open }
            };
            SemanticProperties.SetDescription(row, $"{name} โดย {author}, {license}");
            row.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await OpenAsync(url)) });
            return row;
        }

        private static async Task OpenAsync(string url)
        {
            // async void ผ่าน Command: exception ที่หลุดจะทำให้แอปเด้ง
            try
            {
                await Browser.Default.OpenAsync(url, BrowserLaunchMode.SystemPreferred);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"open {url} failed: {ex}");
            }
        }

        private static Border IconChip(string glyph) => new()
        {
            Style = (Style)Application.Current!.Resources["IconChip"],
            WidthRequest = 36,
            HeightRequest = 36,
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Style = (Style)Application.Current.Resources["Icon"], Text = glyph, FontSize = 20 }
        };

        private static Border Card(View content) => new()
        {
            Style = (Style)Application.Current!.Resources["Card"],
            Padding = 0,
            Content = content
        };

        private static BoxView Divider() => new()
        {
            HeightRequest = 1,
            Margin = new Thickness(16, 0),
            Color = (Color)Application.Current!.Resources["SurfaceStroke"]
        };

        private static Label SectionHeader(string text) => new()
        {
            Text = text,
            Style = (Style)Application.Current!.Resources["Overline"],
            Margin = new Thickness(4, 8, 0, 0)
        };
    }
}
