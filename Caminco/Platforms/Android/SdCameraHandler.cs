using Android.Hardware.Camera2;
using Android.Runtime;
using AndroidX.Camera.Camera2.InterOp;
using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using AndroidX.Camera.View;
using AndroidX.Core.Content;
using AndroidX.Lifecycle;
using Caminco.Services;
using Java.Util.Concurrent;
using Microsoft.Maui.Handlers;
using ResolutionSelectorType = AndroidX.Camera.Core.ResolutionSelector.ResolutionSelector;

namespace Caminco.Controls
{
    /// <summary>
    /// CameraX ผ่าน LifecycleCameraController: preview + ImageCapture (ภาพเต็ม) สัดส่วน 4:3 ทั้งคู่ — preview ตรงกับภาพที่ได้
    /// (นำมาจาก SdDocumentCameraHandler ของแอพ SDA — เปลี่ยนให้ผูกกับ lifecycle ของ Activity ที่กล้องอยู่จริง
    /// แทน Platform.CurrentActivity เพราะแอพนี้มีหลาย Activity: หน้าแรก กับหน้าที่แอพอื่นเรียกผ่าน Intent)
    /// </summary>
    public class SdCameraHandler : ViewHandler<SdCamera, PreviewView>
    {
        public static readonly IPropertyMapper<SdCamera, SdCameraHandler> Mapper =
            new PropertyMapper<SdCamera, SdCameraHandler>(ViewMapper)
            {
                [nameof(SdCamera.TorchOn)] = (handler, view) => handler.controller?.EnableTorch(view.TorchOn),
                [nameof(SdCamera.Resolution)] = (handler, view) =>
                {
                    if (handler.controller != null)
                        handler.controller.ImageCaptureResolutionSelector = BuildCaptureResolution(view.Resolution, view.PreferredSize);
                },
                [nameof(SdCamera.PreferredSize)] = (handler, view) =>
                {
                    if (handler.controller != null)
                        handler.controller.ImageCaptureResolutionSelector = BuildCaptureResolution(view.Resolution, view.PreferredSize);
                },
            };

        public static readonly CommandMapper<SdCamera, SdCameraHandler> CommandMapper =
            new(ViewCommandMapper)
            {
                [nameof(SdCamera.CaptureAsync)] = (handler, _, args) =>
                {
                    if (args is CameraCaptureRequest request)
                        handler.Capture(request.Completion, request.FocusFirst);
                },
                [nameof(SdCamera.RestartCamera)] = (handler, _, _) => handler.RestartCamera(),
                [nameof(SdCamera.SetExposureIndex)] = (handler, _, args) =>
                {
                    if (args is int index)
                        handler.SetExposureIndex(index);
                },
                [nameof(SdCamera.SetZoomRatio)] = (handler, _, args) =>
                {
                    if (args is double ratio)
                        handler.SetZoomRatio(ratio);
                },
            };

        private LifecycleCameraController? controller;
        private TapToFocusObserver? tapToFocusObserver;
        private PreviewStreamObserver? previewStreamObserver;
        private ZoomStateObserver? zoomStateObserver;

        // ===== ซูม + สลับเลนส์มุมกว้างพิเศษ =====
        // CameraX ซูมได้แค่ภายในกล้องตัวเดียว (กล้องหลักส่วนใหญ่เริ่มที่ 1x) — ถ้าเครื่องมีเลนส์มุมกว้างพิเศษแยกเป็นอีกกล้อง
        // ซูมต่ำกว่า 1x = สลับไปกล้องนั้นแล้วซูมต่อ (เช่น เลนส์ 0.52x ซูม 1.15 เท่า = 0.6x)
        // ค่าที่ส่งให้หน้าจอเป็นเท่าเทียบกับกล้องหลักเสมอ
        /// <summary>ตรวจครั้งเดียวต่อการเปิดแอพ (อ่าน characteristics ของทุกกล้องช้า)</summary>
        private static LensSetup? detectedLenses;
        private LensSetup lenses = LensSetup.None;
        private bool onUltraWide;
        /// <summary>กำลังสลับกล้อง — ยังสั่งซูมกล้องใหม่ไม่ได้ เก็บค่าล่าสุดไว้ใน <see cref="pendingZoomRatio"/></summary>
        private bool switchingLens;
        private int lensGeneration;
        private double? pendingZoomRatio;
        private IZoomState? lastZoomState;
        private double mainMaxZoomRatio = 1;
        /// <summary>ค่าชดเชยแสงที่ผู้ใช้ตั้ง — ใช้ซ้ำกับกล้องใหม่หลังสลับเลนส์</summary>
        private int exposureIndex;
        /// <summary>เท่าของภาพที่ zoom ratio 1 ของกล้องที่ใช้อยู่ (กล้องหลัก = 1, มุมกว้างพิเศษ เช่น 0.52)</summary>
        private double LensBaseRatio => onUltraWide ? lenses.UltraWideRatio : 1;
        /// <summary>รับภาพจากกล้องบน thread แยก — คัดลอก JPEG หลาย MB ไม่ไปถ่วง UI thread</summary>
        private CaptureExecutor? captureExecutor;
        /// <summary>การถ่ายที่ยังรอผล — ยกเลิกให้เองตอน <see cref="DisconnectHandler"/> ไม่งั้นผู้รอค้างตลอดไป</summary>
        private readonly HashSet<TaskCompletionSource<CapturedPhoto>> pendingCaptures = [];

