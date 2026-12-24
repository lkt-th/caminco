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
        private readonly Button aimButton;
        private readonly CameraStallWatchdog watchdog;
        private readonly ZoomSlider zoomSlider = new();
        private readonly PreviewZoomBridge zoomBridge = new();
        private readonly ExposureSlider exposureSlider = new();
        private readonly Label titleLabel = new()
        {
            HorizontalTextAlignment = TextAlignment.Center,
            TextColor = Colors.White,
            FontSize = 16
        };
        private bool detected;
        /// <summary>เท่าซูมที่ผู้ใช้ต้องการ (ค่าที่จำไว้ / ล่าสุดที่เลื่อนหรือบีบนิ้ว)</summary>
        private double wantedZoom = AppSettings.ScanZoom;
        /// <summary>กล้องเพิ่งเปิด/ถูกรีเซ็ตเป็น 1x — ต้องสั่ง <see cref="wantedZoom"/> อีกครั้งเมื่อมีเฟรมมา</summary>
        private bool zoomRestorePending = true;
        private (double Min, double Max) zoomRange;
        /// <summary>ปิดภาพกล้องไว้จนซูมถึงระดับที่จำไว้ — ไม่ให้เห็นภาพ 1x ก่อน (กล้องเปิดที่ 1x เสมอ)</summary>
        private readonly BoxView zoomCover = new() { Color = Colors.Black, InputTransparent = true, IsVisible = false };
        /// <summary>รอเฟรมที่ซูมแล้วขึ้นจอ หลังกล้องยืนยันผล</summary>
        private const int ZoomSettleMs = 100;
        /// <summary>เผยภาพแม้ซูมไม่สำเร็จ — ไม่ให้จอดำค้าง</summary>
        private const int ZoomCoverTimeoutMs = 1500;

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
            aimButton = CreateAimButton();
            camera = new CameraView
            {
                VibrationOnDetected = true,
                CaptureQuality = CaptureQuality.Highest,
                CameraEnabled = false,
                TapToFocusEnabled = true,
                ViewfinderMode = true
            };
            camera.OnDetectionFinished += OnDetectionFinished;
            // ซูม: ผ่าน CameraX controller ของไลบรารีโดยตรง (ดู PreviewZoomBridge) — รวมการบีบนิ้ว
            zoomBridge.Changed += OnZoomChanged;
            zoomSlider.ZoomRequested += (_, ratio) =>
            {
                wantedZoom = ratio;
                zoomBridge.SetZoomRatio(ratio);
            };
            // ปรับแสง: แถบแนวตั้งชิดขวา (ถ้ากล้องรองรับ)
            zoomBridge.ExposureChanged += (index, min, max, step) => exposureSlider.Update(index, min, max, step);
            exposureSlider.IndexRequested += (_, index) => zoomBridge.SetExposureIndex(index);

            Content = CreateView();
            ApplyAimMode(AppSettings.ScanAimMode);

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
            stopped = false;
            zoomRestorePending = true;
            CoverUntilZoomed();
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

        /// <summary>
        /// สถานะซูมจากกล้อง — CameraX รีเซ็ตเป็น 1x เองทุกครั้งที่กล้องปิด (รวมตอนพับแอพ)
        /// จึงไม่นับเป็นค่าที่ผู้ใช้เลือก แต่รอสั่งค่าเดิมกลับเมื่อกล้องทำงานอีกครั้ง
        /// </summary>
        private void OnZoomChanged(double ratio, double min, double max)
        {
            zoomRange = (min, max);
            // กระโดดไป 1x ทันทีโดยไม่ได้สั่ง = กล้องรีเซ็ต (บีบนิ้วค่อย ๆ เปลี่ยนทีละนิด)
            var cameraReset = Math.Abs(ratio - 1) < 0.001 && wantedZoom is (> 1.2 or < 0.83);
            if (!camera.CameraEnabled || cameraReset)
            {
                zoomRestorePending = true;
                CoverUntilZoomed();
                SaveZoom();
            }

            if (!zoomRestorePending)
                wantedZoom = ratio;
            zoomSlider.Update(zoomRestorePending && max >= min ? Math.Clamp(wantedZoom, min, max) : ratio, min, max);
        }

        /// <summary>สั่งซูมที่จำไว้ — เรียกเมื่อมีเฟรมมาแล้วเท่านั้น (สั่งก่อนกล้องทำงาน CameraX จะรีเซ็ตกลับเป็น 1x)</summary>
        private async void RestoreZoom()
        {
            if (!zoomRestorePending || !camera.CameraEnabled)
                return;
            if (zoomRange.Min <= 0 || zoomRange.Max < zoomRange.Min)
            {
                // มีภาพแล้วแต่ยังไม่รู้ช่วงซูม — ลองใหม่เฟรมถัดไป แต่ไม่ปิดภาพนานเกินไป
                if (!coverTimeoutStarted)
                {
                    coverTimeoutStarted = true;
                    Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(ZoomCoverTimeoutMs), () => zoomCover.IsVisible = false);
                }
                return;
            }
            zoomRestorePending = false;
            wantedZoom = Math.Clamp(wantedZoom, zoomRange.Min, zoomRange.Max);
            // async void: exception ที่หลุดจากตรงนี้จะทำให้แอปเด้ง
            try
            {
                await Task.WhenAny(zoomBridge.SetZoomRatioAsync(wantedZoom), Task.Delay(ZoomCoverTimeoutMs));
                await Task.Delay(ZoomSettleMs);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"restore zoom failed: {ex}");
            }
            // กล้องถูกรีเซ็ตอีกระหว่างรอ — ปิดภาพต่อ รอบถัดไปจะเผยเอง
            if (!zoomRestorePending)
                zoomCover.IsVisible = false;
        }

        private bool coverTimeoutStarted;
        private bool stopped;

        private void CoverUntilZoomed()
        {
            coverTimeoutStarted = false;
            // หน้ากำลังปิด (สแกนเจอแล้ว/กดย้อนกลับ) ไม่ให้จอดำแวบ — หรือต้องการ 1x อยู่แล้ว ไม่ต้องปิดภาพ
            if (detected || stopped)
                return;
            zoomCover.IsVisible = Math.Abs(wantedZoom - 1) > 0.01;
        }

        private void SaveZoom()
        {
            if (Math.Abs(AppSettings.ScanZoom - wantedZoom) > 0.001)
                AppSettings.ScanZoom = wantedZoom;
        }

        /// <summary>ปิดกล้อง (เรียกใน OnDisappearing)</summary>
        public void Stop()
        {
            stopped = true;
            SaveZoom();
            camera.TorchOn = false;
            UpdateTorchIcon();
            camera.CameraEnabled = false;
        }

        private void OnDetectionFinished(object? sender, OnDetectionFinishedEventArg e)
        {
            // ทุกเฟรมที่วิเคราะห์ (รวมเฟรมที่ไม่เจอ barcode) = กล้องยังส่งภาพอยู่
            watchdog.Feed();
            if (zoomRestorePending)
                Dispatcher.Dispatch(RestoreZoom);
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

        /// <summary>โหมดเล็งเป้า: อ่านเฉพาะตัวที่ตรงจุดแดง — ปิด = ไม่มีจุดแดง อ่านทุกตัวที่เห็นในจอ</summary>
        private void ApplyAimMode(bool on)
        {
            camera.AimMode = on;
            titleLabel.Text = on ? "วางจุดแดงให้ตรง Barcode" : "ส่องกล้องให้เห็น Barcode";
            aimButton.ImageSource = new FontImageSource
            {
                FontFamily = "Material",
                Glyph = on ? "\ue1b3" : "\ue1b5", // gps_fixed / gps_off
                Color = on ? Color.FromArgb("#FFD54F") : Colors.White,
                Size = 26
            };
            SemanticProperties.SetDescription(aimButton, on ? "ปิดโหมดเล็งเป้า" : "เปิดโหมดเล็งเป้า");
        }

        /// <summary>ปุ่มเปิด/ปิดโหมดเล็งเป้า มุมซ้ายบน (ตรงข้ามปุ่มเมนู ⋮) — จำค่าไว้ใช้ครั้งถัดไป</summary>
        private Button CreateAimButton() => new()
        {
            WidthRequest = 48,
            HeightRequest = 48,
            Padding = 0,
            Background = Colors.Transparent,
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Center, // กึ่งกลางแถบหัว แนวเดียวกับปุ่มเมนู
            Command = new Command(() =>
            {
                AppSettings.ScanAimMode = !AppSettings.ScanAimMode;
                ApplyAimMode(AppSettings.ScanAimMode);
            })
        };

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
            Label labelDesc = new()
            {
                HorizontalTextAlignment = TextAlignment.Center,
                TextColor = Color.FromArgb("#E1E1E1"),
                FontSize = 14
            };
            labelDesc.SetBinding(Label.TextProperty, static (SdBarcodeScanner s) => s.CaptionMessage, source: this);
            // ปุ่มเมนู: เปิด/ปิดแถบซูมและแถบปรับแสง — หน้านี้วางในแถบหัว จึงไม่ใช้ระยะขอบเดิม
            var menuButton = CameraControlsMenu.Create(zoomSlider, exposureSlider);
            menuButton.Margin = 0;
            menuButton.VerticalOptions = LayoutOptions.Center;

            Grid.SetRow(titleLabel, 0);
            Grid.SetRow(labelDesc, 1);
            Grid.SetColumn(titleLabel, 1);
            Grid.SetColumn(labelDesc, 1);
            Grid.SetRowSpan(aimButton, 2);
            Grid.SetColumn(menuButton, 2);
            Grid.SetRowSpan(menuButton, 2);
            Grid header = new()
            {
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Start,
                BackgroundColor = Color.FromArgb("#99000000"),
                Padding = new Thickness(4, 14),
                ColumnSpacing = 4,
                Margin = new Thickness(0, 30, 0, 0),
                RowDefinitions =
                {
                    new RowDefinition { Height = GridLength.Auto },
                    new RowDefinition { Height = GridLength.Auto }
                },
                // ปุ่มเล็งเป้า | ข้อความ | ปุ่มเมนู
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = 48 },
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = 48 }
                },
                Children = { titleLabel, labelDesc, aimButton, menuButton }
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
                Children = { camera, zoomCover, header, bottomArea }
            };
            exposureSlider.AddTo(root);
            return root;
        }
    }
}
