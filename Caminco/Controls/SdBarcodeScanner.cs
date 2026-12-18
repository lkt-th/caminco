using BarcodeScanning;
using Caminco.Services;
using System.Windows.Input;

namespace Caminco.Controls
{
    /// <summary>
    /// กล้องสแกน barcode แบบเต็มจอ (นำมาจาก SdBarcodeScanner ของแอพ SDA)
    /// สแกนเจอ 1 ครั้งแล้วปิดกล้อง แจ้งผลผ่าน <see cref="Detected"/> — มีปุ่มเปิด/ปิดแฟลช และป้อนด้วยตนเอง
    /// </summary>
    public class SdBarcodeScanner : ContentView
    {
        public event EventHandler<ScanResult>? Detected;

        private readonly CameraView camera;
        private readonly Button manualButton;
        private readonly Button torchButton;
        private readonly CameraStallWatchdog watchdog;
        private readonly ZoomSlider zoomSlider = new();
        private readonly PreviewZoomBridge zoomBridge = new();
        private readonly ExposureSlider exposureSlider = new();
        private bool detected;

        public static readonly BindableProperty CaptionMessageProperty = BindableProperty.Create(nameof(CaptionMessage), typeof(string), typeof(SdBarcodeScanner), defaultValue: "หรือป้อนข้อมูลด้วยตนเอง");
        public static readonly BindableProperty AllowManualInputProperty = BindableProperty.Create(nameof(AllowManualInput), typeof(bool), typeof(SdBarcodeScanner), defaultValue: true,
            propertyChanged: (b, _, n) => ((SdBarcodeScanner)b).UpdateManualButton((bool)n));

        public string CaptionMessage { get => (string)GetValue(CaptionMessageProperty); set => SetValue(CaptionMessageProperty, value); }
        public bool AllowManualInput { get => (bool)GetValue(AllowManualInputProperty); set => SetValue(AllowManualInputProperty, value); }

        /// <summary>รูปแบบ barcode ที่อ่าน — null = ทุกแบบ</summary>
        public BarcodeFormats? Symbologies
        {
            set
            {
                if (value.HasValue)
                    camera.BarcodeSymbologies = value.Value;
            }
        }

        public bool TorchOn { get => camera.TorchOn; set { camera.TorchOn = value; UpdateTorchIcon(); } }

        public ICommand TorchCommand => new Command(() =>
        {
            camera.TorchOn = !camera.TorchOn;
            UpdateTorchIcon();
        });

        private void UpdateTorchIcon()
            => torchButton.ImageSource = new FontImageSource { FontFamily = "Material", Glyph = camera.TorchOn ? "\ue3e7" : "\ue3e6", Color = Colors.White, Size = 26 };

        public ICommand ManualInputCommand => new Command(async () =>
        {
            var page = CameraStallWatchdog.FindPage(this);
            if (page == null || detected)
                return;

            camera.CameraEnabled = false;
            try
            {
                var result = await page.DisplayPromptAsync("ป้อนข้อมูลด้วยตนเอง", "กรุณาป้อนข้อมูลที่ต้องการสแกน", "ตกลง", "ยกเลิก", "ตัวอย่าง: 12345678");
                if (!string.IsNullOrWhiteSpace(result))
                {
                    Publish(ScanResult.Manual(result.Trim()));
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"manual input failed: {ex}");
            }

            if (!detected)
            {
                camera.CameraEnabled = true;
                watchdog.Reset();
            }
        });

        public SdBarcodeScanner()
        {
            manualButton = CreateCommandButton("\ue312", "ป้อนด้วยตนเอง", ManualInputCommand);   // keyboard
            torchButton = CreateCommandButton("\ue3e6", "แฟลช", TorchCommand);                     // flash_off
            camera = new CameraView
            {
                VibrationOnDetected = true,
                CaptureQuality = CaptureQuality.Highest,
                CameraEnabled = false,
                AimMode = true,
                TapToFocusEnabled = true,
                ViewfinderMode = true
            };
            camera.OnDetectionFinished += OnDetectionFinished;
            // ซูม: ผ่าน CameraX controller ของไลบรารีโดยตรง (ดู PreviewZoomBridge) — รวมการบีบนิ้ว
            zoomBridge.Changed += (ratio, min, max) => zoomSlider.Update(ratio, min, max);
            zoomSlider.ZoomRequested += (_, ratio) => zoomBridge.SetZoomRatio(ratio);
            // ปรับแสง: แถบแนวตั้งชิดขวา (ถ้ากล้องรองรับ)
            zoomBridge.ExposureChanged += (index, min, max, step) => exposureSlider.Update(index, min, max, step);
            exposureSlider.IndexRequested += (_, index) => zoomBridge.SetExposureIndex(index);

            Content = CreateView();

            // ไลบรารีกล้องไม่แจ้งเมื่อกล้องค้าง (service กล้องของเครื่องล่ม ภาพขาว) — ดูจากเฟรมที่หยุดมาแทน
            watchdog = new CameraStallWatchdog(this, () => camera is { CameraEnabled: true, PauseScanning: false });
            watchdog.Stalled += OnCameraStalled;
            watchdog.ReturnedToTop += async (_, _) =>
            {
                try { await RestartCameraAsync(); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            };
            Loaded += (_, _) => watchdog.Start(Dispatcher);
            Unloaded += (_, _) =>
            {
                watchdog.Stop();
                zoomBridge.Detach();
            };
        }

        /// <summary>เปิดกล้อง (เรียกใน OnAppearing หลังได้สิทธิ์กล้องแล้ว)</summary>
        public void Start()
        {
            detected = false;
            camera.CameraEnabled = true;
            watchdog.Reset();
            AttachZoom(0);
        }

        /// <summary>ติดตามซูมของกล้อง — ไลบรารีสร้าง PreviewView/controller หลังเปิดกล้อง จึงลองซ้ำจนเจอ</summary>
        private void AttachZoom(int attempt)
        {
            if (zoomBridge.TryAttach(camera.Handler?.PlatformView) || attempt >= 20)
                return;
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(250), () => AttachZoom(attempt + 1));
        }