        public SdCameraHandler() : base(Mapper, CommandMapper) { }

        /// <summary>Activity ที่กล้องนี้อยู่ (MainActivity หรือ PhotoIntentActivity)</summary>
        private ILifecycleOwner? LifecycleOwner
            => (MauiContext?.Context as ILifecycleOwner) ?? (Context as ILifecycleOwner) ?? Platform.CurrentActivity as ILifecycleOwner;

        protected override PreviewView CreatePlatformView()
        {
            var preview = new PreviewView(Context);
            // FitCenter: เห็นภาพเต็มเฟรม ไม่ถูกตัดขอบ — ตรงกับภาพที่ถ่ายได้
            preview.SetScaleType(PreviewView.ScaleType.FitCenter!);
            return preview;
        }

        protected override void ConnectHandler(PreviewView platformView)
        {
            base.ConnectHandler(platformView);

            if (LifecycleOwner is not { } owner)
                return;

            try
            {
                StartCamera(platformView, owner);
            }
            catch (Exception ex)
            {
                // เรียกระหว่างสร้างหน้า ไม่มี try ของผู้เรียก — error ที่หลุดจะทำให้แอปเด้ง
                controller = null;
                VirtualView?.RaiseCameraFailed(ex);
            }
        }

        private void StartCamera(PreviewView platformView, ILifecycleOwner owner)
        {
            controller = new LifecycleCameraController(Context);
            controller.SetEnabledUseCases(CameraController.ImageCapture);
            controller.PreviewResolutionSelector = new ResolutionSelectorType.Builder()
                .SetAspectRatioStrategy(AspectRatioStrategy.Ratio43FallbackAutoStrategy!)!
                .Build();
            controller.ImageCaptureResolutionSelector = BuildCaptureResolution(VirtualView.Resolution, VirtualView.PreferredSize);
            controller.ImageCaptureMode = ImageCapture.CaptureModeMaximizeQuality;
            lenses = detectedLenses ??= DetectLenses(Context);
            onUltraWide = false;
            switchingLens = false;
            pendingZoomRatio = null;
            lastZoomState = null;
            exposureIndex = 0;
            controller.CameraSelector = BuildCameraSelector(ultraWide: false);
            controller.TapToFocusEnabled = true;
            controller.PinchToZoomEnabled = true;
            tapToFocusObserver = new TapToFocusObserver(this);
            controller.TapToFocusInfoState!.Observe(owner, tapToFocusObserver);
            // STREAMING เมื่อได้ภาพแรกจากกล้อง — กล้องค้าง (service กล้องของเครื่องล่ม) จะไม่ถึงสถานะนี้
            previewStreamObserver = new PreviewStreamObserver(this);
            platformView.PreviewStreamState!.Observe(owner, previewStreamObserver);
            // ซูมจาก slider หรือบีบนิ้ว — แจ้งหน้าจอให้ slider/ตัวเลขตรงกับกล้อง
            zoomStateObserver = new ZoomStateObserver(this);
            controller.ZoomState!.Observe(owner, zoomStateObserver);

            platformView.Controller = controller;
            controller.BindToLifecycle(owner);
            controller.EnableTorch(VirtualView.TorchOn);
            VirtualView.IsCameraBound = true;
        }

        /// <summary>
        /// ค่าเริ่มต้นของ CameraX คือกล้องหลังตัวแรกที่ระบบรายงาน บางรุ่นเป็นเลนส์ ultra wide (ภาพบิดขอบ, ไม่มี autofocus)
        /// จึงเลือกกล้องหลักเอง — ยกเว้นตอนซูมต่ำกว่า 1x ที่ตั้งใจใช้เลนส์มุมกว้างพิเศษ
        /// </summary>
        private CameraSelector BuildCameraSelector(bool ultraWide)
        {
            var builder = new CameraSelector.Builder().RequireLensFacing(CameraSelector.LensFacingBack)!;
            builder.AddCameraFilter(ultraWide && lenses.UltraWideId is { } id ? new CameraIdFilter(id) : new MainCameraFilter(Context));
            return builder.Build();
        }

