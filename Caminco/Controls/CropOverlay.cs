namespace Caminco.Controls
{
    /// <summary>
    /// กรอบครอบตัดวางทับรูป (รูปแสดงแบบ AspectFit ในพื้นที่เดียวกัน) — ลากมุมเพื่อปรับขนาด ลากในกรอบเพื่อย้าย
    /// <see cref="Crop"/> เป็นสัดส่วน 0..1 ของรูป (ไม่ขึ้นกับขนาดจอ)
    /// </summary>
    public class CropOverlay : GraphicsView, IDrawable
    {
        /// <summary>ด้านที่เล็กที่สุดของกรอบ (สัดส่วนของรูป)</summary>
        private const float MinSize = 0.1f;
        private const float HandleHitRadius = 36;

        private Size imageSize;
        private RectF crop = new(0, 0, 1, 1);

        private enum DragMode { None, Move, TopLeft, TopRight, BottomLeft, BottomRight }
        private DragMode mode;
        private PointF dragStart;
        private RectF cropAtStart;

        public event EventHandler? CropChanged;

        public CropOverlay()
        {
            Drawable = this;
            BackgroundColor = Colors.Transparent;
            StartInteraction += OnStart;
            DragInteraction += OnDrag;
            EndInteraction += (_, _) => mode = DragMode.None;
            CancelInteraction += (_, _) => mode = DragMode.None;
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

        public void Reset() => Crop = new RectF(0, 0, 1, 1);

        /// <summary>ตำแหน่งรูปบนจอ (เหมือน Image แบบ AspectFit)</summary>
        private RectF ImageRect(RectF bounds)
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
            var image = ImageRect(ViewBounds);
            if (image.Width <= 0 || e.Touches.Length == 0)
                return;

            var p = e.Touches[0];
            var r = ToScreen(image, crop);
            static float Distance(PointF a, float x, float y) => MathF.Sqrt((a.X - x) * (a.X - x) + (a.Y - y) * (a.Y - y));

            var corners = new[]
            {
                (Mode: DragMode.TopLeft, D: Distance(p, r.Left, r.Top)),
                (Mode: DragMode.TopRight, D: Distance(p, r.Right, r.Top)),
                (Mode: DragMode.BottomLeft, D: Distance(p, r.Left, r.Bottom)),
                (Mode: DragMode.BottomRight, D: Distance(p, r.Right, r.Bottom)),
            };
            var nearest = corners.MinBy(c => c.D);
            if (nearest.D <= HandleHitRadius)
                mode = nearest.Mode;
            else if (r.Contains(p))
                mode = DragMode.Move;
            else
                return;

            dragStart = p;
            cropAtStart = crop;
        }

        private void OnDrag(object? sender, TouchEventArgs e)
        {
            if (mode == DragMode.None || e.Touches.Length == 0)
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
