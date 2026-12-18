using Caminco.Controls;
using Caminco.Services;

namespace Caminco.Views
{
    /// <summary>
    /// หน้าถ่ายรูปเต็มจอ (CameraX) — ใช้ทั้งตอนเปิดจากหน้าแรก และตอนแอพอื่นเรียกผ่าน Android Intent
    /// ถ่าย → (ตรวจรูป: ถ่ายใหม่ / ใช้รูปนี้ — ถ้าเปิด "แก้ไขรูปหลังถ่าย" ในตั้งค่า หมุน/ครอบตัดได้ด้วย)
    /// → แจ้งผลครั้งเดียวผ่าน <see cref="Completed"/> (null = ยกเลิก)
    /// </summary>
    public class PhotoPage : ContentPage
    {
        private const string GlyphFlashOn = "\ue3e7";
        private const string GlyphFlashOff = "\ue3e6";

        public event EventHandler<PhotoResult?>? Completed;

        private readonly PhotoRequest request;
        private readonly bool editEnabled;
        private readonly Grid cameraHost;
        private readonly Grid reviewLayer;
        private readonly Image reviewImage;
        private readonly CropOverlay cropOverlay;
        private readonly View editToolbar;
        private readonly Grid busyLayer;
        private readonly Button shutterButton;
        private readonly Button torchButton;
        private readonly View zoomBackground;
        private readonly Slider zoomSlider;
        private readonly Label zoomLabel;
        /// <summary>ผู้ใช้กำลังลาก slider — ไม่เอาสถานะจากกล้อง (ที่ตามหลังอยู่) มาทับ ไม่งั้น slider กระตุก</summary>
        private bool zoomDragging;
        /// <summary>กำลังตั้งค่า slider จากกล้อง — ไม่ต้องสั่งซูมกลับ</summary>
        private bool zoomSyncing;
        /// <summary>ช่วงซูม (เท่า เทียบกับกล้องหลัก) ตามที่กล้องรายงาน — ต่ำกว่า 1 เมื่อมีเลนส์มุมกว้างพิเศษ</summary>
        private double zoomMin = 1, zoomMax = 1;
        private double? zoomSnapped;
        private double zoomSent = double.NaN;
        /// <summary>ระยะดูดเข้าจุด snap (สัดส่วนของความยาว slider)</summary>
        private const double ZoomSnapDistance = 0.03;
        private SdCamera? camera;
        private PhotoResult? pending;
        /// <summary>ภาพตัวอย่างในหน้าแก้ไข (ไฟล์ชั่วคราว)</summary>
        private PhotoResult? preview;
        private int editRotation;
        private bool torchOn;
        private bool completed;
        private bool capturing;
        private readonly OrientationLock orientationLock = new();

        public PhotoPage(PhotoRequest request)
        {
            this.request = request;
            editEnabled = AppSettings.EditAfterCapture;
            torchOn = request.TorchOn;
            NavigationPage.SetHasNavigationBar(this, false);
            BackgroundColor = Colors.Black;

            var overlay = (Color)Application.Current!.Resources["CameraOverlay"];
            var primary = (Color)Application.Current.Resources["Primary"];

            cameraHost = new Grid();

            var header = new Label
            {
                Text = string.IsNullOrWhiteSpace(request.Prompt) ? "ถ่ายรูป" : request.Prompt,
                HorizontalTextAlignment = TextAlignment.Center,
                TextColor = Colors.White,
                FontSize = 16,
                Padding = new Thickness(16, 14),
                Margin = new Thickness(0, 30, 0, 0),
                BackgroundColor = overlay,
                VerticalOptions = LayoutOptions.Start
            };

            // ปุ่มชัตเตอร์: วงขาวในวงแหวนสีหลัก
            shutterButton = new Button
            {
                WidthRequest = 76,
                HeightRequest = 76,
                CornerRadius = 38,
                Padding = 0,
                BackgroundColor = Colors.White,
                BorderColor = primary,
                BorderWidth = 5,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Command = new Command(async () => await CaptureAsync())
            };
            SemanticProperties.SetDescription(shutterButton, "ถ่ายรูป");

            torchButton = CreateIconButton(torchOn ? GlyphFlashOn : GlyphFlashOff, torchOn ? "แฟลชเปิด" : "แฟลชปิด", ToggleTorch);
            var closeButton = CreateIconButton("\ue5cd", "ปิด", () => Complete(null));
            Grid.SetColumn(torchButton, 0);
            Grid.SetColumn(shutterButton, 1);
            Grid.SetColumn(closeButton, 2);
            var bottomBar = new Grid
            {
                ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Star) },
                Padding = new Thickness(16, 14),
                Margin = new Thickness(0, 0, 0, 30),
                BackgroundColor = overlay,
                VerticalOptions = LayoutOptions.End,
                Children = { torchButton, shutterButton, closeButton }
            };

