using Caminco.Controls;
using Caminco.Services;
using Microsoft.Maui.Controls.Shapes;

namespace Caminco.Views
{
    /// <summary>
    /// หน้าถ่ายรูปเต็มจอ (CameraX) — ใช้ทั้งตอนเปิดจากหน้าแรก และตอนแอพอื่นเรียกผ่าน Android Intent
    ///  - รูปเดียว: ถ่าย → ตรวจรูป (ถ่ายใหม่ / ใช้รูปนี้ — ถ้าเปิด "แก้ไขรูปหลังถ่าย" หมุน/ครอบตัด/ใส่ฟิลเตอร์ได้ด้วย)
    ///  - หลายรูป: ถ่ายต่อเนื่องได้ทันที (บันทึกต่อเบื้องหลัง) → "เสร็จ" → หน้ารวมรูป: ลบ/แก้ไขทีละรูป, กดค้างแล้วลากเพื่อเรียงลำดับ,
    ///    เลือกฟิลเตอร์ครั้งเดียวใช้ทุกรูป (เปลี่ยนเฉพาะรูปได้ในหน้าแก้ไขของรูปนั้น) → "ใช้ n รูป"
    /// แจ้งผลครั้งเดียวผ่าน <see cref="Completed"/> — รายการรูปตามลำดับที่ถ่าย หรือที่ผู้ใช้เรียงใหม่ (null = ยกเลิก)
    /// </summary>
    public class PhotoPage : ContentPage
    {
        private const string GlyphFlashOn = "\ue3e7";
        private const string GlyphFlashOff = "\ue3e6";
        private const string GlyphRetake = "\ue042";
        private const string GlyphDelete = "\ue872";
        private const string GlyphCheck = "\ue5ca";

        public event EventHandler<IReadOnlyList<PhotoResult>?>? Completed;

        /// <summary>
        /// ผู้ใช้เลือก "Export เป็น PDF" ในเมนูของหน้ารวมรูป — รูปที่ส่งใน <see cref="Completed"/> ให้รวมเป็น PDF ไฟล์เดียว (ตามลำดับ)
        /// ด้วยตัวเลือกนี้ อ่านได้ตอน <see cref="Completed"/> (หน้านี้ไม่สร้าง PDF เอง) — null = ส่งเป็นรูป
        /// </summary>
        public PdfOptions? PdfOptions { get; private set; }

        private readonly PhotoRequest request;
        private readonly bool editEnabled;
        private readonly Grid cameraHost;
        private readonly Grid reviewLayer;
        private readonly Image reviewImage;
        private readonly CropOverlay cropOverlay;
        private readonly View editToolbar;
        /// <summary>"2 / 5" ในหน้าแก้ไขของรูปในชุด</summary>
        private readonly Label editPosition;
        private readonly Grid busyLayer;
        private readonly Button shutterButton;
        private readonly Button torchButton;
        private readonly Button closeButton;
        private readonly Button retakeButton;
        private readonly Button useButton;
        private readonly BoxView shutterFlash;
        private readonly ZoomSlider zoomSlider = new();
        private readonly ExposureSlider exposureSlider = new();
        private SdCamera? camera;
        /// <summary>รูปที่กำลังตรวจ/แก้ไข — ไฟล์อาจยังบันทึกไม่เสร็จ (<see cref="PendingPhoto.Save"/>)</summary>
        private PendingPhoto? pending;
        /// <summary>ภาพตัวอย่างในหน้าแก้ไข (ไฟล์ชั่วคราว)</summary>
        private PhotoResult? preview;
        private int editRotation;
        private PhotoFilter editFilter;
        private readonly Dictionary<PhotoFilter, Button> filterButtons = [];
        private bool torchOn;
        private bool completed;
        private bool capturing;
        private readonly OrientationLock orientationLock = new();

        // ===== โหมดหลายรูป =====
        private bool batchMode;
        private readonly System.Collections.ObjectModel.ObservableCollection<BatchItem> batch = [];
        /// <summary>รูปในชุดที่เปิดหน้าแก้ไขอยู่ (null = ตรวจรูปเดียวตามปกติ)</summary>
        private BatchItem? editingItem;
        /// <summary>ฟิลเตอร์ของทั้งชุด — รูปที่ไม่ได้เลือกฟิลเตอร์เองใช้ค่านี้</summary>
        private PhotoFilter batchFilter;
        private readonly View modeSwitch;
        private readonly Button singleModeButton;
        private readonly Button batchModeButton;
        private readonly View batchButton;
        private readonly Image batchThumb;
        private readonly Label batchButtonLabel;
        private readonly Grid batchLayer;
        private readonly Label batchTitle;
        private readonly Label batchHint;
        private readonly Button batchMoreButton;
        private readonly Button batchUseButton;
        private readonly Button batchMenuButton;
        private readonly Dictionary<PhotoFilter, Button> batchFilterButtons = [];

