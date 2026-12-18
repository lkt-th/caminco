namespace Caminco.Services
{
    /// <summary>
    /// ล็อกหน้าจอแนวตั้งระหว่างที่หน้ากล้องเปิดอยู่ แล้วคืนค่าเดิมเมื่อออก
    /// (หน้าแรกหมุนตามเครื่องได้ — PhotoIntentActivity / ScanIntentActivity ล็อกแนวตั้งที่ Activity อยู่แล้ว)
    /// </summary>
    public sealed class OrientationLock
    {
#if ANDROID
        private Android.App.Activity? activity;
        private Android.Content.PM.ScreenOrientation previous;
#endif
        private bool locked;

        public void LockPortrait(Page page)
        {
            if (locked)
                return;
#if ANDROID
            activity = page.Handler?.MauiContext?.Context as Android.App.Activity ?? Platform.CurrentActivity;
            if (activity == null)
                return;
            previous = activity.RequestedOrientation;
            activity.RequestedOrientation = Android.Content.PM.ScreenOrientation.Portrait;
#endif
            locked = true;
        }

        public void Unlock()
        {
            if (!locked)
                return;
            locked = false;
#if ANDROID
            activity?.RequestedOrientation = previous;
            activity = null;
#endif
        }
    }
}
