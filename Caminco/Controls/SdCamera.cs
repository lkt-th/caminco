namespace Caminco.Controls
{
    /// <summary>
    /// กล้องถ่ายรูป (CameraX) — แสดงภาพสดและถ่ายภาพความละเอียดเต็ม สัดส่วน 4:3
    /// (นำมาจาก SdDocumentCamera ของแอพ SDA — handler: Platforms/Android/SdCameraHandler)
    /// </summary>
    public class SdCamera : View
    {
        private readonly CameraStallWatchdog watchdog;

        /// <summary>เปิดกล้องไม่สำเร็จ — ข้อความสำหรับแสดงผู้ใช้</summary>
        public event EventHandler<string>? CameraFailed;

        public SdCamera()
        {
            // ไม่ได้ภาพจากกล้องนานเกินไป (service กล้องของเครื่องล่ม ภาพขาว) — แจ้งผู้ใช้ให้ restart เครื่อง
            watchdog = new CameraStallWatchdog(this, () => IsCameraBound, () => IsPreviewStreaming);
            watchdog.Stalled += OnCameraStalled;
            Loaded += (_, _) => watchdog.Start(Dispatcher);
            Unloaded += (_, _) => watchdog.Stop();
        }

        /// <summary>กำลังได้ภาพจากกล้อง (PreviewView = STREAMING) — handler เป็นผู้ตั้งค่า</summary>
        public bool IsPreviewStreaming { get; internal set; }

        /// <summary>เปิดกล้องอยู่ (bind กับ lifecycle แล้ว) — handler เป็นผู้ตั้งค่า</summary>
        public bool IsCameraBound { get; internal set; }

        /// <summary>ปิดแล้วเปิดกล้องใหม่</summary>
        public void RestartCamera() => Handler?.Invoke(nameof(RestartCamera));

        /// <summary>สถานะซูมล่าสุดจากกล้อง (null = ยังไม่รู้) — เปลี่ยนได้ทั้งจาก <see cref="SetZoomRatio"/> และการบีบนิ้ว</summary>
        public CameraZoomState? ZoomState { get; private set; }

        /// <summary>สถานะซูมเปลี่ยน (ตั้งจาก slider, บีบนิ้ว หรือเปิดกล้องใหม่)</summary>
        public event EventHandler<CameraZoomState>? ZoomChanged;

        /// <summary>
        /// ซูมเป็นเท่า เทียบกับกล้องหลัก (1 = ไม่ซูม) — ค่าน้อยกว่า 1 (เช่น 0.5) ใช้ได้เมื่อเครื่องมีเลนส์มุมกว้างพิเศษ
        /// (<see cref="CameraZoomState.MinRatio"/> &lt; 1) ซึ่ง handler จะสลับไปใช้กล้องนั้นให้เอง
        /// </summary>
        public void SetZoomRatio(double ratio) => Handler?.Invoke(nameof(SetZoomRatio), ratio);

        /// <summary>สถานะปรับแสงของกล้อง (แจ้งเมื่อเปิดกล้อง/สลับเลนส์) — ไม่แจ้ง = กล้องปรับแสงไม่ได้</summary>
        public event EventHandler<CameraExposureState>? ExposureChanged;

        /// <summary>ชดเชยแสง (exposure compensation) เป็น index — 0 = ปกติ, EV = index × <see cref="CameraExposureState.Step"/></summary>
        public void SetExposureIndex(int index) => Handler?.Invoke(nameof(SetExposureIndex), index);

        internal void RaiseExposureChanged(CameraExposureState state) => ExposureChanged?.Invoke(this, state);

        internal void RaiseZoomChanged(CameraZoomState state)
        {
            ZoomState = state;
            ZoomChanged?.Invoke(this, state);
        }

        internal void RaiseCameraFailed(Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"camera failed: {ex}");
            CameraFailed?.Invoke(this, "เปิดกล้องไม่สำเร็จ กรุณาลองใหม่อีกครั้ง");
        }

        private async void OnCameraStalled(object? sender, EventArgs e)
        {
            // async void: exception ที่หลุดจากตรงนี้จะทำให้แอปเด้ง
            try
            {
                if (!await CameraStallWatchdog.ShowStalledAlertAsync(this))
                    return;

                RestartCamera();
                watchdog.Reset();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"camera stall handling failed: {ex}");
            }
        }

        public static readonly BindableProperty TorchOnProperty =
            BindableProperty.Create(nameof(TorchOn), typeof(bool), typeof(SdCamera), false);

        public bool TorchOn { get => (bool)GetValue(TorchOnProperty); set => SetValue(TorchOnProperty, value); }

        public static readonly BindableProperty ResolutionProperty =
            BindableProperty.Create(nameof(Resolution), typeof(CameraResolution), typeof(SdCamera), CameraResolution.Auto);

        /// <summary>ความละเอียดภาพถ่าย — อัตโนมัติ = จำกัด ~12MP บนเครื่อง RAM น้อย, เต็มเซนเซอร์บนเครื่องอื่น</summary>
        public CameraResolution Resolution { get => (CameraResolution)GetValue(ResolutionProperty); set => SetValue(ResolutionProperty, value); }

        public static readonly BindableProperty PreferredSizeProperty =
            BindableProperty.Create(nameof(PreferredSize), typeof(CameraSize?), typeof(SdCamera), null);

        /// <summary>ความละเอียดที่ผู้ใช้เลือกในหน้าตั้งค่า (สัดส่วน 4:3) — null = ใช้ <see cref="Resolution"/></summary>
        public CameraSize? PreferredSize { get => (CameraSize?)GetValue(PreferredSizeProperty); set => SetValue(PreferredSizeProperty, value); }

        /// <summary>ถ่ายภาพความละเอียดเต็ม — คืน JPEG ที่ยังไม่ได้หมุน พร้อมองศาที่ต้องหมุนให้ตั้งตรง</summary>
        /// <param name="focusFirst">สั่งโฟกัสกลางภาพให้เสร็จก่อนถ่าย (รอไม่เกิน 1.5 วินาที)</param>
        public Task<CapturedPhoto> CaptureAsync(bool focusFirst = true)
        {
            var tcs = new TaskCompletionSource<CapturedPhoto>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (Handler == null)
                tcs.SetException(new InvalidOperationException("กล้องยังไม่พร้อม"));
            else
                Handler.Invoke(nameof(CaptureAsync), new CameraCaptureRequest(tcs, focusFirst));
            return tcs.Task;
        }
    }

    /// <summary>
    /// สถานะซูม — เท่าของภาพเทียบกับกล้องหลัก (เช่น 2.0 = 2x) รวมทุกเลนส์ที่ใช้:
    /// MinRatio &lt; 1 เมื่อซูมออกไปใช้เลนส์มุมกว้างพิเศษได้ (เช่น 0.5x)
    /// </summary>
    public readonly record struct CameraZoomState(double Ratio, double MinRatio, double MaxRatio);

    /// <summary>ช่วงชดเชยแสงของกล้อง — index ปัจจุบัน/ต่ำสุด/สูงสุด และ EV ต่อ 1 index</summary>
    public readonly record struct CameraExposureState(int Index, int MinIndex, int MaxIndex, double Step);

    /// <summary>คำสั่งถ่ายที่ส่งให้ handler</summary>
    public record CameraCaptureRequest(TaskCompletionSource<CapturedPhoto> Completion, bool FocusFirst);

    public enum CameraResolution { Auto, Max, Limit12MP }

    /// <summary>ขนาดภาพถ่าย (ด้านยาว × ด้านสั้น)</summary>
    public readonly record struct CameraSize(int Width, int Height)
    {
        public double Megapixels => Width * (double)Height / 1_000_000;

        public override string ToString() => $"{Width}x{Height}";

        public static CameraSize? Parse(string? text)
        {
            var parts = text?.Split('x');
            return parts is { Length: 2 } && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h) && w > 0 && h > 0
                ? new CameraSize(w, h)
                : null;
        }
    }

    /// <summary>JPEG จากกล้อง (ยังไม่หมุน) + องศาที่ต้องหมุนให้ตั้งตรง</summary>
    public record CapturedPhoto(byte[] Jpeg, int RotationDegrees);
}