        public PhotoPage(PhotoRequest request)
        {
            this.request = request;
            editEnabled = request.Edit ?? AppSettings.EditAfterCapture;
            editFilter = InitialFilter();
            batchFilter = InitialFilter();
            batchMode = request.MaxPhotos > 1 && (!request.AllowModeSwitch || AppSettings.BatchCapture);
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
            closeButton = CreateIconButton("\ue5cd", "ปิด", () => Complete(null));

            // โหมดหลายรูป: รูปย่อล่าสุด + "เสร็จ (n)" แทนปุ่มปิด เมื่อถ่ายไปแล้วอย่างน้อย 1 รูป
            batchThumb = new Image { Aspect = Aspect.AspectFill, WidthRequest = 48, HeightRequest = 48 };
            batchButtonLabel = new Label { TextColor = Colors.White, FontSize = 13, HorizontalTextAlignment = TextAlignment.Center };
            batchButton = new VerticalStackLayout
            {
                IsVisible = false,
                Spacing = 4,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Border
                    {
                        StrokeShape = new RoundRectangle { CornerRadius = 8 },
                        Stroke = Colors.White,
                        StrokeThickness = 2,
                        HorizontalOptions = LayoutOptions.Center,
                        Content = batchThumb
                    },
                    batchButtonLabel
                }
            };
            batchButton.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await OpenBatchReviewAsync()) });
            SemanticProperties.SetDescription(batchButton, "เสร็จ ไปหน้ารวมรูป");

            Grid.SetColumn(torchButton, 0);
            Grid.SetColumn(shutterButton, 1);
            Grid.SetColumn(closeButton, 2);
            Grid.SetColumn(batchButton, 2);
            var bottomBar = new Grid
            {
                ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Star) },
                Padding = new Thickness(16, 14),
                BackgroundColor = overlay,
                Children = { torchButton, shutterButton, closeButton, batchButton }
            };

            // สลับรูปเดียว / หลายรูป (เฉพาะเปิดจากหน้าแรกของแอพ ก่อนเริ่มถ่ายชุด)
            singleModeButton = CreateChip("รูปเดียว", () => SetBatchMode(false), "\ue410");  // photo
            batchModeButton = CreateChip("หลายรูป", () => SetBatchMode(true), "\ue413");    // photo_library
            modeSwitch = new HorizontalStackLayout
            {
                IsVisible = request.AllowModeSwitch && request.MaxPhotos > 1,
                Spacing = 8,
                HorizontalOptions = LayoutOptions.Center,
                Children = { singleModeButton, batchModeButton }
            };
            UpdateModeSwitch();

            // แถบซูมกลางจอ อยู่เหนือแถบปุ่ม
            var bottomArea = new VerticalStackLayout
            {
                Spacing = 12,
                Margin = new Thickness(0, 0, 0, 30),
                VerticalOptions = LayoutOptions.End,
                Children = { zoomSlider, modeSwitch, bottomBar }
            };

            // ซูม: แถบแนวนอนเหนือปุ่มด้านล่าง
            zoomSlider.ZoomRequested += (_, ratio) => camera?.SetZoomRatio(ratio);
            // ปรับแสง: แถบแนวตั้งชิดขวา (ถ้ากล้องรองรับ)
            exposureSlider.IndexRequested += (_, index) => camera?.SetExposureIndex(index);

            // แสงวาบตอนกดชัตเตอร์ (โหมดหลายรูปไม่มีหน้าตรวจรูปบอกว่าถ่ายแล้ว)
            // ซ่อนไว้ (IsVisible = false) เมื่อไม่ได้ใช้: view ที่วางทับ PreviewView (SurfaceView) ตลอดเวลาทำให้ภาพกล้องไม่แสดง (จอดำ)
            shutterFlash = new BoxView { Color = Colors.White, Opacity = 0, IsVisible = false, InputTransparent = true };

            // ===== ตรวจ/แก้ไขรูปก่อนใช้ =====
            reviewImage = new Image { Aspect = Aspect.AspectFit };
            // overlay อยู่ทุกโหมด: ซูมดูรูปได้เสมอ, กรอบครอบตัดเฉพาะเมื่อเปิดหน้าแก้ไข
            cropOverlay = new CropOverlay { CropEnabled = editEnabled, ZoomTarget = reviewImage };
            cropOverlay.Swiped += async (_, step) => await SwipeBatchEditorAsync(step);
            var imageArea = new Grid
            {
                // Margin ไม่ใช่ Padding: ตัดขอบรูปที่ซูมตรงกับขอบกรอบครอบตัด
                Margin = new Thickness(16),
                IsClippedToBounds = true, // รูปที่ซูมไม่ล้นทับแถบปุ่ม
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

            // ฟิลเตอร์เอกสาร: ปุ่มเลือกแถวเดียวเหนือแถบ "ใช้รูปนี้"
            var filterBar = CreateFilterBar(filterButtons, SetFilterAsync, overlay);
            filterBar.IsVisible = editEnabled;
            Grid.SetRow(filterBar, 3);
            UpdateFilterButtons();

            editPosition = new Label
            {
                IsVisible = false,
                TextColor = Colors.White,
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center,
                Padding = new Thickness(16, 8, 16, 0),
                BackgroundColor = overlay
            };
            Grid.SetRow(editPosition, 2);

            retakeButton = CreateIconButton(GlyphRetake, "ถ่ายใหม่", OnReviewSecondary);
            useButton = new Button
            {
                Text = "ใช้รูปนี้",
                Style = (Style)Application.Current.Resources["PrimaryButton"],
                HeightRequest = 52,
                ImageSource = new FontImageSource { FontFamily = "Material", Glyph = GlyphCheck, Color = Colors.White, Size = 22 },
                Command = new Command(async () => await OnReviewPrimaryAsync())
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
            Grid.SetRow(reviewBar, 4);

            reviewLayer = new Grid
            {
                IsVisible = false,
                BackgroundColor = Colors.Black,
                RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) },
                Children = { editToolbar, imageArea, editPosition, filterBar, reviewBar }
            };

            // ===== หน้ารวมรูป (โหมดหลายรูป) =====
            batchMoreButton = new Button
            {
                Text = "ถ่ายเพิ่ม",
                FontSize = 14,
                TextColor = Colors.White,
                Background = Colors.Transparent,
                ImageSource = new FontImageSource { FontFamily = "Material", Glyph = "\ue5cb", Color = Colors.White, Size = 24 },
                Padding = new Thickness(8, 0),
                HorizontalOptions = LayoutOptions.Start,
                Command = new Command(CloseBatchReview)
            };
            batchTitle = new Label
            {
                TextColor = Colors.White,
                FontSize = 17,
                HorizontalOptions = LayoutOptions.Center
            };
            batchHint = new Label
            {
                Text = "กดค้างแล้วลากเพื่อเรียงลำดับ",
                TextColor = Color.FromArgb("#CCFFFFFF"),
                FontSize = 12,
                HorizontalOptions = LayoutOptions.Center
            };
            var batchTitles = new VerticalStackLayout
            {
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Children = { batchTitle, batchHint }
            };
            // เมนู (⋮): Export เป็น PDF — เฉพาะจากหน้าแรกของแอพ (แอพอื่นขอ PDF ด้วย OUTPUT_FORMAT แทน)
            batchMenuButton = new Button
            {
                WidthRequest = 48,
                HeightRequest = 48,
                Padding = 0,
                Background = Colors.Transparent,
                ImageSource = new FontImageSource { FontFamily = "Material", Glyph = "\ue5d4", Color = Colors.White, Size = 26 }, // more_vert
                HorizontalOptions = LayoutOptions.End,
                IsVisible = request.AllowModeSwitch && !request.OutputPdf,
                Command = new Command(async () => await ShowBatchMenuAsync())
            };
            SemanticProperties.SetDescription(batchMenuButton, "เมนู");
            var batchHeader = new Grid
            {
                Padding = new Thickness(8, 10),
                Margin = new Thickness(0, 30, 0, 0),
                BackgroundColor = overlay,
                Children = { batchTitles, batchMoreButton, batchMenuButton }
            };

            // ลากเรียงแล้ว CollectionView ย้ายรายการใน batch ให้เอง
            var batchList = new CollectionView
            {
                ItemsSource = batch,
                ItemsLayout = new GridItemsLayout(3, ItemsLayoutOrientation.Vertical),
                CanReorderItems = true,
                SelectionMode = SelectionMode.None,
                Margin = new Thickness(8),
                ItemTemplate = new DataTemplate(CreateTile)
            };
            batchList.ReorderCompleted += (_, _) => RefreshBatch();
            Grid.SetRow(batchList, 1);

            var batchFilterBar = CreateFilterBar(batchFilterButtons, SetBatchFilterAsync, overlay);
            batchFilterBar.IsVisible = editEnabled;
            Grid.SetRow(batchFilterBar, 2);
            UpdateBatchFilterButtons();

            batchUseButton = new Button
            {
                Style = (Style)Application.Current.Resources["PrimaryButton"],
                HeightRequest = 52,
                ImageSource = new FontImageSource { FontFamily = "Material", Glyph = GlyphCheck, Color = Colors.White, Size = 22 },
                Command = new Command(async () => await FinishBatchAsync())
            };
            var batchBar = new Grid
            {
                Padding = new Thickness(16, 12),
                Margin = new Thickness(0, 0, 0, 30),
                BackgroundColor = overlay,
                Children = { batchUseButton }
            };
            Grid.SetRow(batchBar, 3);

            batchLayer = new Grid
            {
                IsVisible = false,
                BackgroundColor = Colors.Black,
                RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
                Children = { batchHeader, batchList, batchFilterBar, batchBar }
            };

            busyLayer = new Grid
            {
                IsVisible = false,
                BackgroundColor = Color.FromArgb("#60000000"),
                Children = { new ActivityIndicator { IsRunning = true, Color = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center } }
            };

            var root = new Grid { Children = { cameraHost, shutterFlash, header, bottomArea } };
            exposureSlider.AddTo(root);
            // ปุ่มเมนู: เปิด/ปิดแถบซูมและแถบปรับแสง
            root.Children.Add(CameraControlsMenu.Create(zoomSlider, exposureSlider));
            root.Children.Add(batchLayer);   // หน้ารวมรูป
            root.Children.Add(reviewLayer);  // หน้าแก้ไขรูปที่เปิดจากหน้ารวมรูปอยู่ด้านบน
            root.Children.Add(busyLayer);
            Content = root;

            RefreshBatch();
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

        private static void SetIcon(Button button, string glyph, string text)
        {
            button.Text = text;
            button.ImageSource = new FontImageSource { FontFamily = "Material", Glyph = glyph, Color = Colors.White, Size = 26 };
        }

        /// <summary>ปุ่มตัวเลือกทรงแคปซูล (สีตาม <see cref="StyleChip"/>)</summary>
        /// <param name="glyph">ไอคอน Material หน้าข้อความ (null = ไม่มีไอคอน)</param>
        private static Button CreateChip(string text, Action action, string? glyph = null) => new()
        {
            Text = text,
            FontSize = 13,
            HeightRequest = 36,
            Padding = new Thickness(glyph == null ? 16 : 12, 0, 16, 0),
            CornerRadius = 18,
            BorderWidth = 1,
            TextColor = Colors.White,
            ImageSource = glyph == null ? null : new FontImageSource { FontFamily = "Material", Glyph = glyph, Color = Colors.White, Size = 18 },
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 6),
            Command = new Command(action)
        };

        private static void StyleChip(Button chip, bool selected)
        {
            var primary = (Color)Application.Current!.Resources["Primary"];
            chip.BackgroundColor = selected ? primary : Color.FromArgb("#66000000");
            chip.BorderColor = selected ? primary : Color.FromArgb("#80FFFFFF");
            chip.FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
        }

        /// <summary>แถบปุ่มฟิลเตอร์เอกสาร 4 ปุ่ม เท่ากันทั้งแถว</summary>
        private static Grid CreateFilterBar(Dictionary<PhotoFilter, Button> buttons, Func<PhotoFilter, Task> select, Color background)
        {
            var grid = new Grid { ColumnSpacing = 8 };
            foreach (var filter in PhotoFilters.All)
            {
                var button = CreateChip(filter.DisplayName(), () => { });
                button.Padding = new Thickness(4, 0);
                button.Command = new Command(async () => await select(filter));
                SemanticProperties.SetDescription(button, $"ฟิลเตอร์ {filter.DisplayName()}");
                grid.ColumnDefinitions.Add(new(GridLength.Star));
                Grid.SetColumn(button, grid.Children.Count);
                grid.Children.Add(button);
                buttons[filter] = button;
            }
            return new Grid
            {
                Padding = new Thickness(16, 10, 16, 0),
                BackgroundColor = background,
                Children = { grid }
            };
        }

        /// <summary>
        /// ฟิลเตอร์ที่เลือกไว้ตอนเริ่มตรวจรูป: ที่แอพที่เรียกขอ (FILTER) ก่อน → ฟิลเตอร์ล่าสุดของผู้ใช้ (ถ้าเปิดหน้าแก้ไข)
        /// ไม่ได้เปิดหน้าแก้ไข ผู้ใช้เลือกเองไม่ได้ จึงใช้เฉพาะที่แอพที่เรียกขอ
        /// </summary>
        private PhotoFilter InitialFilter() =>
            request.Filter ?? (editEnabled ? AppSettings.LastPhotoFilter : PhotoFilter.None);

        private void UpdateFilterButtons()
        {
            foreach (var (filter, button) in filterButtons)
                StyleChip(button, filter == editFilter);
        }

        private void UpdateBatchFilterButtons()
        {
            foreach (var (filter, button) in batchFilterButtons)
                StyleChip(button, filter == batchFilter);
        }

        private void UpdateModeSwitch()
        {
            StyleChip(singleModeButton, !batchMode);
            StyleChip(batchModeButton, batchMode);
        }

        private void SetBatchMode(bool on)
        {
            if (batch.Count > 0 || capturing)
                return;
            batchMode = on;
            AppSettings.BatchCapture = on;
            UpdateModeSwitch();
        }

        private async Task SetFilterAsync(PhotoFilter filter)
        {
            if (pending == null || busyLayer.IsVisible || filter == editFilter)
                return;
            var previous = editFilter;
            editFilter = filter;
            UpdateFilterButtons();
            busyLayer.IsVisible = true;
            try
            {
                await LoadPreviewAsync();
                // เปลี่ยนเฉพาะรูปหนึ่งในชุด ไม่ใช่ค่าที่ผู้ใช้อยากใช้ครั้งหน้า
                if (editingItem == null)
                    AppSettings.LastPhotoFilter = filter;
            }
            catch (Exception ex)
            {
                editFilter = previous;
                UpdateFilterButtons();
                await DisplayAlertAsync("ใส่ฟิลเตอร์ไม่สำเร็จ", ex.Message, "ตกลง");
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        private void ToggleTorch()
        {
            torchOn = !torchOn;
            camera?.TorchOn = torchOn;
            SetIcon(torchButton, torchOn ? GlyphFlashOn : GlyphFlashOff, torchOn ? "แฟลชเปิด" : "แฟลชปิด");
        }

        /// <summary>สถานะซูมจากกล้อง (slider หรือบีบนิ้ว) — ให้ slider และตัวเลขตรงกับกล้อง</summary>
        private void OnZoomChanged(object? sender, CameraZoomState state)
        {
            if (sender == camera)
                zoomSlider.Update(state.Ratio, state.MinRatio, state.MaxRatio);
        }

        private void OnExposureChanged(object? sender, CameraExposureState state)
        {
            if (sender == camera)
                exposureSlider.Update(state.Index, state.MinIndex, state.MaxIndex, state.Step);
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
                camera.ExposureChanged += OnExposureChanged;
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
            {
                if (editingItem != null)
                    CloseBatchEditor(); // ไม่เก็บการแก้ไข
                else
                    Retake();
            }
            else if (batchLayer.IsVisible)
                CloseBatchReview();
            else if (batch.Count > 0)
                _ = ConfirmDiscardBatchAsync();
            else
                Complete(null);
            return true;
        }

        private async Task ConfirmDiscardBatchAsync()
        {
            if (await DisplayAlertAsync("ทิ้งรูปที่ถ่าย", $"ทิ้งรูปที่ถ่ายไว้ทั้ง {batch.Count} รูป?", "ทิ้ง", "ถ่ายต่อ"))
                Complete(null);
        }

        private bool BatchFull => batch.Count >= request.MaxPhotos;

        private void UpdateShutter() =>
            shutterButton.IsEnabled = !capturing && !(batchMode && BatchFull);

        private async Task CaptureAsync()
        {
            if (camera == null || capturing || completed)
                return;
            if (batchMode && BatchFull)
            {
                Toast.Show($"ถ่ายครบ {request.MaxPhotos} รูปแล้ว");
                return;
            }

            capturing = true;
            UpdateShutter();
            if (batchMode)
                FlashShutter();
            else
                busyLayer.IsVisible = true;
            try
            {
                // ไม่สั่งโฟกัสใหม่ก่อนถ่าย: กล้องโฟกัสต่อเนื่องอยู่แล้ว (แตะเพื่อโฟกัสจุดอื่นได้)
                // การสั่ง AF ใหม่ทำให้กล้องกวาดโฟกัสทั้งรอบ + โหมดคุณภาพสูงสุดรอ 3A ซ้ำ — ช้าลง ~2 วินาที (วัดบนเครื่องจริง)
                var photo = await camera.CaptureAsync(focusFirst: false);

                if (batchMode)
                {
                    await AddToBatchAsync(photo);
                    await WaitForPendingSavesAsync();
                    if (BatchFull)
                    {
                        Toast.Show($"ถ่ายครบ {request.MaxPhotos} รูปแล้ว");
                        await OpenBatchReviewAsync();
                    }
                    return;
                }

                if (!request.Review)
                {
                    var saved = await PhotoStore.SaveAsync(photo, request);
                    var filter = request.Filter ?? PhotoFilter.None;
                    if (filter != PhotoFilter.None || request.Stamp != null)
                        saved = await PhotoStore.ApplyEditAsync(saved, 0, null, filter, request.Quality, request.Stamp);
                    Complete([saved]);
                    return;
                }

                editRotation = 0;
                editFilter = InitialFilter();
                UpdateFilterButtons();
                cropOverlay.Reset();

                // แสดงหน้าตรวจรูปทันทีจากภาพในหน่วยความจำ — บันทึกภาพเต็มต่อเบื้องหลัง ("ใช้รูปนี้" รอให้เสร็จ)
                // งานบันทึกเริ่มหลังภาพตัวอย่างเสร็จ จะได้ไม่แย่ง CPU กันตอนที่ผู้ใช้รอดูรูป
                var previewReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var (path, save) = PhotoStore.StartSave(photo, request, previewReady.Task);
                pending = new PendingPhoto(path, save);
                try
                {
                    await PhotoStore.SeedEditPreviewAsync(photo, path);
                }
                catch (Exception ex)
                {
                    // ทำภาพตัวอย่างจากหน่วยความจำไม่ได้ — LoadPreviewAsync รอไฟล์แล้วอ่านจากไฟล์แทน
                    System.Diagnostics.Debug.WriteLine($"seed preview failed: {ex}");
                }
                finally
                {
                    previewReady.TrySetResult();
                }
                await LoadPreviewAsync();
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
                UpdateShutter();
            }
        }

        private async void FlashShutter()
        {
            // async void: ห้ามโยน exception ออกไป
            try
            {
                shutterFlash.CancelAnimations();
                shutterFlash.Opacity = 0.6;
                shutterFlash.IsVisible = true;
                await shutterFlash.FadeToAsync(0, 200);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"shutter flash failed: {ex}");
            }
            finally
            {
                shutterFlash.IsVisible = false;
            }
        }

        /// <summary>สร้างภาพตัวอย่างตามการหมุนปัจจุบัน (จากต้นฉบับเสมอ)</summary>
        private async Task LoadPreviewAsync()
        {
            if (pending == null)
                return;
            if (!PhotoStore.HasEditPreview(pending.Path))
                await pending.Save; // ไม่มีภาพในหน่วยความจำ — ต้องอ่านจากไฟล์ที่บันทึกเสร็จแล้ว
            var next = await PhotoStore.CreateEditPreviewAsync(pending.Path, editRotation, editFilter);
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

        /// <summary>เริ่มใหม่: ไม่หมุน ไม่ครอบตัด ไม่ใส่ฟิลเตอร์</summary>
        private async Task ResetEditAsync()
        {
            if (pending == null || busyLayer.IsVisible)
                return;
            cropOverlay.Reset();
            if (editRotation == 0 && editFilter == PhotoFilter.None)
                return;
            editRotation = 0;
            editFilter = PhotoFilter.None;
            if (editingItem == null)
                AppSettings.LastPhotoFilter = PhotoFilter.None;
            UpdateFilterButtons();
            busyLayer.IsVisible = true;
            try
            {
                await LoadPreviewAsync();
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("เริ่มใหม่ไม่สำเร็จ", ex.Message, "ตกลง");
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        /// <summary>ปุ่มซ้ายของหน้าตรวจรูป: "ถ่ายใหม่" (รูปเดียว) หรือ "ลบรูปนี้" (รูปในชุด)</summary>
        private void OnReviewSecondary()
        {
            if (busyLayer.IsVisible)
                return;
            if (editingItem is { } item)
            {
                CloseBatchEditor();
                RemoveFromBatch(item);
            }
            else
                Retake();
        }

        /// <summary>ปุ่มขวาของหน้าตรวจรูป: "ใช้รูปนี้" (รูปเดียว) หรือ "เสร็จ" (เก็บการแก้ไขของรูปในชุด)</summary>
        private Task OnReviewPrimaryAsync() => editingItem != null ? SaveBatchEditAsync() : UsePhotoAsync();

        private async Task UsePhotoAsync()
        {
            if (pending == null || busyLayer.IsVisible || completed)
                return;

            busyLayer.IsVisible = true;
            try
            {
                // ปกติบันทึกเสร็จแล้วระหว่างที่ผู้ใช้ดูรูป
                var saved = await pending.Save;
                // ไม่ได้เปิดหน้าแก้ไข: ไม่มีหมุน/ครอบตัด แต่อาจมีฟิลเตอร์ที่แอพที่เรียกขอ (FILTER)
                var rotation = editEnabled ? editRotation : 0;
                var crop = editEnabled && cropOverlay.IsCropped ? cropOverlay.Crop : (RectF?)null;
                if (rotation == 0 && crop == null && editFilter == PhotoFilter.None && request.Stamp == null)
                {
                    Complete([saved]);
                    return;
                }

                var edited = await PhotoStore.ApplyEditAsync(saved, rotation, crop, editFilter, request.Quality, request.Stamp);
                pending = null; // ApplyEditAsync ลบไฟล์เดิมแล้ว
                Complete([edited]);
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("บันทึกรูปไม่สำเร็จ", ex.Message, "ตกลง");
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        private void Retake()
        {
            Discard(pending);
            PhotoStore.Delete(preview?.FilePath);
            pending = null;
            preview = null;
            editRotation = 0;
            cropOverlay.Reset();
            reviewImage.Source = null;
            reviewLayer.IsVisible = false;
        }

        // ===== โหมดหลายรูป =====

        /// <summary>
        /// เพิ่มรูปเข้าชุด: ทำรูปย่อจาก JPEG ในหน่วยความจำ (~50ms) แล้วบันทึกภาพเต็มต่อเบื้องหลัง
        /// (ทีละรูป — <see cref="PhotoStore.StartSave"/>) กดถ่ายรูปถัดไปได้ทันที
        /// </summary>
        private async Task AddToBatchAsync(CapturedPhoto photo)
        {
            var capturedAt = DateTime.Now;
            var thumbTask = PhotoStore.CreateThumbnailAsync(photo);
            var (path, save) = PhotoStore.StartSave(photo, request, thumbTask);
            var item = new BatchItem(new PendingPhoto(path, save), capturedAt);
            try
            {
                item.BaseThumb = item.Thumb = await thumbTask;
            }
            catch (Exception ex)
            {
                // ไม่มีรูปย่อก็ยังใช้รูปได้ — แสดงภาพเต็มแทนเมื่อบันทึกเสร็จ
                System.Diagnostics.Debug.WriteLine($"batch thumbnail failed: {ex}");
            }
            batch.Add(item);
            if (batchFilter != PhotoFilter.None)
                await RenderThumbAsync(item);
            RefreshBatch();
        }

        /// <summary>รูปที่ยังบันทึกไม่เสร็จได้ไม่เกินเท่านี้ — แต่ละรูปถือ JPEG จากกล้องไว้ในหน่วยความจำจนบันทึกเสร็จ</summary>
        private const int MaxPendingSaves = 2;

        /// <summary>
        /// ถ่ายเร็วกว่าที่บันทึกทัน (เช่นกล้องเซ็นเซอร์ใหญ่ หรือเครื่องช้า) — รอให้คิวสั้นลงก่อนเปิดชัตเตอร์อีกครั้ง
        /// ไม่อย่างนั้น JPEG หลายสิบ MB ต่อรูปจะค้างในหน่วยความจำจนแอพเด้ง
        /// </summary>
        private async Task WaitForPendingSavesAsync()
        {
            while (true)
            {
                var pendingSaves = batch.Select(i => i.Photo.Save).Where(t => !t.IsCompleted).ToList();
                if (pendingSaves.Count <= MaxPendingSaves)
                    return;
                await Task.WhenAny(pendingSaves);
            }
        }

        /// <summary>ฟิลเตอร์ที่ใช้จริงกับรูปในชุด: ที่เลือกเฉพาะรูปนั้น หรือฟิลเตอร์ของทั้งชุด</summary>
        private PhotoFilter FilterOf(BatchItem item) => item.Filter ?? batchFilter;

        /// <summary>ทำรูปย่อใหม่ตามการแก้ไขของรูปนั้น (หมุน/ครอบตัด/ฟิลเตอร์)</summary>
        private async Task RenderThumbAsync(BatchItem item)
        {
            if (item.BaseThumb == null)
                return;
            var filter = FilterOf(item);
            string next;
            if (item.Rotation == 0 && item.Crop == null && filter == PhotoFilter.None)
                next = item.BaseThumb;
            else
            {
                try
                {
                    next = await PhotoStore.RenderThumbnailAsync(item.BaseThumb, item.Rotation, item.Crop, filter);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"render batch thumbnail failed: {ex}");
                    return;
                }
            }
            if (item.Thumb != item.BaseThumb)
                PhotoStore.Delete(item.Thumb);
            item.Thumb = next;
        }

        /// <summary>วาดแถบ "เสร็จ (n)" บนหน้ากล้อง และเลขลำดับ/รูปย่อในหน้ารวมรูปตามรายการปัจจุบัน</summary>
        private void RefreshBatch()
        {
            var count = batch.Count;
            closeButton.IsVisible = count == 0;
            batchButton.IsVisible = count > 0;
            modeSwitch.IsVisible = request.AllowModeSwitch && request.MaxPhotos > 1 && count == 0;
            batchButtonLabel.Text = request.Review ? $"เสร็จ ({count})" : $"ส่ง ({count})";
            batchThumb.Source = count > 0 ? ThumbSource(batch[^1]) : null;

            batchTitle.Text = $"{count} รูป";
            batchUseButton.Text = request.OutputPdf ? $"สร้าง PDF {count} หน้า" : $"ใช้ {count} รูป";
            batchUseButton.IsEnabled = count > 0;
            batchMenuButton.IsEnabled = count > 0;
            batchMoreButton.IsEnabled = !BatchFull;

            batchHint.IsVisible = count > 1;
            for (var i = 0; i < count; i++)
                batch[i].Update(i + 1, ThumbSource(batch[i]));
            UpdateShutter();
        }

        private static ImageSource? ThumbSource(BatchItem item) =>
            item.Thumb != null ? ImageSource.FromFile(item.Thumb)
            : item.Photo.Save.IsCompletedSuccessfully ? ImageSource.FromFile(item.Photo.Path)
            : null;

        /// <summary>รูปย่อในหน้ารวมรูป: แตะ = เปิดหน้าแก้ไขรูปนั้น, กดค้างแล้วลาก = เรียงลำดับ, ปุ่มถังขยะ = ลบ</summary>
        private View CreateTile()
        {
            var image = new Image { Aspect = Aspect.AspectFill, HeightRequest = 150, BackgroundColor = Color.FromArgb("#222222") };
            image.SetBinding(Image.SourceProperty, nameof(BatchItem.Source));
            var badge = new Label
            {
                TextColor = Colors.White,
                FontSize = 13,
                Padding = new Thickness(8, 2),
                BackgroundColor = Color.FromArgb("#99000000"),
                HorizontalOptions = LayoutOptions.Start,
                VerticalOptions = LayoutOptions.End
            };
            badge.SetBinding(Label.TextProperty, nameof(BatchItem.Number));
            var delete = new Button
            {
                ImageSource = new FontImageSource { FontFamily = "Material", Glyph = GlyphDelete, Color = Colors.White, Size = 18 },
                BackgroundColor = Color.FromArgb("#99000000"),
                WidthRequest = 36,
                HeightRequest = 36,
                CornerRadius = 18,
                Padding = 0,
                Margin = new Thickness(4),
                HorizontalOptions = LayoutOptions.End,
                VerticalOptions = LayoutOptions.Start
            };
            delete.SetBinding(SemanticProperties.DescriptionProperty, nameof(BatchItem.Number), stringFormat: "ลบรูปที่ {0}");
            var tile = new Border
            {
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                StrokeThickness = 0,
                Margin = new Thickness(4),
                Content = new Grid { Children = { image, badge, delete } }
            };
            delete.Command = new Command(() =>
            {
                if (tile.BindingContext is BatchItem item)
                    RemoveFromBatch(item);
            });
            tile.GestureRecognizers.Add(new TapGestureRecognizer
            {
                Command = new Command(async () =>
                {
                    if (tile.BindingContext is BatchItem item)
                        await OpenBatchEditorAsync(item);
                })
            });
            tile.SetBinding(SemanticProperties.DescriptionProperty, nameof(BatchItem.Number), stringFormat: "รูปที่ {0} แตะเพื่อดู/แก้ไข กดค้างแล้วลากเพื่อเรียงลำดับ");
            return tile;
        }

        private void RemoveFromBatch(BatchItem item)
        {
            if (!batch.Remove(item))
                return;
            DiscardBatchItem(item);
            if (batch.Count == 0)
                batchLayer.IsVisible = false; // ไม่เหลือรูป กลับไปหน้ากล้อง
            RefreshBatch();
        }

        private async Task OpenBatchReviewAsync()
        {
            if (batch.Count == 0 || busyLayer.IsVisible)
                return;
            // REVIEW = false: แอพที่เรียกไม่ต้องการขั้นตรวจรูป — ส่งเลย
            if (!request.Review)
            {
                await FinishBatchAsync();
                return;
            }
            RefreshBatch();
            batchLayer.IsVisible = true;
        }

        private void CloseBatchReview()
        {
            if (busyLayer.IsVisible)
                return;
            batchLayer.IsVisible = false;
        }

        private async Task SetBatchFilterAsync(PhotoFilter filter)
        {
            if (busyLayer.IsVisible || filter == batchFilter)
                return;
            batchFilter = filter;
            AppSettings.LastPhotoFilter = filter;
            UpdateBatchFilterButtons();
            busyLayer.IsVisible = true;
            try
            {
                foreach (var item in batch.Where(i => i.Filter == null))
                    await RenderThumbAsync(item);
                RefreshBatch();
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        /// <summary>เปิดหน้าตรวจ/แก้ไขของรูปหนึ่งในชุด (ใช้หน้าเดียวกับโหมดรูปเดียว)</summary>
        private async Task OpenBatchEditorAsync(BatchItem item)
        {
            if (busyLayer.IsVisible || editingItem != null)
                return;
            await ShowInBatchEditorAsync(item);
        }

        /// <summary>แสดงรูปในหน้าแก้ไข — ใช้ทั้งตอนเปิดจากหน้ารวมรูปและตอนปัดไปรูปอื่น</summary>
        private async Task ShowInBatchEditorAsync(BatchItem item)
        {
            editingItem = item;
            pending = item.Photo;
            editRotation = item.Rotation;
            editFilter = FilterOf(item);
            UpdateFilterButtons();
            SetIcon(retakeButton, GlyphDelete, "ลบรูปนี้");
            useButton.Text = "เสร็จ";
            editPosition.IsVisible = batch.Count > 1;
            editPosition.Text = $"{batch.IndexOf(item) + 1} / {batch.Count}  ·  ปัดซ้าย/ขวาเพื่อไปรูปอื่น";
            busyLayer.IsVisible = true;
            try
            {
                await LoadPreviewAsync();
                cropOverlay.Reset();
                if (item.Crop is { } crop)
                    cropOverlay.Crop = crop;
                reviewLayer.IsVisible = true;
            }
            catch (Exception ex)
            {
                CloseBatchEditor();
                await DisplayAlertAsync("เปิดรูปไม่สำเร็จ", ex.Message, "ตกลง");
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        /// <summary>ปัดในหน้าแก้ไข: เก็บการแก้ไขของรูปนี้ แล้วเปิดรูปถัดไป (1) / ก่อนหน้า (-1)</summary>
        private async Task SwipeBatchEditorAsync(int step)
        {
            if (editingItem is not { } item || busyLayer.IsVisible || completed || !reviewLayer.IsVisible)
                return;
            var index = batch.IndexOf(item) + step;
            if (index < 0 || index >= batch.Count)
            {
                if (batch.Count > 1)
                    Toast.Show(step > 0 ? "รูปสุดท้ายแล้ว" : "รูปแรกแล้ว");
                return;
            }
            busyLayer.IsVisible = true;
            try
            {
                StoreBatchEdit(item);
                await RenderThumbAsync(item);
                RefreshBatch();
                PhotoStore.ReleaseEditPreview(item.Photo.Path);
                await ShowInBatchEditorAsync(batch[index]);
            }
            catch (Exception ex)
            {
                // เรียกจาก event (async void): exception ที่หลุดจะทำให้แอปเด้ง
                System.Diagnostics.Debug.WriteLine($"swipe to photo failed: {ex}");
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        /// <summary>จำการแก้ไขบนหน้าจอไว้กับรูป (ใส่จริงตอน "ใช้ n รูป")</summary>
        private void StoreBatchEdit(BatchItem item)
        {
            item.Rotation = editEnabled ? editRotation : 0;
            item.Crop = editEnabled && cropOverlay.IsCropped ? cropOverlay.Crop : null;
            // เท่ากับฟิลเตอร์ของทั้งชุด = ไม่ได้เลือกเฉพาะ (เปลี่ยนฟิลเตอร์ทั้งชุดทีหลังแล้วรูปนี้เปลี่ยนตาม)
            item.Filter = editFilter == batchFilter ? null : editFilter;
        }

        /// <summary>"เสร็จ" ในหน้าแก้ไขของรูปในชุด: เก็บการแก้ไขไว้ (ใช้จริงตอน "ใช้ n รูป") แล้วกลับหน้ารวมรูป</summary>
        private async Task SaveBatchEditAsync()
        {
            if (editingItem is not { } item || busyLayer.IsVisible)
                return;
            StoreBatchEdit(item);
            CloseBatchEditor();
            busyLayer.IsVisible = true;
            try
            {
                await RenderThumbAsync(item);
                RefreshBatch();
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        private void CloseBatchEditor()
        {
            if (editingItem is not { } item)
                return;
            reviewLayer.IsVisible = false;
            reviewImage.Source = null;
            PhotoStore.Delete(preview?.FilePath);
            preview = null;
            PhotoStore.ReleaseEditPreview(item.Photo.Path);
            pending = null;
            editingItem = null;
            cropOverlay.Reset();
            SetIcon(retakeButton, GlyphRetake, "ถ่ายใหม่");
            useButton.Text = "ใช้รูปนี้";
            editPosition.IsVisible = false;
        }

        /// <summary>เมนู ⋮ ของหน้ารวมรูป</summary>
        private async Task ShowBatchMenuAsync()
        {
            // async void ผ่าน Command: exception ที่หลุดจะทำให้แอปเด้ง
            try
            {
                if (batch.Count == 0 || busyLayer.IsVisible || completed)
                    return;
                const string exportPdf = "Export เป็น PDF";
                var choice = await DisplayActionSheetAsync(null, "ยกเลิก", null, exportPdf);
                if (choice != exportPdf)
                    return;

                var page = new PdfExportPage(batch.Select(ThumbSource).ToList());
                await Navigation.PushModalAsync(page, animated: true);
                if (await page.Result is { } options)
                    await FinishBatchAsync(options);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"batch menu failed: {ex}");
            }
        }

        /// <summary>
        /// "ใช้ n รูป": รอให้ทุกรูปบันทึกเสร็จ ใส่การแก้ไขของแต่ละรูป (จากต้นฉบับ) แล้วส่งทั้งชุดตามลำดับในหน้ารวมรูป
        /// ล้มเหลวกลางทาง: รูปที่ทำเสร็จแล้วจำผลไว้ กดใหม่จะไม่ทำซ้ำ
        /// </summary>
        private async Task FinishBatchAsync(PdfOptions? pdf = null)
        {
            if (batch.Count == 0 || busyLayer.IsVisible || completed)
                return;
            PdfOptions = pdf;
            busyLayer.IsVisible = true;
            try
            {
                var results = new List<PhotoResult>();
                foreach (var item in batch)
                {
                    if (item.Result == null)
                    {
                        var saved = await item.Photo.Save;
                        var filter = FilterOf(item);
                        var rotation = editEnabled ? item.Rotation : 0;
                        var crop = editEnabled ? item.Crop : null;
                        // header/footer ใส่ในขั้นเดียวกับการแก้ไข — Result เก็บไว้ กดซ้ำหลังล้มกลางทางจึงไม่ประทับซ้ำ
                        item.Result = rotation == 0 && crop == null && filter == PhotoFilter.None && request.Stamp == null
                            ? saved
                            : await PhotoStore.ApplyEditAsync(saved, rotation, crop, filter, request.Quality, request.Stamp);
                    }
                    results.Add(item.Result);
                }
                // รูปที่จะรวมเป็น PDF ไม่ต้องเปลี่ยนชื่อ (ไฟล์รูปถูกลบหลังสร้าง PDF)
                if (pdf == null && !request.OutputPdf)
                    results = await ApplyOrderToFilesAsync(results);
                // ลำดับหน้าที่ผู้ใช้ลากเรียงในหน้า Export
                Complete(pdf?.Arrange(results) ?? results);
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("บันทึกรูปไม่สำเร็จ", ex.Message, "ตกลง");
            }
            finally
            {
                busyLayer.IsVisible = false;
            }
        }

        /// <summary>
        /// ผู้ใช้เรียงรูปใหม่: แจกเวลาถ่ายของทั้งชุดใหม่ตามลำดับที่เรียง (รูปแรกได้เวลาแรกสุด) แล้วแก้ชื่อไฟล์และวันที่ของไฟล์ตาม
        /// — แอพอื่นที่เรียงตามชื่อหรือวันที่จึงได้ลำดับเดียวกัน; ไม่ได้เรียงใหม่ = ไม่แตะไฟล์
        /// </summary>
        private async Task<List<PhotoResult>> ApplyOrderToFilesAsync(List<PhotoResult> results)
        {
            var items = batch.ToList();
            if (!items.Zip(items.Skip(1)).Any(p => p.First.CapturedAt > p.Second.CapturedAt))
                return results;

            var times = items.Select(i => i.CapturedAt).Order().ToList();
            // วันที่ในคลังภาพละเอียดแค่วินาที — ห่างกันอย่างน้อย 1 วินาทีจะได้ไม่เท่ากัน
            for (var i = 1; i < times.Count; i++)
                if (times[i] < times[i - 1].AddSeconds(1))
                    times[i] = times[i - 1].AddSeconds(1);

            // ห้ามใช้ชื่อเดิมของรูปอื่นในชุด: ลบรูปหนึ่งหลังล้มกลางทางจะไปลบไฟล์ของอีกรูป
            var reserved = items.Select(i => i.Photo.Path).ToHashSet();
            for (var i = 0; i < items.Count; i++)
                items[i].Result = await PhotoStore.RetimeAsync(items[i].Result!, times[i], reserved);
            return items.Select(i => i.Result!).ToList();
        }

        /// <summary>ทิ้งรูปในชุด: ไฟล์ภาพเต็ม (หลังบันทึกเสร็จ) และรูปย่อ</summary>
        private static void DiscardBatchItem(BatchItem item)
        {
            if (item.Result != null && item.Result.FilePath != item.Photo.Path)
                PhotoStore.Delete(item.Result.FilePath);
            Discard(item.Photo);
            DeleteThumbs(item);
        }

        private static void DeleteThumbs(BatchItem item)
        {
            if (item.Thumb != item.BaseThumb)
                PhotoStore.Delete(item.Thumb);
            PhotoStore.Delete(item.BaseThumb);
        }

        /// <summary>ทิ้งรูปที่ยังไม่ได้ใช้ — รอให้บันทึกเสร็จก่อนแล้วค่อยลบไฟล์</summary>
        private static void Discard(PendingPhoto? photo)
        {
            if (photo == null)
                return;
            PhotoStore.ReleaseEditPreview(photo.Path);
            photo.Save.ContinueWith(_ => PhotoStore.Delete(photo.Path), TaskScheduler.Default);
        }

        private sealed record PendingPhoto(string Path, Task<PhotoResult> Save);

        /// <summary>รูปหนึ่งในชุด — การแก้ไขเก็บไว้ก่อน ใส่จริงตอน "ใช้ n รูป"</summary>
        private sealed class BatchItem(PendingPhoto photo, DateTime capturedAt) : System.ComponentModel.INotifyPropertyChanged
        {
            private string? sourcePath;

            public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

            public PendingPhoto Photo { get; } = photo;
            /// <summary>เวลาที่ถ่ายจริง</summary>
            public DateTime CapturedAt { get; } = capturedAt;
            /// <summary>ลำดับในหน้ารวมรูป (1..n)</summary>
            public int Number { get; private set; }
            /// <summary>รูปที่แสดงในหน้ารวมรูป</summary>
            public ImageSource? Source { get; private set; }

            public void Update(int number, ImageSource? source)
            {
                if (Number != number)
                {
                    Number = number;
                    PropertyChanged?.Invoke(this, new(nameof(Number)));
                }
                // ไฟล์เดิม = ไม่โหลดรูปซ้ำ (กันภาพกะพริบ)
                var path = (source as FileImageSource)?.File;
                if (path != sourcePath)
                {
                    sourcePath = path;
                    Source = source;
                    PropertyChanged?.Invoke(this, new(nameof(Source)));
                }
            }

            /// <summary>รูปย่อตั้งตรง ไม่มีการแก้ไข</summary>
            public string? BaseThumb { get; set; }
            /// <summary>รูปย่อตามการแก้ไขปัจจุบัน</summary>
            public string? Thumb { get; set; }
            public int Rotation { get; set; }
            public RectF? Crop { get; set; }
            /// <summary>ฟิลเตอร์ที่เลือกเฉพาะรูปนี้ — null = ตามฟิลเตอร์ของทั้งชุด</summary>
            public PhotoFilter? Filter { get; set; }
            /// <summary>ผลหลังใส่การแก้ไขแล้ว (ตอน "ใช้ n รูป")</summary>
            public PhotoResult? Result { get; set; }
        }

        private void ReleaseCamera()
        {
            if (camera == null)
                return;
            var view = camera;
            camera = null;
            view.ZoomChanged -= OnZoomChanged;
            view.ExposureChanged -= OnExposureChanged;
            zoomSlider.Hide();
            exposureSlider.Hide();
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

        private void Complete(IReadOnlyList<PhotoResult>? results)
        {
            if (completed)
                return;
            completed = true;

            if (results == null)
            {
                // ยกเลิก — ทิ้งรูปที่ยังไม่ได้ใช้ทั้งหมด
                if (editingItem == null)
                    Discard(pending);
                foreach (var item in batch)
                    DiscardBatchItem(item);
            }
            else
            {
                PhotoStore.ReleaseEditPreview(pending?.Path);
                foreach (var item in batch)
                    DeleteThumbs(item);
            }
            batch.Clear();
            PhotoStore.Delete(preview?.FilePath);
            pending = null;
            preview = null;
            editingItem = null;

            ReleaseCamera();
            Completed?.Invoke(this, results);
        }
    }
}
