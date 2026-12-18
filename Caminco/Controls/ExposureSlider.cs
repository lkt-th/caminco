namespace Caminco.Controls
{
    /// <summary>
    /// แถบปรับแสง (exposure compensation) แนวตั้งชิดขวาของหน้ากล้อง — บน = สว่างขึ้น, ล่าง = มืดลง, กลาง = 0
    /// ดูดเข้า 0 เมื่อใกล้พอ, แตะไอคอนดวงอาทิตย์เพื่อกลับเป็น 0 — ซ่อนตัวเองถ้ากล้องปรับแสงไม่ได้
    /// <para>
    /// MAUI ไม่มี slider แนวตั้ง จึงหมุน slider แนวนอน -90° ซึ่งต้องวางใน Grid ที่กว้างเต็มจอ (ในกล่องแคบ layout
    /// จะบีบความกว้างก่อนหมุน) — ใช้ <see cref="AddTo"/> ใส่พื้นหลังและ slider ลงใน Grid หลักของหน้า
    /// โดยไม่ห่อด้วย layout เต็มจออีกชั้น เพื่อไม่ให้บังการแตะโฟกัส/บีบนิ้วบนภาพกล้อง
    /// </para>
    /// </summary>
    public sealed class ExposureSlider
    {
        private const double TrackLength = 220;
        private const double PanelWidth = 48;
        private const double PanelRight = 12;
        /// <summary>ระยะดูดเข้า 0 (สัดส่วนของความยาว slider)</summary>
        private const double SnapDistance = 0.04;

        private readonly Slider slider;
        private readonly Border background;
        private readonly Label valueLabel;
        private bool dragging;
        private bool syncing;
        private int min, max;
        private double step;
        private int sent = int.MinValue;
        private bool atZero = true;
        /// <summary>กล้องรายงานว่าปรับแสงได้</summary>
        private bool available;
        private bool enabled = true;

        /// <summary>
        /// ผู้ใช้เปิดแถบปรับแสงไว้ (ปุ่มเมนูบนหน้ากล้อง) — แสดงจริงเมื่อกล้องรองรับด้วย
        /// ปิดแถบ = กลับเป็นค่าแสงปกติด้วย (ไม่มีทางอื่นให้ปรับคืน)
        /// </summary>
        public bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                if (!enabled && available && sent != 0)
                    Reset();
                background.IsVisible = slider.IsVisible = enabled && available;
            }
        }

        /// <summary>ผู้ใช้เลื่อนแถบ — ค่า exposure compensation index ที่ต้องการ (ในช่วงล่าสุดที่ส่งให้ <see cref="Update"/>)</summary>
        public event EventHandler<int>? IndexRequested;

        public ExposureSlider()
        {
            var overlay = (Color)Application.Current!.Resources["CameraOverlay"];
            var primary = (Color)Application.Current.Resources["Primary"];

            slider = new Slider
            {
                IsVisible = false,
                WidthRequest = TrackLength,
                Rotation = -90,
                HorizontalOptions = LayoutOptions.End,
                VerticalOptions = LayoutOptions.Center,
                TranslationX = TrackLength / 2 - (PanelRight + PanelWidth / 2),
                MinimumTrackColor = primary,
                MaximumTrackColor = Color.FromArgb("#80FFFFFF"),
                ThumbColor = Colors.White
            };
            SemanticProperties.SetDescription(slider, "ปรับแสง");
            slider.ValueChanged += (_, e) => OnSliderChanged(e.NewValue);
            slider.DragStarted += (_, _) => dragging = true;
            slider.DragCompleted += (_, _) => dragging = false;

            var sun = new Label
            {
                Text = "\ue430", // wb_sunny
                FontFamily = "Material",
                FontSize = 22,
                TextColor = Colors.White,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                HeightRequest = 32
            };
            SemanticProperties.SetDescription(sun, "ค่าแสงปกติ");
            sun.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(Reset) });

            valueLabel = new Label
            {
                Text = Format(0),
                TextColor = Colors.White,
                FontSize = 12,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                HeightRequest = 24
            };
            Grid.SetRow(valueLabel, 2);

            background = new Border
            {
                IsVisible = false,
                StrokeThickness = 0,
                BackgroundColor = overlay,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = PanelWidth / 2 },
                WidthRequest = PanelWidth,
                HeightRequest = TrackLength + 64,
                Padding = new Thickness(0, 6),
                HorizontalOptions = LayoutOptions.End,
                VerticalOptions = LayoutOptions.Center,
                Margin = new Thickness(0, 0, PanelRight, 0),
                // ไอคอนเหนือแท่ง ตัวเลขใต้แท่ง — แท่ง (slider ที่หมุน) อยู่กึ่งกลางพอดี
                Content = new Grid
                {
                    RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
                    Children = { sun, valueLabel }
                }
            };
        }

        /// <summary>ใส่ลงใน Grid หลักของหน้า (เต็มจอ) — ใส่หลังภาพกล้อง และก่อนชั้นที่ต้องการให้บังแถบ</summary>
        public void AddTo(Grid root)
        {
            root.Children.Add(background);
            root.Children.Add(slider);
        }

        /// <summary>สถานะปรับแสงจากกล้อง — ช่วง index และขนาดขั้น (EV ต่อ 1 index)</summary>
        public void Update(int index, int minIndex, int maxIndex, double stepEv)
        {
            var supported = maxIndex > minIndex && stepEv > 0;
            available = supported;
            background.IsVisible = slider.IsVisible = enabled && supported;
            if (!supported)
                return;
            min = minIndex;
            max = maxIndex;
            step = stepEv;
            if (dragging)
                return;
            sent = index;
            atZero = index == 0;
            valueLabel.Text = Format(index * step);
            SetSliderSilently(ToSlider(index));
        }

        public void Hide()
        {
            available = false;
            background.IsVisible = slider.IsVisible = false;
        }

        /// <summary>แตะไอคอน — กลับเป็นค่าแสงปกติ (0)</summary>
        private void Reset()
        {
            if (max <= min)
                return;
            SetSliderSilently(ToSlider(0));
            Request(0);
        }

        private void OnSliderChanged(double value)
        {
            if (syncing || max <= min)
                return;

            var index = (int)Math.Round(min + value * (max - min));
            // ดูดเข้า 0 พร้อมสั่นเบา ๆ ตอนเข้าจุด
            if (Math.Abs(value - ToSlider(0)) < SnapDistance)
            {
                index = 0;
                SetSliderSilently(ToSlider(0));
            }
            Request(index);
        }

        private void Request(int index)
        {
            var zero = index == 0;
            if (zero && !atZero)
                TickHaptic();
            atZero = zero;

            valueLabel.Text = Format(index * step);
            if (index == sent)
                return;
            sent = index;
            IndexRequested?.Invoke(this, index);
        }

        private double ToSlider(int index) => max <= min ? 0.5 : (index - min) / (double)(max - min);

        private static string Format(double ev) => Math.Abs(ev) < 0.05 ? "0" : ev.ToString("+0.0;-0.0");

        private void SetSliderSilently(double value)
        {
            syncing = true;
            try
            {
                slider.Value = value;
            }
            finally
            {
                syncing = false;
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
    }
}