            // ===== ซูม: slider แนวตั้งด้านซ้าย (ล่าง = ซูมออกสุด, บน = ซูมเข้าสุด) สเกล log, snap ทุก 1 เท่า =====
            // MAUI ไม่มี slider แนวตั้ง — หมุน slider แนวนอน -90° แล้วเลื่อนจุดกึ่งกลางไปชิดซ้าย
            // (วางใน Grid หลักที่กว้างเต็มจอ — ถ้าวางในกล่องแคบ layout จะบีบความกว้างก่อนหมุน)
            const double ZoomTrackLength = 260;
            const double ZoomPanelWidth = 48;
            const double ZoomPanelLeft = 12;
            zoomSlider = new Slider
            {
                IsVisible = false, // แสดงเมื่อกล้องรายงานว่าซูมได้แล้วเท่านั้น
                Minimum = 0,
                Maximum = 1,
                WidthRequest = ZoomTrackLength,
                Rotation = -90,
                HorizontalOptions = LayoutOptions.Start,
                VerticalOptions = LayoutOptions.Center,
                TranslationX = ZoomPanelLeft + ZoomPanelWidth / 2 - ZoomTrackLength / 2,
                MinimumTrackColor = primary,
                MaximumTrackColor = Color.FromArgb("#80FFFFFF"),
                ThumbColor = Colors.White
            };
            SemanticProperties.SetDescription(zoomSlider, "ซูม");
            zoomSlider.ValueChanged += (_, e) => OnZoomSliderChanged(e.NewValue);
            zoomSlider.DragStarted += (_, _) => zoomDragging = true;
            zoomSlider.DragCompleted += (_, _) => zoomDragging = false;

