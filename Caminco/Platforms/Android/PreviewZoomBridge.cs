using Android.Runtime;
using AndroidX.Camera.Core;
using AndroidX.Camera.View;
using AndroidX.Lifecycle;

namespace Caminco.Controls
{
    /// <summary>
    /// ซูมกล้องของไลบรารีสแกน (BarcodeScanning.Native.Maui) ผ่าน CameraX controller ของ PreviewView ในนั้นโดยตรง
    /// — ไลบรารี (3.1.0) บน Android ไม่อัปเดต Current/Min/MaxZoomFactor (ค้างที่ -1) และ RequestZoomFactor ไม่มีผล
    /// (น่าจะเพราะตรวจ ZoomState ด้วย "is IZoomState" ซึ่งไม่ผ่าน — ต้อง JavaCast)
    /// </summary>
    internal sealed class PreviewZoomBridge
    {
        private readonly ZoomObserver observer;
        private CameraController? controller;
        /// <summary>กล้องที่แจ้งช่วงปรับแสงไปแล้ว — แจ้งใหม่เมื่อไลบรารีเปิดกล้องใหม่</summary>
        private ICameraInfo? exposureReportedFor;

        /// <summary>ช่วงปรับแสง (index ปัจจุบัน, ต่ำสุด, สูงสุด, EV ต่อ index) — แจ้งเมื่อกล้องพร้อม ไม่แจ้ง = ปรับไม่ได้</summary>
        public event Action<int, int, int, double>? ExposureChanged;

        /// <summary>สถานะซูม (เท่าปัจจุบัน, ต่ำสุด, สูงสุด) — รวมการบีบนิ้วบนภาพ</summary>
        public event Action<double, double, double>? Changed;

        public PreviewZoomBridge() => observer = new ZoomObserver(this);

        /// <summary>หา PreviewView ในวิวของกล้องแล้วติดตามซูมของ controller — false = ยังไม่มี (กล้องยังไม่สร้าง)</summary>
        public bool TryAttach(object? platformView)
        {
            if (platformView is not Android.Views.View root || FindPreview(root)?.Controller is not { } found)
                return false;
            if (found == controller)
                return true;

            Detach();
            controller = found;
            // ZoomState ของ controller ตามกล้องที่ bind อยู่ (ปิด/เปิดกล้องใหม่ก็ยังเป็น LiveData ตัวเดิม)
            found.ZoomState!.ObserveForever(observer);
            return true;
        }

        public void Detach()
        {
            controller?.ZoomState?.RemoveObserver(observer);
            controller = null;
            exposureReportedFor = null;
        }

        public void SetExposureIndex(int index) => controller?.CameraControl?.SetExposureCompensationIndex(index);

        /// <summary>ซูมแจ้งมา = กล้อง bind แล้ว — อ่านช่วงปรับแสงครั้งเดียวต่อกล้อง</summary>
        private void ReportExposureOnce()
        {
            try
            {
                if (controller?.CameraInfo is not { } info || info == exposureReportedFor)
                    return;
                exposureReportedFor = info;
                if (info.ExposureState is { IsExposureCompensationSupported: true } state
                    && SdCameraHandler.ExposureRange(state) is { } range)
                    ExposureChanged?.Invoke(state.ExposureCompensationIndex, range.Min, range.Max, state.ExposureCompensationStep?.DoubleValue() ?? 0);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"read exposure state failed: {ex}");
            }
        }

        public void SetZoomRatio(double ratio) => controller?.SetZoomRatio((float)ratio);

        /// <summary>สั่งซูมแล้วรอจนกล้องยืนยันว่าเฟรมใช้ซูมนั้นแล้ว — false = ไม่สำเร็จ</summary>
        public Task<bool> SetZoomRatioAsync(double ratio) => SdCameraHandler.SucceededAsync(controller?.SetZoomRatio((float)ratio));

        private static PreviewView? FindPreview(Android.Views.View view)
        {
            if (view is PreviewView preview)
                return preview;
            if (view is Android.Views.ViewGroup group)
            {
                for (var i = 0; i < group.ChildCount; i++)
                {
                    if (group.GetChildAt(i) is { } child && FindPreview(child) is { } found)
                        return found;
                }
            }
            return null;
        }

        private sealed class ZoomObserver(PreviewZoomBridge bridge) : Java.Lang.Object, IObserver
        {
            public void OnChanged(Java.Lang.Object? value)
            {
                // ค่าจาก LiveData มาเป็น Java.Lang.Object ธรรมดา — "is IZoomState" ไม่ผ่าน ต้อง JavaCast
                if (value?.JavaCast<IZoomState>() is { } state)
                    bridge.Changed?.Invoke(state.ZoomRatio, state.MinZoomRatio, state.MaxZoomRatio);
                bridge.ReportExposureOnce();
            }
        }
    }
}