        /// <summary>ซูมเป็นเท่าเทียบกับกล้องหลัก — ต่ำกว่า 1 สลับไปเลนส์มุมกว้างพิเศษ (ถ้ามี)</summary>
        private void SetZoomRatio(double ratio)
        {
            if (controller == null)
                return;

            var useUltraWide = lenses.UltraWideId != null && ratio < UltraWideThreshold;
            if (useUltraWide != onUltraWide)
            {
                pendingZoomRatio = ratio;
                SwitchLens(useUltraWide);
                return;
            }
            if (switchingLens)
            {
                pendingZoomRatio = ratio;
                return;
            }
            controller.SetZoomRatio((float)Math.Max(1, ratio / LensBaseRatio));
        }

        /// <summary>ต่ำกว่านี้ใช้เลนส์มุมกว้างพิเศษ (เผื่อทศนิยม float ไม่ให้สลับไปมาที่ 1x พอดี)</summary>
        private const double UltraWideThreshold = 0.999;

        private void SwitchLens(bool ultraWide)
        {
            if (controller is not { } camera)
                return;

            onUltraWide = ultraWide;
            switchingLens = true;
            var generation = ++lensGeneration;
            try
            {
                // CameraX ปิดกล้องเดิมแล้วเปิดกล้องใหม่ (จอดำแวบหนึ่ง) — ไม่สำเร็จจะคืนกล้องเดิมแล้วโยน exception
                camera.CameraSelector = BuildCameraSelector(ultraWide);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"switch lens failed: {ex}");
                if (ultraWide)
                    lenses = LensSetup.None; // แอพเปิดเลนส์นี้ไม่ได้ — เลิกใช้ ซูมได้แค่ 1x ขึ้นไป
                onUltraWide = false;
                switchingLens = false;
                pendingZoomRatio = null;
                ReportZoom();
                return;
            }
            _ = FinishLensSwitchAsync(camera, generation);
        }

        /// <summary>
        /// กล้องใหม่ต้องเปิดเสร็จก่อนถึงจะรับคำสั่งซูม/ไฟฉายได้ (ก่อนหน้านั้น CameraX ตอบ "Camera is not active")
        /// — ลองสั่งซูมซ้ำจนสำเร็จ แล้วค่อยใช้ค่าซูมล่าสุดที่ผู้ใช้เลื่อนไประหว่างรอ
        /// </summary>
        private async Task FinishLensSwitchAsync(LifecycleCameraController camera, int generation)
        {
            for (var attempt = 0; attempt < 40; attempt++)
            {
                await Task.Delay(100);
                if (generation != lensGeneration || controller != camera)
                    return;

                var ratio = pendingZoomRatio ?? LensBaseRatio;
                var cameraRatio = Math.Max(1, ratio / LensBaseRatio);
                if (!await SucceededAsync(camera.SetZoomRatio((float)cameraRatio)))
                    continue;
                if (generation != lensGeneration || controller != camera)
                    return;

                switchingLens = false;
                camera.EnableTorch(VirtualView?.TorchOn ?? false);
                if (exposureIndex != 0)
                    camera.CameraControl?.SetExposureCompensationIndex(exposureIndex);
                ReportExposure();
                var latest = pendingZoomRatio;
                pendingZoomRatio = null;
                if (latest is { } next && Math.Abs(next - ratio) > 0.001)
                    SetZoomRatio(next);
                else if (lastZoomState is { } state && Math.Abs(state.ZoomRatio - cameraRatio) < 0.01)
                    ReportZoom(); // ซูมไม่เปลี่ยน (เช่น 1.0) CameraX ไม่แจ้งซ้ำ
                return;
            }
            if (generation == lensGeneration)
                switchingLens = false;
        }

        /// <summary>รอผลคำสั่งกล้อง — false = ไม่สำเร็จ/ถูกยกเลิก (ใช้กับหน้าสแกนด้วย)</summary>
        internal static Task<bool> SucceededAsync(Google.Common.Util.Concurrent.IListenableFuture? future)
        {
            if (future == null)
                return Task.FromResult(false);
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            future.AddListener(new Java.Lang.Runnable(() =>
            {
                try
                {
                    future.Get();
                    done.TrySetResult(true);
                }
                catch (Exception)
                {
                    done.TrySetResult(false);
                }
            }), ContextCompat.GetMainExecutor(Platform.AppContext));
            return done.Task;
        }

