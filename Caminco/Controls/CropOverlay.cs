namespace Caminco.Controls
{
    /// <summary>
    /// กรอบครอบตัดวางทับรูป (รูปแสดงแบบ AspectFit ในพื้นที่เดียวกัน) — ลากมุมเพื่อปรับขนาด ลากในกรอบเพื่อย้าย
    /// <see cref="Crop"/> เป็นสัดส่วน 0..1 ของรูป (ไม่ขึ้นกับขนาดจอ)
    /// ซูม: บีบ/ถ่างสองนิ้ว (เลื่อนไปพร้อมกัน), แตะสองครั้ง = ซูม/กลับขนาดเดิม, ลากนิ้วเดียวนอกกรอบ = เลื่อนรูปที่ซูมอยู่
    /// ปัดซ้าย/ขวานิ้วเดียวตอนไม่ได้ซูม (นอกกรอบที่ครอบตัดไว้) = <see cref="Swiped"/>
    /// รูปจริง (<see cref="ZoomTarget"/>) ถูกขยาย/เลื่อนด้วย Scale/Translation ให้ตรงกับที่วาดกรอบ
    /// </summary>
    public class CropOverlay : GraphicsView, IDrawable
    {
        /// <summary>ด้านที่เล็กที่สุดของกรอบ (สัดส่วนของรูป)</summary>
        private const float MinSize = 0.1f;
        private const float HandleHitRadius = 36;
        private const float MaxZoom = 5;
        private const float DoubleTapZoom = 2.5f;
        /// <summary>ขยับน้อยกว่านี้ (px) และสั้นกว่า <see cref="TapMaxDuration"/> = แตะ</summary>
        private const float TapSlop = 12;
        /// <summary>ระยะปัดแนวนอนขั้นต่ำ</summary>
        private const float SwipeDistance = 60;
        private static readonly TimeSpan TapMaxDuration = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan DoubleTapInterval = TimeSpan.FromMilliseconds(300);

        private Size imageSize;
        private RectF crop = new(0, 0, 1, 1);

        private enum DragMode { None, Move, TopLeft, TopRight, BottomLeft, BottomRight, Pan, Pinch }
        private DragMode mode;
        private PointF dragStart;
        private RectF cropAtStart;
        private bool cropEnabled = true;

        // ซูม: ขยายรอบจุดกลางของพื้นที่ แล้วเลื่อนด้วย pan (px บนจอ)
        private float zoom = 1;
        private PointF pan;
        private float zoomAtStart;
        private PointF panAtStart;
        private float pinchDistance;
        private PointF pinchCenter;

        // แยกแตะ/แตะสองครั้ง
        private DateTime touchDownAt;
        private PointF touchDownPoint;
        private bool movedSinceDown;
        private bool multiTouchSinceDown;
        /// <summary>นิ้วที่ลงไม่ได้ลากกรอบ/เลื่อนรูป — อาจเป็นการปัด</summary>
        private bool canSwipe;
        private PointF lastPoint;
        private DateTime lastTapAt;
        private PointF lastTapPoint;

        public event EventHandler? CropChanged;

        /// <summary>ปัดเปลี่ยนรูป: 1 = ปัดซ้าย (รูปถัดไป), -1 = ปัดขวา (รูปก่อนหน้า)</summary>
        public event EventHandler<int>? Swiped;

        public CropOverlay()
        {
            Drawable = this;
            BackgroundColor = Colors.Transparent;
            StartInteraction += OnStart;
            DragInteraction += OnDrag;
            EndInteraction += OnEnd;
            CancelInteraction += (_, _) =>
            {
                mode = DragMode.None;
                canSwipe = false;
            };
        }

        /// <summary>view ของรูปที่ต้องขยาย/เลื่อนตามการซูม (อยู่ในพื้นที่เดียวกับ overlay)</summary>
        public VisualElement? ZoomTarget { get; set; }

        /// <summary>false = ไม่แสดง/ไม่ให้ลากกรอบครอบตัด (ยังซูมดูรูปได้)</summary>
        public bool CropEnabled
        {
            get => cropEnabled;
            set { cropEnabled = value; Invalidate(); }
        }

        public bool IsZoomed => zoom > 1.001f;

        /// <summary>กลับขนาดเดิม (ไม่ซูม)</summary>
        public void ResetZoom() => SetZoom(1, PointF.Zero);

        private void SetZoom(float value, PointF offset)
        {
            zoom = Math.Clamp(value, 1, MaxZoom);
            pan = ClampPan(offset);
            if (ZoomTarget is { } target)
            {
                target.AnchorX = 0.5;
                target.AnchorY = 0.5;
                target.Scale = zoom;
                target.TranslationX = pan.X;
                target.TranslationY = pan.Y;
            }
            Invalidate();
        }

        /// <summary>เลื่อนได้เท่าที่รูปที่ขยายแล้วยังเต็มพื้นที่ (ไม่ให้เลื่อนจนเห็นขอบว่าง)</summary>
        private PointF ClampPan(PointF offset)
        {
            var bounds = ViewBounds;
            var image = FitRect(bounds);
            if (image.Width <= 0)
                return PointF.Zero;
            static float Limit(float imageSize, float viewSize, float z) => Math.Max(0, (imageSize * z - viewSize) / 2);
            var maxX = Limit(image.Width, bounds.Width, zoom);
            var maxY = Limit(image.Height, bounds.Height, zoom);
            return new PointF(Math.Clamp(offset.X, -maxX, maxX), Math.Clamp(offset.Y, -maxY, maxY));
        }

        /// <summary>ขนาด (px) ของรูปที่แสดงอยู่ — ใช้คำนวณตำแหน่งรูปบนจอ</summary>
        public Size ImageSize
        {
            get => imageSize;
            set { imageSize = value; Invalidate(); }
        }

        /// <summary>กรอบครอบตัด (สัดส่วน 0..1 ของรูป)</summary>
        public RectF Crop
        {
            get => crop;
            set { crop = value; Invalidate(); CropChanged?.Invoke(this, EventArgs.Empty); }
        }

        /// <summary>ผู้ใช้ปรับกรอบแล้ว (ไม่ใช่ทั้งรูป)</summary>
        public bool IsCropped => crop.X > 0.001f || crop.Y > 0.001f || crop.Width < 0.999f || crop.Height < 0.999f;

        /// <summary>ไม่ครอบตัด และไม่ซูม</summary>
        public void Reset()
        {
            Crop = new RectF(0, 0, 1, 1);
            ResetZoom();
        }

        /// <summary>ตำแหน่งรูปบนจอ รวมการซูม/เลื่อน</summary>
        private RectF ImageRect(RectF bounds)
        {
            var fit = FitRect(bounds);
            if (fit.Width <= 0)
                return fit;
            var cx = bounds.Center.X;
            var cy = bounds.Center.Y;
            return new RectF(
                cx + (fit.X - cx) * zoom + pan.X,
                cy + (fit.Y - cy) * zoom + pan.Y,
                fit.Width * zoom,
                fit.Height * zoom);
        }

        /// <summary>ตำแหน่งรูปบนจอก่อนซูม (เหมือน Image แบบ AspectFit)</summary>
        private RectF FitRect(RectF bounds)
        {
            if (imageSize.Width <= 0 || imageSize.Height <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
                return RectF.Zero;
            var scale = (float)Math.Min(bounds.Width / imageSize.Width, bounds.Height / imageSize.Height);
            var w = (float)imageSize.Width * scale;
            var h = (float)imageSize.Height * scale;
            return new RectF(bounds.X + (bounds.Width - w) / 2, bounds.Y + (bounds.Height - h) / 2, w, h);
        }

        private RectF ViewBounds => new(0, 0, (float)Width, (float)Height);

        private static RectF ToScreen(RectF image, RectF c)
            => new(image.X + c.X * image.Width, image.Y + c.Y * image.Height, c.Width * image.Width, c.Height * image.Height);

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            if (!cropEnabled)
                return;
            var image = ImageRect(ViewBounds);
            if (image.Width <= 0)
                return;
            var r = ToScreen(image, crop);

            // ทำมืดส่วนที่ถูกตัดทิ้ง
            canvas.FillColor = Color.FromArgb("#A6000000");
            canvas.FillRectangle(image.X, image.Y, image.Width, r.Top - image.Y);
            canvas.FillRectangle(image.X, r.Bottom, image.Width, image.Bottom - r.Bottom);
            canvas.FillRectangle(image.X, r.Top, r.Left - image.X, r.Height);
            canvas.FillRectangle(r.Right, r.Top, image.Right - r.Right, r.Height);

            // เส้นแบ่ง 3 ส่วน
            canvas.StrokeColor = Color.FromArgb("#66FFFFFF");
            canvas.StrokeSize = 1;
            for (var i = 1; i < 3; i++)
            {
                canvas.DrawLine(r.Left + r.Width * i / 3, r.Top, r.Left + r.Width * i / 3, r.Bottom);
                canvas.DrawLine(r.Left, r.Top + r.Height * i / 3, r.Right, r.Top + r.Height * i / 3);
            }

            // กรอบ
            canvas.StrokeColor = Colors.White;
            canvas.StrokeSize = 2;
            canvas.DrawRectangle(r);

            // มุม (ตัว L หนา)
            const float len = 22;
            canvas.StrokeSize = 5;
            canvas.StrokeLineCap = LineCap.Round;
            void Corner(float x, float y, float dx, float dy)
            {
                canvas.DrawLine(x, y, x + dx * len, y);
                canvas.DrawLine(x, y, x, y + dy * len);
            }
            Corner(r.Left, r.Top, 1, 1);
            Corner(r.Right, r.Top, -1, 1);
            Corner(r.Left, r.Bottom, 1, -1);
            Corner(r.Right, r.Bottom, -1, -1);
        }

        private void OnStart(object? sender, TouchEventArgs e)
        {
            mode = DragMode.None;
            canSwipe = false;
            var image = ImageRect(ViewBounds);
            if (image.Width <= 0 || e.Touches.Length == 0)
                return;

            var p = e.Touches[0];
            touchDownAt = DateTime.UtcNow;
            touchDownPoint = lastPoint = p;
            movedSinceDown = false;
            multiTouchSinceDown = e.Touches.Length > 1;

            if (e.Touches.Length > 1)
            {
                StartPinch(e.Touches);
                return;
            }

            // แตะสองครั้ง: ซูมเข้าที่จุดนั้น / กลับขนาดเดิม
            if (touchDownAt - lastTapAt <= DoubleTapInterval && Distance(p, lastTapPoint) <= TapSlop * 3)
            {
                lastTapAt = DateTime.MinValue;
                ToggleZoomAt(p);
                return;
            }

            dragStart = p;
            cropAtStart = crop;
            panAtStart = pan;

            if (!cropEnabled)
            {
                if (IsZoomed)
                    mode = DragMode.Pan;
                canSwipe = mode == DragMode.None;
                return;
            }

            var r = ToScreen(image, crop);
            static float Dist(PointF a, float x, float y) => MathF.Sqrt((a.X - x) * (a.X - x) + (a.Y - y) * (a.Y - y));

            var corners = new[]
            {
                (Mode: DragMode.TopLeft, D: Dist(p, r.Left, r.Top)),
                (Mode: DragMode.TopRight, D: Dist(p, r.Right, r.Top)),
                (Mode: DragMode.BottomLeft, D: Dist(p, r.Left, r.Bottom)),
                (Mode: DragMode.BottomRight, D: Dist(p, r.Right, r.Bottom)),
            };
            var nearest = corners.MinBy(c => c.D);
            // กรอบเต็มรูป (ยังไม่ได้ครอบตัด) ย้ายไม่ได้อยู่แล้ว — ตอนซูม ลากในกรอบ = เลื่อนรูป
            var canMove = crop.Width < 0.999f || crop.Height < 0.999f;
            if (nearest.D <= HandleHitRadius)
                mode = nearest.Mode;
            else if (r.Contains(p) && canMove)
                mode = DragMode.Move;
            else if (IsZoomed)
                mode = DragMode.Pan;
            canSwipe = mode == DragMode.None;
        }

        private static float Distance(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private void StartPinch(PointF[] touches)
        {
            // นิ้วที่สองลงมาระหว่างลากกรอบ: ยกเลิกการลากกรอบ ใช้ซูมแทน
            if (mode is not (DragMode.None or DragMode.Pan or DragMode.Pinch))
                Crop = cropAtStart;
            mode = DragMode.Pinch;
            multiTouchSinceDown = true;
            canSwipe = false;
            pinchDistance = Math.Max(1, Distance(touches[0], touches[1]));
            pinchCenter = new PointF((touches[0].X + touches[1].X) / 2, (touches[0].Y + touches[1].Y) / 2);
            zoomAtStart = zoom;
            panAtStart = pan;
        }

        /// <summary>ขยายรอบจุด <paramref name="focus"/> บนจอ (จุดนั้นอยู่ที่ <paramref name="screen"/> หลังซูม)</summary>
        private void ZoomAround(float newZoom, PointF focus, PointF screen, float fromZoom, PointF fromPan)
        {
            newZoom = Math.Clamp(newZoom, 1, MaxZoom);
            var center = ViewBounds.Center;
            // ตำแหน่งของจุดนั้นบนรูปก่อนซูม (เทียบกับจุดกลาง)
            var qx = (focus.X - center.X - fromPan.X) / fromZoom;
            var qy = (focus.Y - center.Y - fromPan.Y) / fromZoom;
            zoom = newZoom; // ClampPan ใช้ค่าซูมใหม่
            SetZoom(newZoom, new PointF(screen.X - center.X - qx * newZoom, screen.Y - center.Y - qy * newZoom));
        }

        private void ToggleZoomAt(PointF p)
        {
            if (IsZoomed)
                ResetZoom();
            else
                ZoomAround(DoubleTapZoom, p, p, zoom, pan);
        }

        private void OnEnd(object? sender, TouchEventArgs e)
        {
            mode = DragMode.None;
            // แตะเฉย ๆ (ไม่ลาก นิ้วเดียว) — จำไว้ดูว่าเป็นแตะสองครั้งไหม
            if (!movedSinceDown && !multiTouchSinceDown && DateTime.UtcNow - touchDownAt <= TapMaxDuration)
            {
                lastTapAt = DateTime.UtcNow;
                lastTapPoint = touchDownPoint;
            }

            var dx = lastPoint.X - touchDownPoint.X;
            var dy = lastPoint.Y - touchDownPoint.Y;
            if (canSwipe && MathF.Abs(dx) >= SwipeDistance && MathF.Abs(dx) > 2 * MathF.Abs(dy))
                Swiped?.Invoke(this, dx < 0 ? 1 : -1);
            canSwipe = false;
        }

        private void OnDrag(object? sender, TouchEventArgs e)
        {
            if (e.Touches.Length == 0)
                return;
            lastPoint = e.Touches[0];
            if (Distance(e.Touches[0], touchDownPoint) > TapSlop)
                movedSinceDown = true;

            if (e.Touches.Length > 1)
            {
                if (mode != DragMode.Pinch)
                    StartPinch(e.Touches);
                var distance = Math.Max(1, Distance(e.Touches[0], e.Touches[1]));
                var center = new PointF((e.Touches[0].X + e.Touches[1].X) / 2, (e.Touches[0].Y + e.Touches[1].Y) / 2);
                ZoomAround(zoomAtStart * distance / pinchDistance, pinchCenter, center, zoomAtStart, panAtStart);
                return;
            }
            if (mode == DragMode.Pinch)
            {
                // ยกนิ้วหนึ่งออก — เลื่อนต่อด้วยนิ้วที่เหลือ
                mode = DragMode.Pan;
                dragStart = e.Touches[0];
                panAtStart = pan;
                return;
            }
            if (mode == DragMode.Pan)
            {
                SetZoom(zoom, new PointF(panAtStart.X + e.Touches[0].X - dragStart.X, panAtStart.Y + e.Touches[0].Y - dragStart.Y));
                return;
            }
            if (mode == DragMode.None)
                return;
            var image = ImageRect(ViewBounds);
            if (image.Width <= 0)
                return;

            var dx = (e.Touches[0].X - dragStart.X) / image.Width;
            var dy = (e.Touches[0].Y - dragStart.Y) / image.Height;
            var s = cropAtStart;
            float left = s.Left, top = s.Top, right = s.Right, bottom = s.Bottom;

            switch (mode)
            {
                case DragMode.Move:
                    var x = Math.Clamp(s.X + dx, 0, 1 - s.Width);
                    var y = Math.Clamp(s.Y + dy, 0, 1 - s.Height);
                    Crop = new RectF(x, y, s.Width, s.Height);
                    return;
                case DragMode.TopLeft:
                    left = Math.Clamp(s.Left + dx, 0, right - MinSize);
                    top = Math.Clamp(s.Top + dy, 0, bottom - MinSize);
                    break;
                case DragMode.TopRight:
                    right = Math.Clamp(s.Right + dx, left + MinSize, 1);
                    top = Math.Clamp(s.Top + dy, 0, bottom - MinSize);
                    break;
                case DragMode.BottomLeft:
                    left = Math.Clamp(s.Left + dx, 0, right - MinSize);
                    bottom = Math.Clamp(s.Bottom + dy, top + MinSize, 1);
                    break;
                case DragMode.BottomRight:
                    right = Math.Clamp(s.Right + dx, left + MinSize, 1);
                    bottom = Math.Clamp(s.Bottom + dy, top + MinSize, 1);
                    break;
            }
            Crop = new RectF(left, top, right - left, bottom - top);
        }
    }
}