            zoomLabel = new Label
            {
                Text = "1.0x",
                TextColor = Colors.White,
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center
            };
            zoomBackground = new Border
            {
                IsVisible = false,
                StrokeThickness = 0,
                BackgroundColor = overlay,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = ZoomPanelWidth / 2 },
                WidthRequest = ZoomPanelWidth,
                HeightRequest = ZoomTrackLength + 56,
                Padding = new Thickness(0, 10, 0, 0),
                HorizontalOptions = LayoutOptions.Start,
                VerticalOptions = LayoutOptions.Center,
                Margin = new Thickness(ZoomPanelLeft, 0, 0, 0),
                TranslationY = -14, // เผื่อที่ด้านบนให้ตัวเลขซูม
                Content = new VerticalStackLayout { Children = { zoomLabel } }
            };

            // ===== ตรวจ/แก้ไขรูปก่อนใช้ =====
            reviewImage = new Image { Aspect = Aspect.AspectFit };
            cropOverlay = new CropOverlay { IsVisible = editEnabled };
            var imageArea = new Grid
            {
                Padding = new Thickness(16),
                Children = { reviewImage, cropOverlay }
            };
            Grid.SetRow(imageArea, 1);

            var rotateLeft = CreateIconButton("\ue419", "หมุนซ้าย", async () => await RotateAsync(-90));
            var rotateRight = CreateIconButton("\ue41a", "หมุนขวา", async () => await RotateAsync(90));
            var reset = CreateIconButton("\uf053", "เริ่มใหม่", async () => await ResetEditAsync());
            Grid.SetColumn(rotateRight, 1);
            Grid.SetColumn(reset, 2);
            editToolbar = new Grid
            {
                IsVisible = editEnabled,
                ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
                Padding = new Thickness(16, 8),
                Margin = new Thickness(0, 30, 0, 0),
                BackgroundColor = overlay,
                Children = { rotateLeft, rotateRight, reset }
            };

            var retakeButton = CreateIconButton("\ue042", "ถ่ายใหม่", Retake);
            var useButton = new Button
            {
                Text = "ใช้รูปนี้",
                Style = (Style)Application.Current.Resources["PrimaryButton"],
                HeightRequest = 52,
                ImageSource = new FontImageSource { FontFamily = "Material", Glyph = "\ue5ca", Color = Colors.White, Size = 22 },
                Command = new Command(async () => await UsePhotoAsync())
            };
            Grid.SetColumn(useButton, 1);
            var reviewBar = new Grid
            {
                ColumnDefinitions = { new(GridLength.Star), new(new GridLength(2, GridUnitType.Star)) },
                ColumnSpacing = 12,
                Padding = new Thickness(16, 12),
                Margin = new Thickness(0, 0, 0, 30),
                BackgroundColor = overlay,
                Children = { retakeButton, useButton }
            };
            Grid.SetRow(reviewBar, 2);

            reviewLayer = new Grid
            {
                IsVisible = false,
                BackgroundColor = Colors.Black,
                RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
                Children = { editToolbar, imageArea, reviewBar }
            };

            busyLayer = new Grid
            {
                IsVisible = false,
                BackgroundColor = Color.FromArgb("#60000000"),
                Children = { new ActivityIndicator { IsRunning = true, Color = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center } }
            };

            Content = new Grid { Children = { cameraHost, header, bottomBar, zoomBackground, zoomSlider, reviewLayer, busyLayer } };
        }

        /// <summary>ปุ่มไอคอน + ข้อความเล็กด้านล่าง บนพื้นมืด</summary>
        private static Button CreateIconButton(string glyph, string text, Action action) => new()
        {
            Text = text,
            FontSize = 13,
            TextColor = Colors.White,
            Background = Colors.Transparent,
            ImageSource = new FontImageSource { FontFamily = "Material", Glyph = glyph, Color = Colors.White, Size = 26 },
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Top, 4),
            Padding = new Thickness(4),
            VerticalOptions = LayoutOptions.Center,
            Command = new Command(action)
        };

        private void ToggleTorch()
        {
            torchOn = !torchOn;
            camera?.TorchOn = torchOn;
            torchButton.Text = torchOn ? "แฟลชเปิด" : "แฟลชปิด";
            torchButton.ImageSource = new FontImageSource { FontFamily = "Material", Glyph = torchOn ? GlyphFlashOn : GlyphFlashOff, Color = Colors.White, Size = 26 };
        }

        /// <summary>สถานะซูมจากกล้อง (slider หรือบีบนิ้ว) — ให้ slider และตัวเลขตรงกับกล้อง</summary>
        private void OnZoomChanged(object? sender, CameraZoomState state)
        {
            if (sender != camera)
                return;
            zoomBackground.IsVisible = zoomSlider.IsVisible = state.CanZoom;
            zoomMin = state.MinRatio;
            zoomMax = state.MaxRatio;
            if (zoomDragging)
                return; // ระหว่างลาก slider เป็นผู้กำหนด — ค่าจากกล้องตามหลังอยู่
            zoomSent = state.Ratio;
            zoomLabel.Text = FormatZoom(state.Ratio);
            SetZoomSliderSilently(ZoomToSlider(state.Ratio));
        }

        private void OnZoomSliderChanged(double value)
        {
            if (zoomSyncing || zoomMax <= zoomMin)
                return;

            var ratio = SliderToZoom(value);
            // ดูดเข้าจุดเท่าเต็ม (1x, 2x, 3x …) เมื่อใกล้พอ พร้อมสั่นเบา ๆ ตอนเข้าจุด
            double? snap = null;
            for (var point = Math.Ceiling(zoomMin); point <= zoomMax; point++)
            {
                if (Math.Abs(ZoomToSlider(point) - value) < ZoomSnapDistance)
                {
                    snap = point;
                    break;
                }
            }
            if (snap is { } snapped)
            {
                ratio = snapped;
                SetZoomSliderSilently(ZoomToSlider(snapped));
                if (zoomSnapped != snapped)
                    TickHaptic();
            }
            zoomSnapped = snap;

            zoomLabel.Text = FormatZoom(ratio);
            if (Math.Abs(ratio - zoomSent) < 0.001)
                return;
            zoomSent = ratio;
            camera?.SetZoomRatio(ratio);
        }

        /// <summary>สเกล log: ระยะเท่ากันบน slider = ขยายเท่ากัน (0.5→1 ยาวเท่า 1→2, 2→4)</summary>
        private double ZoomToSlider(double ratio)
            => zoomMax <= zoomMin ? 0 : Math.Clamp(Math.Log(ratio / zoomMin) / Math.Log(zoomMax / zoomMin), 0, 1);

        private double SliderToZoom(double value) => zoomMin * Math.Pow(zoomMax / zoomMin, value);

        private static string FormatZoom(double ratio) => $"{ratio:0.0}x";

        private void SetZoomSliderSilently(double value)
        {
            zoomSyncing = true;
            try
            {
                zoomSlider.Value = value;
            }
            finally
            {
                zoomSyncing = false;
            }
        }

        private static void TickHaptic()
        {
            try
            {
                HapticFeedback.Default.Perform(HapticFeedbackType.Click);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"haptic failed: {ex}");
            }
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            // หน้ากล้องใช้แนวตั้งเสมอ (ปุ่ม/กรอบครอบตัดจัดไว้สำหรับแนวตั้ง)
            orientationLock.LockPortrait(this);
            // async void: exception ที่หลุดจากตรงนี้จะทำให้แอปเด้ง
            try
            {
                if (completed || camera != null)
                    return;

                // สร้างกล้องหลังได้สิทธิ์แล้วเท่านั้น — CameraX เปิดกล้องตอนสร้าง handler ถ้ายังไม่มีสิทธิ์จะได้จอดำ
                if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
                {
                    await DisplayAlertAsync("ไม่ได้รับสิทธิ์กล้อง", "กรุณาอนุญาตให้แอพใช้กล้องเพื่อถ่ายรูป (ตั้งค่า > แอพ > สิทธิ์)", "ตกลง");
                    Complete(null);
                    return;
                }
                if (completed)
                    return;

                camera = new SdCamera { TorchOn = torchOn, PreferredSize = AppSettings.PhotoSize };
                camera.CameraFailed += async (_, message) => await DisplayAlertAsync("กล้อง", message, "ตกลง");
                camera.ZoomChanged += OnZoomChanged;
                cameraHost.Children.Add(camera);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"start camera failed: {ex}");
                Complete(null);
            }
        }

        protected override void OnDisappearing()
        {
            ReleaseCamera();
            orientationLock.Unlock();
            base.OnDisappearing();
        }

        protected override bool OnBackButtonPressed()
        {
            if (busyLayer.IsVisible)
                return true;
            if (reviewLayer.IsVisible)
                Retake();
            else
                Complete(null);
            return true;
        }

        private async Task CaptureAsync()
        {
            if (camera == null || capturing || completed)
                return;

            capturing = true;
            busyLayer.IsVisible = true;
            shutterButton.IsEnabled = false;
            try
            {
                var photo = await camera.CaptureAsync(focusFirst: true);
                var result = await PhotoStore.SaveAsync(photo, request);

                if (!request.Review)
                {
                    Complete(result);
                    return;
                }

                pending = result;
                editRotation = 0;
                cropOverlay.Reset();
                if (editEnabled)
                    await LoadPreviewAsync();
                else
                    reviewImage.Source = ImageSource.FromFile(result.FilePath);
                reviewLayer.IsVisible = true;
            }
            catch (TaskCanceledException)
            {
                // ปิดหน้าระหว่างถ่าย
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("ถ่ายรูปไม่สำเร็จ", ex.Message, "ตกลง");
            }
            finally
            {
                capturing = false;
                busyLayer.IsVisible = false;
                shutterButton.IsEnabled = true;
            }
        }

        /// <summary>สร้างภาพตัวอย่างตามการหมุนปัจจุบัน (จากต้นฉบับเสมอ)</summary>
        private async Task LoadPreviewAsync()
        {
            if (pending == null)
                return;
            var next = await PhotoStore.CreateEditPreviewAsync(pending.FilePath, editRotation);
            var old = preview;
            preview = next;
            reviewImage.Source = ImageSource.FromFile(next.FilePath);
            cropOverlay.ImageSize = new Size(next.Width, next.Height);
            PhotoStore.Delete(old?.FilePath);
        }

        private async Task RotateAsync(int degrees)
        {
            if (pending == null || busyLayer.IsVisible)
                return;
            busyLayer.IsVisible = true;
            try
            {
                editRotation = ((editRotation + degrees) % 360 + 360) % 360;
                cropOverlay.Reset(); // กรอบเดิมไม่ตรงกับรูปที่หมุนแล้ว
                await LoadPreviewAsync();
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("หมุนรูปไม่สำเร็จ", ex.Message, "ตกลง");
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        private async Task ResetEditAsync()
        {
            if (editRotation == 0)
            {
                cropOverlay.Reset();
                return;
            }
            await RotateAsync(-editRotation);
        }

        private async Task UsePhotoAsync()
        {
            if (pending == null || busyLayer.IsVisible || completed)
                return;

            if (!editEnabled || (editRotation == 0 && !cropOverlay.IsCropped))
            {
                Complete(pending);
                return;
            }

            busyLayer.IsVisible = true;
            try
            {
                var crop = cropOverlay.IsCropped ? cropOverlay.Crop : (RectF?)null;
                pending = await PhotoStore.ApplyEditAsync(pending, editRotation, crop, request.Quality);
                Complete(pending);
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("บันทึกการแก้ไขไม่สำเร็จ", ex.Message, "ตกลง");
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        private void Retake()
        {
            PhotoStore.Delete(pending?.FilePath);
            PhotoStore.Delete(preview?.FilePath);
            pending = null;
            preview = null;
            editRotation = 0;
            cropOverlay.Reset();
            reviewImage.Source = null;
            reviewLayer.IsVisible = false;
        }

        private void ReleaseCamera()
        {
            if (camera == null)
                return;
            var view = camera;
            camera = null;
            view.ZoomChanged -= OnZoomChanged;
            zoomBackground.IsVisible = zoomSlider.IsVisible = false;
            view.TorchOn = false;
            // เอาออกจาก layout ก่อน แล้วค่อยปิด handler — ถ้าปิด handler ก่อน layout จะหา native view ของกล้องไม่เจอ
            // แล้วโยน "MauiContext should have been set on parent" (แอพเด้งตอนกด "ใช้รูปนี้"/"ปิด")
            try
            {
                cameraHost.Children.Remove(view);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"remove camera view failed: {ex}");
            }
            view.Handler?.DisconnectHandler();
        }

        private void Complete(PhotoResult? result)
        {
            if (completed)
                return;
            completed = true;

            // ยกเลิกระหว่างตรวจรูป — ทิ้งรูปที่ยังไม่ได้ใช้
            if (result == null)
                PhotoStore.Delete(pending?.FilePath);
            PhotoStore.Delete(preview?.FilePath);
            pending = null;
            preview = null;

            ReleaseCamera();
            Completed?.Invoke(this, result);
        }
    }
}