        private void OnZoomState(IZoomState state)
        {
            lastZoomState = state;
            if (switchingLens)
                return; // ค่าของกล้องใหม่ที่ยังไม่ได้ตั้งซูม — รอให้สลับเสร็จ

            if (!onUltraWide)
                mainMaxZoomRatio = state.MaxZoomRatio;
            else if (state.ZoomRatio * LensBaseRatio >= UltraWideThreshold)
            {
                // บีบนิ้วซูมเข้าบนเลนส์มุมกว้างพิเศษจนถึง 1x — กลับไปกล้องหลัก (คมกว่า มี autofocus)
                pendingZoomRatio = state.ZoomRatio * LensBaseRatio;
                SwitchLens(false);
                return;
            }
            ReportZoom();
        }

        private void SetExposureIndex(int index)
        {
            exposureIndex = index;
            if (!switchingLens)
                controller?.CameraControl?.SetExposureCompensationIndex(index);
        }

        /// <summary>แจ้งช่วงปรับแสงของกล้องที่ใช้อยู่ (ต้อง bind แล้ว) — ไม่รองรับ = ไม่แจ้ง (แถบซ่อนอยู่)</summary>
        private void ReportExposure()
        {
            try
            {
                if (controller?.CameraInfo?.ExposureState is { IsExposureCompensationSupported: true } state
                    && ExposureRange(state) is { } range)
                    VirtualView?.RaiseExposureChanged(new CameraExposureState(state.ExposureCompensationIndex, range.Min, range.Max, state.ExposureCompensationStep?.DoubleValue() ?? 0));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"read exposure state failed: {ex}");
            }
        }

        internal static (int Min, int Max)? ExposureRange(IExposureState state)
            => state.ExposureCompensationRange is { } range && range.Lower is Java.Lang.Integer lower && range.Upper is Java.Lang.Integer upper
                ? (lower.IntValue(), upper.IntValue())
                : null;

        /// <summary>แจ้งสถานะซูมเป็นเท่าเทียบกับกล้องหลัก</summary>
        private void ReportZoom()
        {
            if (lastZoomState is not { } state || VirtualView is not { } view)
                return;
            var min = lenses.UltraWideId != null ? lenses.UltraWideRatio : state.MinZoomRatio;
            var max = onUltraWide ? mainMaxZoomRatio : state.MaxZoomRatio;
            view.RaiseZoomChanged(new CameraZoomState(state.ZoomRatio * LensBaseRatio, min, max));
        }

        /// <summary>ปิดแล้วเปิดกล้องใหม่ (ผู้ใช้กด "ลองใหม่" เมื่อกล้องค้าง)</summary>
        private void RestartCamera()
        {
            if (LifecycleOwner is not { } owner)
                return;

            StopCamera(PlatformView);
            try
            {
                StartCamera(PlatformView, owner);
            }
            catch (Exception ex)
            {
                controller = null;
                VirtualView?.RaiseCameraFailed(ex);
            }
        }

        private void StopCamera(PreviewView platformView)
        {
            if (tapToFocusObserver != null)
                controller?.TapToFocusInfoState?.RemoveObserver(tapToFocusObserver);
            tapToFocusObserver = null;
            if (previewStreamObserver != null)
                platformView.PreviewStreamState?.RemoveObserver(previewStreamObserver);
            previewStreamObserver = null;
            lensGeneration++; // ยกเลิกการสลับเลนส์ที่ค้างอยู่
            if (zoomStateObserver != null)
                controller?.ZoomState?.RemoveObserver(zoomStateObserver);
            zoomStateObserver = null;
            VirtualView?.IsPreviewStreaming = false;
            VirtualView?.IsCameraBound = false;
            controller?.Unbind();
            platformView.Controller = null;
            controller = null;
        }

        protected override void DisconnectHandler(PreviewView platformView)
        {
            StopCamera(platformView);

            TaskCompletionSource<CapturedPhoto>[] pending;
            lock (pendingCaptures)
            {
                pending = [.. pendingCaptures];
                pendingCaptures.Clear();
            }
            foreach (var tcs in pending)
                tcs.TrySetCanceled();

            // ผลที่ CameraX ส่งมาหลังจากนี้รันบน thread ของ CameraX แทน (ไม่ถูกปฏิเสธจนแอปล่ม) — ผู้รอถูกยกเลิกไปแล้วด้านบน
            captureExecutor?.Close();
            captureExecutor = null;
            base.DisconnectHandler(platformView);
        }

        private static ResolutionSelectorType BuildCaptureResolution(CameraResolution resolution, CameraSize? preferred)
        {
            var builder = new ResolutionSelectorType.Builder().SetAspectRatioStrategy(AspectRatioStrategy.Ratio43FallbackAutoStrategy!)!;

            if (preferred is { } size)
            {
                // ผู้ใช้เลือกความละเอียดเอง (จากรายการที่กล้องรองรับ) — ไม่ได้ขนาดนั้นพอดีก็ใช้ขนาดที่ใกล้ที่สุดที่เล็กกว่า
                return builder
                    .SetResolutionStrategy(new ResolutionStrategy(new Android.Util.Size(size.Width, size.Height),
                        ResolutionStrategy.FallbackRuleClosestLowerThenHigher))!
                    .SetAllowedResolutionMode(ResolutionSelectorType.PreferHigherResolutionOverCaptureRate)!
                    .Build()!;
            }
            var limit = resolution == CameraResolution.Limit12MP || (resolution == CameraResolution.Auto && DeviceMemory.IsLow);

            if (limit)
            {
                // RAM น้อย: จำกัดที่ ~12MP — ภาพ 50MP ถอดแล้วใช้ ~200MB ต่อภาพ
                builder.SetResolutionStrategy(new ResolutionStrategy(
                    new Android.Util.Size(4000, 3000), ResolutionStrategy.FallbackRuleClosestLowerThenHigher));
            }
            else if (resolution == CameraResolution.Auto)
            {
                // อัตโนมัติ: สูงสุดแต่ไม่เกิน ~50MP — เซ็นเซอร์ 100–200MP ไม่ถ่ายเต็มเซ็นเซอร์ (ช้า และ RAM ไม่พอ)
                var bound = Size43(DeviceMemory.AutoCapturePixels);
                builder
                    .SetResolutionStrategy(new ResolutionStrategy(bound, ResolutionStrategy.FallbackRuleClosestLowerThenHigher))!
                    .SetAllowedResolutionMode(ResolutionSelectorType.PreferHigherResolutionOverCaptureRate);
            }
            else
            {
                builder
                    .SetResolutionStrategy(ResolutionStrategy.HighestAvailableStrategy!)!
                    .SetAllowedResolutionMode(ResolutionSelectorType.PreferHigherResolutionOverCaptureRate);
            }
            return builder.Build()!;
        }

        /// <summary>ขนาด 4:3 (แนวนอน) ที่มีพิกเซลประมาณ <paramref name="pixels"/></summary>
        private static Android.Util.Size Size43(long pixels)
        {
            var height = (int)Math.Sqrt(pixels * 3 / 4.0);
            return new Android.Util.Size(height * 4 / 3, height);
        }

        private void Capture(TaskCompletionSource<CapturedPhoto> tcs, bool focusFirst)
        {
            if (controller == null)
            {
                tcs.TrySetException(new InvalidOperationException("กล้องยังไม่พร้อม"));
                return;
            }

            lock (pendingCaptures)
                pendingCaptures.Add(tcs);
            tcs.Task.ContinueWith(_ =>
            {
                lock (pendingCaptures)
                    pendingCaptures.Remove(tcs);
            }, TaskScheduler.Default);

            _ = FocusThenCaptureAsync(controller, tcs, focusFirst);
        }

        /// <summary>
        /// ถ่ายภาพ — ถ้า <paramref name="focusFirst"/> โฟกัสกลางภาพให้เสร็จก่อน (รอไม่เกิน <see cref="FocusTimeout"/> แล้วถ่ายเสมอ)
        /// ถ้าผู้ใช้เพิ่งแตะเพื่อโฟกัสจุดอื่น ไม่โฟกัสทับ
        /// </summary>
        private async Task FocusThenCaptureAsync(LifecycleCameraController camera, TaskCompletionSource<CapturedPhoto> tcs, bool focusFirst)
        {
            try
            {
                if (focusFirst && camera.CameraControl is { } control && !RecentlyTappedToFocus)
                {
                    var point = new SurfaceOrientedMeteringPointFactory(1f, 1f).CreatePoint(0.5f, 0.5f);
                    var action = new FocusMeteringAction.Builder(point, FocusMeteringAction.FlagAf)
                        .SetAutoCancelDuration(3, TimeUnit.Seconds!)!
                        .Build();
                    var focused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var future = control.StartFocusAndMetering(action)!;
                    future.AddListener(new Java.Lang.Runnable(() => focused.TrySetResult()), ContextCompat.GetMainExecutor(Context));
                    await Task.WhenAny(focused.Task, Task.Delay(FocusTimeout));
                }
            }
            catch (Exception ex)
            {
                // โฟกัสไม่ได้ไม่ควรทำให้ถ่ายไม่ได้
                System.Diagnostics.Debug.WriteLine($"pre-capture focus failed: {ex}");
            }

            if (controller != camera)
            {
                // ปิดกล้องระหว่างรอโฟกัส (ออกจากหน้า) — ยกเลิกเงียบ ๆ ไม่ใช่ข้อผิดพลาด
                tcs.TrySetCanceled();
                return;
            }

            try
            {
                captureExecutor ??= new CaptureExecutor();
                camera.TakePicture(captureExecutor, new CaptureCallback(tcs));
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        }

        private static readonly TimeSpan FocusTimeout = TimeSpan.FromMilliseconds(1500);
        /// <summary>โฟกัสจากการแตะยังมีผลอยู่ภายในเวลานี้ (เท่ากับ auto-cancel ของ tap-to-focus ใน CameraX)</summary>
        private static readonly TimeSpan TapFocusHold = TimeSpan.FromSeconds(5);
        private DateTime lastTapToFocus = DateTime.MinValue;
        private bool RecentlyTappedToFocus => DateTime.UtcNow - lastTapToFocus < TapFocusHold;

        /// <summary>
        /// เลือกกล้องหลัก (wide) แทน ultra wide/tele: เลนส์ที่ระยะเทียบ 35mm ใกล้ 26mm ที่สุด และเลือกตัวที่มี autofocus ก่อน
        /// อ่านข้อมูลเลนส์ไม่ได้ = คืนรายการเดิม (ใช้ค่าเริ่มต้นของ CameraX)
        /// </summary>
        private sealed class MainCameraFilter(Android.Content.Context context) : Java.Lang.Object, ICameraFilter
        {

            public IList<ICameraInfo>? Filter(IList<ICameraInfo>? cameraInfos)
            {
                // ห้ามคืน cameraInfos ตรง ๆ: เป็น unmodifiable list และ CameraX แก้ list ที่ได้กลับต่อ → UnsupportedOperationException
                var all = cameraInfos?.ToList() ?? [];
                try
                {
                    if (all.Count <= 1 || context.GetSystemService(Android.Content.Context.CameraService) is not CameraManager manager)
                        return all;

                    var best = all
                        .Select(info => (Info: info, Score: Score(manager, info)))
                        .Where(c => c.Score != null)
                        .OrderBy(c => c.Score!.Value.NoAutofocus)
                        .ThenBy(c => c.Score!.Value.Distance)
                        .Select(c => c.Info)
                        .FirstOrDefault();

                    return best != null ? [best] : all;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"main camera filter failed: {ex}");
                    return all;
                }
            }

            private static (bool NoAutofocus, double Distance)? Score(CameraManager manager, ICameraInfo info)
                => ScoreCamera(manager, Camera2CameraInfo.From(info).CameraId);
        }

        /// <summary>
        /// ความละเอียดภาพถ่ายสัดส่วน 4:3 ที่กล้องหลังตัวหลักรองรับ เรียงจากมากไปน้อย (ไม่ซ้ำเมกะพิกเซล)
        /// อ่านไม่ได้ = รายการว่าง (หน้าตั้งค่าจะมีแค่ "อัตโนมัติ")
        /// </summary>
        public static IReadOnlyList<CameraSize> GetSupportedCaptureSizes(Android.Content.Context context)
        {
            try
            {
                if (context.GetSystemService(Android.Content.Context.CameraService) is not CameraManager manager)
                    return [];

                var mainId = FindMainCameraId(manager, BackCameraIds(manager));
                if (mainId == null)
                    return [];

                var map = manager.GetCameraCharacteristics(mainId).Get(CameraCharacteristics.ScalerStreamConfigurationMap!) as Android.Hardware.Camera2.Params.StreamConfigurationMap;
                if (map == null)
                    return [];

                var sizes = (map.GetOutputSizes((int)Android.Graphics.ImageFormatType.Jpeg) ?? [])
                    .Concat(map.GetHighResolutionOutputSizes((int)Android.Graphics.ImageFormatType.Jpeg) ?? []);
                return sizes
                    .Select(s => new CameraSize(Math.Max(s.Width, s.Height), Math.Min(s.Width, s.Height)))
                    .Where(s => s.Height > 0 && Math.Abs(s.Width / (double)s.Height - 4.0 / 3.0) < 0.02 && s.Megapixels >= 1)
                    .GroupBy(s => (int)Math.Round(s.Megapixels))
                    .Select(g => g.OrderByDescending(s => s.Width * s.Height).First())
                    .OrderByDescending(s => s.Width * s.Height)
                    .ToList();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"read capture sizes failed: {ex}");
                return [];
            }
        }

        private static List<string> BackCameraIds(CameraManager manager)
            => manager.GetCameraIdList()
                .Where(id => manager.GetCameraCharacteristics(id).Get(CameraCharacteristics.LensFacing!) is Java.Lang.Integer facing
                             && facing.IntValue() == (int)LensFacing.Back)
                .ToList();

        /// <summary>กล้องหลัก (wide) — เกณฑ์เดียวกับ <see cref="MainCameraFilter"/></summary>
        private static string? FindMainCameraId(CameraManager manager, List<string> backIds)
            => backIds
                .Select(id => (Id: id, Score: ScoreCamera(manager, id)))
                .Where(c => c.Score != null)
                .OrderBy(c => c.Score!.Value.NoAutofocus)
                .ThenBy(c => c.Score!.Value.Distance)
                .Select(c => c.Id)
                .FirstOrDefault() ?? backIds.FirstOrDefault();

        /// <summary>
        /// หาเลนส์มุมกว้างพิเศษที่แยกเป็นอีกกล้อง (ระยะเทียบ 35mm สั้นกว่ากล้องหลักชัดเจน) — ถ้ากล้องหลักซูมต่ำกว่า 1x ได้เอง
        /// (logical multi-camera เช่น Pixel) ไม่ต้องสลับกล้อง
        /// </summary>
        private static LensSetup DetectLenses(Android.Content.Context context)
        {
            try
            {
                if (context.GetSystemService(Android.Content.Context.CameraService) is not CameraManager manager)
                    return LensSetup.None;

                var backIds = BackCameraIds(manager);
                if (FindMainCameraId(manager, backIds) is not { } mainId || EquivalentFocalMm(manager, mainId) is not { } mainFocal)
                    return LensSetup.None;

                if (OperatingSystem.IsAndroidVersionAtLeast(30)
                    && manager.GetCameraCharacteristics(mainId).Get(CameraCharacteristics.ControlZoomRatioRange!) is Android.Util.Range range
                    && range.Lower is Java.Lang.Float lower && lower.FloatValue() < UltraWideThreshold)
                    return LensSetup.None;

                var ultraWide = backIds
                    .Where(id => id != mainId)
                    .Select(id => (Id: id, Focal: EquivalentFocalMm(manager, id)))
                    .Where(c => c.Focal is { } focal && focal < mainFocal * 0.8)
                    .OrderBy(c => c.Focal)
                    .FirstOrDefault();
                return ultraWide.Id != null ? new LensSetup(ultraWide.Id, ultraWide.Focal!.Value / mainFocal) : LensSetup.None;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"detect lenses failed: {ex}");
                return LensSetup.None;
            }
        }

        /// <summary>เลนส์มุมกว้างพิเศษ (id กล้อง, เท่าของภาพเทียบกับกล้องหลัก เช่น 0.52) — null = ไม่มี/ไม่ต้องสลับ</summary>
        private sealed record LensSetup(string? UltraWideId, double UltraWideRatio)
        {
            public static readonly LensSetup None = new(null, 1);
        }

        /// <summary>เลือกกล้องตาม id (เลนส์มุมกว้างพิเศษ)</summary>
        private sealed class CameraIdFilter(string cameraId) : Java.Lang.Object, ICameraFilter
        {
            public IList<ICameraInfo>? Filter(IList<ICameraInfo>? cameraInfos)
                => cameraInfos?.Where(info => Camera2CameraInfo.From(info).CameraId == cameraId).ToList() ?? [];
        }

        /// <summary>ระยะโฟกัสเทียบฟิล์ม 35mm ของเลนส์ที่กว้างที่สุดของกล้องนี้ — null = อ่านข้อมูลเลนส์ไม่ได้</summary>
        private static double? EquivalentFocalMm(CameraManager manager, string id)
        {
            const double FullFrameDiagonalMm = 43.27; // เส้นทแยงฟิล์ม 35mm
            var chars = manager.GetCameraCharacteristics(id);
            var focalLengths = chars.Get(CameraCharacteristics.LensInfoAvailableFocalLengths!) is Java.Lang.Object fl
                ? JNIEnv.GetArray<float>(fl.Handle)
                : null;
            if (focalLengths is not { Length: > 0 } || chars.Get(CameraCharacteristics.SensorInfoPhysicalSize!) is not Android.Util.SizeF sensor)
                return null;
            var diagonal = Math.Sqrt(sensor.Width * sensor.Width + sensor.Height * sensor.Height);
            return diagonal > 0 ? focalLengths.Min() * FullFrameDiagonalMm / diagonal : null;
        }

        /// <summary>คะแนนความเป็นกล้องหลัก (wide) ของกล้อง id นี้ — น้อย = ใกล้กล้องหลักมากกว่า, null = อ่านข้อมูลเลนส์ไม่ได้</summary>
        internal static (bool NoAutofocus, double Distance)? ScoreCamera(CameraManager manager, string id)
        {
            const double MainEquivalentFocalMm = 26;
            if (EquivalentFocalMm(manager, id) is not { } equivalent)
                return null;

            // ระยะโฟกัสใกล้สุด 0 = fixed focus (มักเป็น ultra wide)
            var chars = manager.GetCameraCharacteristics(id);
            var minFocus = chars.Get(CameraCharacteristics.LensInfoMinimumFocusDistance!) is Java.Lang.Float f ? f.FloatValue() : 0f;
            return (minFocus <= 0, Math.Abs(equivalent - MainEquivalentFocalMm));
        }

        /// <summary>
        /// executor สำหรับผลการถ่าย — CameraX อาจส่งผลมาหลังปิดกล้อง ถ้าใช้ executor ที่ shutdown แล้วตรง ๆ
        /// จะโยน RejectedExecutionException บน thread ของ CameraX (แอปล่ม) จึงรันงานนั้นทันทีบน thread ผู้เรียกแทน
        /// </summary>
        private sealed class CaptureExecutor : Java.Lang.Object, IExecutor
        {
            private readonly IExecutorService inner = Executors.NewSingleThreadExecutor()!;
            private volatile bool closed;

            public void Execute(Java.Lang.IRunnable? command)
            {
                if (command == null)
                    return;
                if (!closed)
                {
                    try
                    {
                        inner.Execute(command);
                        return;
                    }
                    catch (RejectedExecutionException)
                    {
                        // ปิดระหว่างทาง — รันเองด้านล่าง
                    }
                }
                command.Run();
            }

            public void Close()
            {
                closed = true;
                inner.Shutdown();
            }
        }

        /// <summary>ส่งสถานะภาพของ PreviewView (IDLE/STREAMING) ไปที่ <see cref="SdCamera.IsPreviewStreaming"/></summary>
        private sealed class PreviewStreamObserver(SdCameraHandler handler) : Java.Lang.Object, IObserver
        {
            public void OnChanged(Java.Lang.Object? value)
            {
                var streaming = value == PreviewView.StreamState.Streaming;
                handler.VirtualView?.IsPreviewStreaming = streaming;
                // ได้ภาพแรก = กล้อง bind แล้ว อ่านช่วงปรับแสงได้
                if (streaming && !handler.switchingLens)
                    handler.ReportExposure();
            }
        }

        /// <summary>ส่งสถานะซูมของ CameraX ไปที่ <see cref="SdCamera.ZoomChanged"/></summary>
        private sealed class ZoomStateObserver(SdCameraHandler handler) : Java.Lang.Object, IObserver
        {
            public void OnChanged(Java.Lang.Object? value)
            {
                // ค่าจาก LiveData มาเป็น Java.Lang.Object ธรรมดา (คลาส implement ภายใน CameraX) — "is IZoomState" ไม่ผ่าน ต้อง JavaCast
                if (value?.JavaCast<IZoomState>() is { } state)
                    handler.OnZoomState(state);
            }
        }

        /// <summary>จำเวลาที่ผู้ใช้แตะเพื่อโฟกัส (TapToFocusInfo.FocusState = STARTED)</summary>
        private sealed class TapToFocusObserver(SdCameraHandler handler) : Java.Lang.Object, IObserver
        {
            public void OnChanged(Java.Lang.Object? value)
            {
                if (value is TapToFocusInfo info && info.FocusState == CameraController.TapToFocusStarted)
                    handler.lastTapToFocus = DateTime.UtcNow;
            }
        }

        private sealed class CaptureCallback(TaskCompletionSource<CapturedPhoto> tcs) : ImageCapture.OnImageCapturedCallback
        {
            public override void OnCaptureSuccess(IImageProxy? image)
            {
                if (image is null)
                {
                    tcs.TrySetException(new InvalidOperationException("ถ่ายภาพไม่สำเร็จ กรุณาถ่ายใหม่อีกครั้ง"));
                    return;
                }
                try
                {
                    // ImageCapture ส่ง JPEG มาใน plane เดียว — หมุนจริงทีหลังตาม RotationDegrees
                    var buffer = image.GetPlanes()![0].Buffer!;
                    buffer.Rewind();
                    var bytes = new byte[buffer.Remaining()];
                    buffer.Get(bytes);
                    tcs.TrySetResult(new CapturedPhoto(bytes, image.ImageInfo!.RotationDegrees));
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
                finally
                {
                    image.Close();
                }
            }

            public override void OnError(ImageCaptureException? exception)
            {
                // ข้อความจาก CameraX เป็นภาษาอังกฤษทางเทคนิค — เก็บไว้ใน log ส่วนผู้ใช้เห็นข้อความไทย
                System.Diagnostics.Debug.WriteLine($"capture failed: {exception}");
                tcs.TrySetException(new InvalidOperationException("ถ่ายภาพไม่สำเร็จ กรุณาถ่ายใหม่อีกครั้ง"));
            }
        }
    }
}
