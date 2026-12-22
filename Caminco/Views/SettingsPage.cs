using Caminco.Controls;
using Caminco.Services;

namespace Caminco.Views
{
    /// <summary>หน้าตั้งค่า: แก้ไขรูปหลังถ่าย, ความละเอียดภาพถ่าย</summary>
    public class SettingsPage : ContentPage
    {
        private readonly Label resolutionValue;
        private IReadOnlyList<CameraSize> sizes = [];

        public SettingsPage()
        {
            Title = "ตั้งค่า";
            BackgroundColor = (Color)Application.Current!.Resources["PageBackground"];

            // แก้ไขรูปหลังถ่าย
            var editSwitch = CreateSwitch(AppSettings.EditAfterCapture, value => AppSettings.EditAfterCapture = value);
            var editRow = CreateRow("\ue3c9", "แก้ไขรูปหลังถ่าย", "หมุน ครอบตัด และใส่ฟิลเตอร์เอกสารก่อนบันทึก/ส่งให้แอพที่เรียก", editSwitch);
            editRow.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => editSwitch.IsToggled = !editSwitch.IsToggled) });

            // บันทึกลงคลังภาพอัตโนมัติ
            var autoSaveSwitch = CreateSwitch(AppSettings.AutoSaveToGallery, value => AppSettings.AutoSaveToGallery = value);
            var autoSaveRow = CreateRow("\ue413", "บันทึกลงคลังภาพอัตโนมัติ", "เก็บสำเนารูปที่ถ่ายไว้ใน Pictures/Caminco ทันที ลบประวัติแล้วรูปในคลังภาพยังอยู่", autoSaveSwitch);
            autoSaveRow.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => autoSaveSwitch.IsToggled = !autoSaveSwitch.IsToggled) });

            // ความละเอียดภาพ
            resolutionValue = new Label { FontSize = 14, TextColor = (Color)Application.Current.Resources["PrimaryDark"], VerticalOptions = LayoutOptions.Center };
            var resolutionRow = CreateRow("\ue433", "ความละเอียดภาพถ่าย", "เลือกได้ตามที่กล้องของเครื่องรองรับ", resolutionValue);
            resolutionRow.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await PickResolutionAsync()) });

            var version = new Label
            {
                Text = $"Caminco {AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})",
                Style = (Style)Application.Current.Resources["Caption"],
                HorizontalOptions = LayoutOptions.Center,
                Margin = new Thickness(0, 16)
            };

            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(16),
                    Spacing = 8,
                    Children =
                    {
                        SectionHeader("รูปถ่าย"),
                        new Border
                        {
                            Style = (Style)Application.Current.Resources["Card"],
                            Padding = 0,
                            Content = new VerticalStackLayout
                            {
                                Children = { editRow, Divider(), autoSaveRow, Divider(), resolutionRow }
                            }
                        },
                        version
                    }
                }
            };
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
#if ANDROID
            if (sizes.Count == 0)
                sizes = SdCameraHandler.GetSupportedCaptureSizes(Platform.AppContext);
#endif
            UpdateResolutionText();
        }

        private void UpdateResolutionText()
        {
            var current = AppSettings.PhotoSize;
            resolutionValue.Text = current is { } size ? $"{Math.Round(size.Megapixels):0} MP" : "อัตโนมัติ";
        }

        private async Task PickResolutionAsync()
        {
            if (sizes.Count == 0)
            {
                await DisplayAlertAsync("ความละเอียดภาพถ่าย", "อ่านความละเอียดที่กล้องรองรับไม่ได้ — ใช้ค่าอัตโนมัติ", "ตกลง");
                return;
            }

            const string auto = "อัตโนมัติ (แนะนำ)";
            var options = new[] { auto }.Concat(sizes.Select(Describe)).ToArray();
            var choice = await DisplayActionSheetAsync("ความละเอียดภาพถ่าย", "ยกเลิก", null, options);
            if (choice == null || choice == "ยกเลิก")
                return;

            AppSettings.PhotoSize = choice == auto ? null : sizes.FirstOrDefault(s => Describe(s) == choice);
            UpdateResolutionText();
        }

        private static Switch CreateSwitch(bool value, Action<bool> changed)
        {
            var toggle = new Switch
            {
                IsToggled = value,
                OnColor = (Color)Application.Current!.Resources["Primary"],
                ThumbColor = Colors.White,
                VerticalOptions = LayoutOptions.Center
            };
            toggle.Toggled += (_, e) => changed(e.Value);
            return toggle;
        }

        private static string Describe(CameraSize size) => $"{Math.Round(size.Megapixels):0} MP ({size.Width}×{size.Height})";

        private static Grid CreateRow(string glyph, string title, string detail, View accessory)
        {
            var chip = new Border
            {
                Style = (Style)Application.Current!.Resources["IconChip"],
                WidthRequest = 40,
                HeightRequest = 40,
                Content = new Label { Style = (Style)Application.Current.Resources["Icon"], Text = glyph, FontSize = 22 }
            };
            var texts = new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.Center,
                Spacing = 0,
                Children =
                {
                    new Label { Text = title, FontSize = 15, TextColor = (Color)Application.Current.Resources["TextPrimary"] },
                    new Label { Text = detail, Style = (Style)Application.Current.Resources["Caption"] }
                }
            };
            Grid.SetColumn(texts, 1);
            Grid.SetColumn(accessory, 2);
            return new Grid
            {
                Padding = new Thickness(16, 14),
                ColumnSpacing = 12,
                ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
                Children = { chip, texts, accessory }
            };
        }

        private static BoxView Divider() => new()
        {
            HeightRequest = 1,
            Margin = new Thickness(68, 0, 0, 0),
            Color = (Color)Application.Current!.Resources["SurfaceStroke"]
        };

        private static Label SectionHeader(string text) => new()
        {
            Text = text,
            Style = (Style)Application.Current!.Resources["Overline"],
            Margin = new Thickness(4, 4, 0, 0)
        };
    }
}
