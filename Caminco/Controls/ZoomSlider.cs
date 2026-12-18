namespace Caminco.Controls
{
    /// <summary>
    /// แถบซูมแนวนอนกลางจอด้านล่าง (ซ้าย = ซูมออกสุด, ขวา = ซูมเข้าสุด) — เท่าซูมปัจจุบันทางซ้าย, ตัวเลขแต่ละระดับเหนือแท่ง
    /// สเกล log และดูดเข้าจุดเท่าเต็ม (1x, 2x, 3x …) พร้อมสั่นเบา ๆ — ใช้ทั้งหน้าถ่ายรูปและหน้าสแกน
    /// วางไว้เหนือแถบปุ่มด้านล่างของหน้า (ซ่อนตัวเองจนกว่ากล้องจะรายงานว่าซูมได้)
    /// </summary>
    public sealed class ZoomSlider : ContentView
    {
        private const double TrackLength = 240;
        /// <summary>ช่วงที่ thumb เลื่อนได้จริงสั้นกว่า slider ข้างละเท่านี้ (padding ของ SeekBar บน Android)</summary>
        private const double TrackInset = 16;
        /// <summary>ตัวเลขระดับห่างกันอย่างน้อยเท่านี้ (ใกล้กว่านี้ข้ามบางตัว ไม่ให้ซ้อนกัน)</summary>
        private const double TickMinGap = 18;
        private const double TickWidth = 28;
        private const double TickHeight = 16;
        /// <summary>ระยะดูดเข้าจุด snap (สัดส่วนของความยาว slider)</summary>
        private const double SnapDistance = 0.03;

        private readonly Slider slider;
        private readonly Label label;
        /// <summary>ตัวเลขแต่ละระดับ (0.5, 1, 2, 3 …) เหนือแท่ง — แตะเพื่อไประดับนั้น</summary>
        private readonly AbsoluteLayout ticks;
        private (double Min, double Max) tickRange;
        /// <summary>ผู้ใช้กำลังลาก — ไม่เอาค่าจากกล้อง (ที่ตามหลังอยู่) มาทับ ไม่งั้น slider กระตุก</summary>
        private bool dragging;
        /// <summary>กำลังตั้งค่า slider เอง — ไม่ต้องสั่งซูมกลับ</summary>
        private bool syncing;
        private double min = 1, max = 1;
        private double? snapped;
        private double sent = double.NaN;
        /// <summary>กล้องรายงานว่าซูมได้</summary>
        private bool available;
        private bool enabled = true;

        /// <summary>ผู้ใช้เปิดแถบซูมไว้ (ปุ่มเมนูบนหน้ากล้อง) — แสดงจริงเมื่อกล้องซูมได้ด้วย</summary>
        public bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                IsVisible = enabled && available;
            }
        }

        /// <summary>ผู้ใช้เลื่อน slider/แตะตัวเลข — เท่าซูมที่ต้องการ (อยู่ในช่วงล่าสุดที่ส่งให้ <see cref="Update"/>)</summary>
        public event EventHandler<double>? ZoomRequested;

        public ZoomSlider()
        {
            var overlay = (Color)Application.Current!.Resources["CameraOverlay"];
            var primary = (Color)Application.Current.Resources["Primary"];

            IsVisible = false; // แสดงเมื่อกล้องรายงานว่าซูมได้แล้วเท่านั้น
            HorizontalOptions = LayoutOptions.Center;

            slider = new Slider
            {
                Minimum = 0,
                Maximum = 1,
                WidthRequest = TrackLength,
                MinimumTrackColor = primary,
                MaximumTrackColor = Color.FromArgb("#80FFFFFF"),
                ThumbColor = Colors.White
            };
            SemanticProperties.SetDescription(slider, "ซูม");
            slider.ValueChanged += (_, e) => OnSliderChanged(e.NewValue);
            slider.DragStarted += (_, _) => dragging = true;
            slider.DragCompleted += (_, _) => dragging = false;

            ticks = new AbsoluteLayout { WidthRequest = TrackLength, HeightRequest = TickHeight };
            Grid.SetColumn(ticks, 1);
            Grid.SetColumn(slider, 1);
            Grid.SetRow(slider, 1);

            label = new Label
            {
                Text = Format(1),
                TextColor = Colors.White,
                FontSize = 14,
                WidthRequest = 44,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };
            Grid.SetRowSpan(label, 2);

            Content = new Border
            {
                StrokeThickness = 0,
                BackgroundColor = overlay,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 24 },
                Padding = new Thickness(8, 4, 12, 2),
                Content = new Grid
                {
                    ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto) },
                    RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) },
                    Children = { label, ticks, slider }
                }
            };
        }

        /// <summary>สถานะซูมจากกล้อง — ซ่อนถ้ากล้องซูมไม่ได้ (หรือยังไม่รู้ช่วง)</summary>
        public void Update(double ratio, double minRatio, double maxRatio)
        {
            var canZoom = minRatio > 0 && maxRatio > minRatio + 0.01;
            available = canZoom;
            IsVisible = enabled && canZoom;
            if (!canZoom)
                return;
            min = minRatio;
            max = maxRatio;
            if (tickRange != (min, max))
                BuildTicks();
            if (dragging)
                return;
            sent = ratio;
            label.Text = Format(ratio);
            SetSliderSilently(ToSlider(ratio));
        }

        /// <summary>ซ่อน (เช่น ปิดกล้อง) — แสดงอีกครั้งเมื่อ <see cref="Update"/> ได้ช่วงซูมที่ใช้ได้</summary>
        public void Hide()
        {
            available = false;
            IsVisible = false;
        }

        /// <summary>
        /// ตัวเลขระดับ: ค่าต่ำสุด (ถ้าต่ำกว่า 1 เช่น 0.5) และทุกเท่าเต็มจนถึงค่าสูงสุด — สเกล log ทำให้ระดับสูง ๆ ชิดกัน
        /// จึงเก็บตัวที่ห่างจากตัวก่อนหน้าพอเท่านั้น (ค่าสูงสุดแสดงเสมอ แทนตัวก่อนหน้าที่ชิดเกินไป)
        /// </summary>
        private void BuildTicks()
        {
            tickRange = (min, max);
            ticks.Children.Clear();

            var points = new List<double>();
            if (min < 0.95)
                points.Add(min);
            for (var point = Math.Ceiling(min); point <= max + 0.001; point++)
                points.Add(point);

            var travel = TrackLength - 2 * TrackInset;
            var kept = new List<(double Ratio, double X)>();
            foreach (var point in points)
            {
                var x = TrackInset + ToSlider(point) * travel;
                var isLast = point == points[^1];
                if (kept.Count > 0 && x - kept[^1].X < TickMinGap)
                {
                    if (!isLast)
                        continue;
                    kept.RemoveAt(kept.Count - 1); // ค่าสูงสุดสำคัญกว่าตัวที่ชิดอยู่
                }
                kept.Add((point, x));
            }

            foreach (var (ratio, x) in kept)
            {
                var tick = new Label
                {
                    Text = ratio < 1 ? $"{ratio:0.0}" : $"{ratio:0}",
                    TextColor = Color.FromArgb("#D9FFFFFF"),
                    FontSize = 11,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                };
                var target = ratio;
                tick.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => JumpTo(target)) });
                AbsoluteLayout.SetLayoutBounds(tick, new Rect(x - TickWidth / 2, 0, TickWidth, TickHeight));
                ticks.Children.Add(tick);
            }
        }

        /// <summary>แตะตัวเลขระดับ — ไปที่ระดับนั้นทันที</summary>
        private void JumpTo(double ratio)
        {
            SetSliderSilently(ToSlider(ratio));
            snapped = ratio;
            label.Text = Format(ratio);
            TickHaptic();
            if (Math.Abs(ratio - sent) < 0.001)
                return;
            sent = ratio;
            ZoomRequested?.Invoke(this, ratio);
        }

        private void OnSliderChanged(double value)
        {
            if (syncing || max <= min)
                return;

            var ratio = FromSlider(value);
            // ดูดเข้าจุดเท่าเต็มเมื่อใกล้พอ พร้อมสั่นเบา ๆ ตอนเข้าจุด
            double? snap = null;
            for (var point = Math.Ceiling(min); point <= max; point++)
            {
                if (Math.Abs(ToSlider(point) - value) < SnapDistance)
                {
                    snap = point;
                    break;
                }
            }
            if (snap is { } snapPoint)
            {
                ratio = snapPoint;
                SetSliderSilently(ToSlider(snapPoint));
                if (snapped != snapPoint)
                    TickHaptic();
            }
            snapped = snap;

            label.Text = Format(ratio);
            if (Math.Abs(ratio - sent) < 0.001)
                return;
            sent = ratio;
            ZoomRequested?.Invoke(this, ratio);
        }

        /// <summary>สเกล log: ระยะเท่ากันบน slider = ขยายเท่ากัน (0.5→1 ยาวเท่า 1→2, 2→4)</summary>
        private double ToSlider(double ratio)
            => max <= min ? 0 : Math.Clamp(Math.Log(ratio / min) / Math.Log(max / min), 0, 1);

        private double FromSlider(double value) => min * Math.Pow(max / min, value);

        private static string Format(double ratio) => $"{ratio:0.0}x";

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