        /// <summary>ปิดกล้อง (เรียกใน OnDisappearing)</summary>
        public void Stop()
        {
            camera.TorchOn = false;
            UpdateTorchIcon();
            camera.CameraEnabled = false;
        }

        private void OnDetectionFinished(object? sender, OnDetectionFinishedEventArg e)
        {
            // ทุกเฟรมที่วิเคราะห์ (รวมเฟรมที่ไม่เจอ barcode) = กล้องยังส่งภาพอยู่
            watchdog.Feed();
            if (detected)
                return;

            var barcode = e.BarcodeResults.FirstOrDefault(b => !string.IsNullOrEmpty(b.DisplayValue));
            if (barcode == null)
                return;

            camera.CameraEnabled = false;
            Publish(new ScanResult(barcode.DisplayValue, BarcodeFormatMap.ToZxingName(barcode.BarcodeFormat), barcode.RawBytes, false));
        }

        private void Publish(ScanResult result)
        {
            // แจ้งผลครั้งเดียว (กันเฟรมถัดไป/ป้อนเองพร้อมกัน)
            if (detected)
                return;
            detected = true;
            Detected?.Invoke(this, result);
        }

        private async Task RestartCameraAsync()
        {
            if (detected || !camera.CameraEnabled)
                return;

            camera.CameraEnabled = false;
            await Task.Delay(300);
            camera.CameraEnabled = true;
            watchdog.Reset();
        }

        private async void OnCameraStalled(object? sender, EventArgs e)
        {
            // async void: exception ที่หลุดจากตรงนี้จะทำให้แอปเด้ง
            try
            {
                var hint = AllowManualInput ? "หรือกด \"ป้อนด้วยตนเอง\" เพื่อพิมพ์ข้อมูลแทน" : null;
                if (await CameraStallWatchdog.ShowStalledAlertAsync(this, hint))
                    await RestartCameraAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"camera stall handling failed: {ex}");
            }
        }

        /// <summary>ซ่อนปุ่มป้อนเอง แล้วให้ปุ่มแฟลชเต็มความกว้าง</summary>
        private void UpdateManualButton(bool visible)
        {
            manualButton.IsVisible = visible;
            Grid.SetColumnSpan(torchButton, visible ? 1 : 2);
        }

        private static Button CreateCommandButton(string glyph, string text, ICommand command) => new()
        {
            Text = text,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.End,
            TextColor = Colors.White,
            Background = Colors.Transparent,
            FontSize = 14,
            ImageSource = new FontImageSource { FontFamily = "Material", Glyph = glyph, Color = Colors.White, Size = 26 },
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Top, 4),
            Command = command
        };

        private Grid CreateView()
        {
            Label label = new()
            {
                Text = "วางจุดแดงให้ตรง Barcode",
                HorizontalTextAlignment = TextAlignment.Center,
                TextColor = Colors.White,
                FontSize = 16
            };
            Label labelDesc = new()
            {
                HorizontalTextAlignment = TextAlignment.Center,
                TextColor = Color.FromArgb("#E1E1E1"),
                FontSize = 14
            };
            labelDesc.SetBinding(Label.TextProperty, static (SdBarcodeScanner s) => s.CaptionMessage, source: this);
            Grid.SetRow(label, 0);
            Grid.SetRow(labelDesc, 1);
            Grid header = new()
            {
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Start,
                BackgroundColor = Color.FromArgb("#99000000"),
                Padding = new Thickness(16, 14),
                Margin = new Thickness(0, 30, 0, 0),
                RowDefinitions =
                {
                    new RowDefinition { Height = GridLength.Auto },
                    new RowDefinition { Height = GridLength.Auto }
                },
                Children = { label, labelDesc }
            };

            Grid.SetColumn(torchButton, 0);
            Grid.SetColumn(manualButton, 1);
            Grid gridCommand = new()
            {
                HorizontalOptions = LayoutOptions.Fill,
                Padding = new Thickness(0, 10),
                BackgroundColor = Color.FromArgb("#99000000"),
                ColumnSpacing = 10,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Star }
                },
                Children = { torchButton, manualButton }
            };

            // แถบซูมกลางจอ อยู่เหนือแถบปุ่ม
            var bottomArea = new VerticalStackLayout
            {
                Spacing = 12,
                Margin = new Thickness(0, 0, 0, 30),
                VerticalOptions = LayoutOptions.End,
                Children = { zoomSlider, gridCommand }
            };

            var root = new Grid
            {
                BackgroundColor = Colors.Black,
                Children = { camera, header, bottomArea }
            };
            exposureSlider.AddTo(root);
            // ปุ่มเมนู: เปิด/ปิดแถบซูมและแถบปรับแสง
            root.Children.Add(CameraControlsMenu.Create(zoomSlider, exposureSlider));
            return root;
        }
    }
}
