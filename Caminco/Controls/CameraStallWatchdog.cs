namespace Caminco.Controls
{
    /// <summary>
    /// ตรวจกล้องค้าง: กล้องควรทำงานอยู่ แต่ไม่ได้รับภาพนานเกิน <see cref="Timeout"/>
    /// (เช่น service กล้องของเครื่องล่ม ภาพค้างเป็นสีขาว — ไลบรารีกล้องไม่แจ้ง error กลับมา)
    /// แจ้ง <see cref="Stalled"/> ครั้งเดียว จนกว่าจะ <see cref="Reset"/>
    /// (นำมาจากแอพ SDA — ปรับให้ไม่ต้องพึ่ง Shell เพราะแอพนี้มีหลาย Window: หน้าแรก กับหน้าที่แอพอื่นเรียกผ่าน Intent)
    /// </summary>
    /// <param name="owner">control กล้อง — นับเวลาเฉพาะเมื่อหน้าของมันอยู่บนสุดของ Window</param>
    /// <param name="isActive">กล้องควรส่งภาพอยู่หรือไม่ (เปิดกล้อง ไม่ได้หยุดสแกน) — false = ไม่นับเวลา</param>
    /// <param name="isStreaming">สถานะว่ากำลังได้ภาพ ใช้แทนการเรียก <see cref="Feed"/> ทุกเฟรม (กล้องถ่ายรูป)</param>
    public sealed class CameraStallWatchdog(Element owner, Func<bool> isActive, Func<bool>? isStreaming = null)
    {
        /// <summary>เปิดกล้อง + โหลดตัวอ่าน barcode บนเครื่องช้าใช้ไม่กี่วินาที — เผื่อไว้</summary>
        public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

        public event EventHandler? Stalled;

        /// <summary>หน้าของกล้องกลับมาเป็นหน้าบนสุดอีกครั้ง หลังจากมีหน้า/dialog อื่นบังอยู่</summary>
        public event EventHandler? ReturnedToTop;

        private IDispatcherTimer? timer;
        private DateTime lastAlive;
        private bool fired;
        /// <summary>เริ่มเป็น true — ตอนเริ่ม (Loaded) ไม่นับว่า "กลับมา"</summary>
        private bool wasOnTop = true;

        public void Start(IDispatcher dispatcher)
        {
            Stop();
            Reset();
            timer = dispatcher.CreateTimer();
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += OnTick;
            timer.Start();
        }

        public void Stop()
        {
            if (timer == null)
                return;
            timer.Stop();
            timer.Tick -= OnTick;
            timer = null;
        }

        /// <summary>ได้รับภาพจากกล้อง (เรียกบน UI thread)</summary>
        public void Feed() => lastAlive = DateTime.UtcNow;

        /// <summary>เริ่มนับใหม่ และแจ้งได้อีกครั้ง (หลังสั่งเปิดกล้องใหม่)</summary>
        public void Reset()
        {
            fired = false;
            Feed();
        }

        private void OnTick(object? sender, EventArgs e)
        {
            var onTop = IsOnTopPage(owner);
            if (onTop && !wasOnTop)
            {
                Feed();
                ReturnedToTop?.Invoke(this, EventArgs.Empty);
            }
            wasOnTop = onTop;

            // แอปอยู่เบื้องหลัง, ไม่ใช่หน้าที่เห็นอยู่, ยังไม่ได้สิทธิ์กล้อง หรือปิดกล้องอยู่
            // — กล้องไม่ส่งภาพเป็นปกติ ไม่ใช่กล้องค้าง
            if (!IsAppInForeground() || !onTop || !HasCameraPermission() || !isActive() || isStreaming?.Invoke() == true)
            {
                Feed();
                return;
            }

            if (fired || DateTime.UtcNow - lastAlive < Timeout)
                return;

            fired = true;
            Stalled?.Invoke(this, EventArgs.Empty);
        }

        internal static Page? FindPage(Element source)
        {
            for (Element? e = source; e != null; e = e.Parent)
                if (e is Page page)
                    return page;
            return null;
        }

        /// <summary>หน้าของกล้องคือหน้าที่ผู้ใช้เห็นอยู่ใน Window ของมัน (modal บนสุด หรือหน้าปัจจุบันของ NavigationPage)</summary>
        private static bool IsOnTopPage(Element source)
        {
            var page = FindPage(source);
            var root = page?.Window?.Page;
            if (page == null || root == null)
                return false;

            var modal = root.Navigation.ModalStack;
            Page top = modal.Count > 0 ? modal[^1] : root;

            while (!ReferenceEquals(top, page) && top is NavigationPage { CurrentPage: { } current })
                top = current;

            return ReferenceEquals(top, page);
        }

        /// <summary>ไม่มีสิทธิ์กล้อง (ยังไม่ขอ, ถูกปฏิเสธ, "เฉพาะครั้งนี้" หมดอายุ) กล้องเปิดไม่ได้เลย</summary>
        private static bool HasCameraPermission()
        {
#if ANDROID
            return Platform.AppContext.CheckSelfPermission(Android.Manifest.Permission.Camera)
                == Android.Content.PM.Permission.Granted;
#else
            return true;
#endif
        }

        private static bool IsAppInForeground()
        {
#if ANDROID
            return AndroidX.Lifecycle.ProcessLifecycleOwner.Get().Lifecycle.CurrentState
                .IsAtLeast(AndroidX.Lifecycle.Lifecycle.State.Resumed!);
#else
            return true;
#endif
        }

        /// <summary>แจ้งผู้ใช้ว่ากล้องค้าง — true = ผู้ใช้กด "ลองใหม่"</summary>
        public static Task<bool> ShowStalledAlertAsync(Element source, string? hint = null)
        {
            var message = "ไม่ได้รับภาพจากกล้อง กล้องของเครื่องอาจค้าง\n\nกรุณาปิดแล้วเปิดเครื่องใหม่ (Restart) แล้วลองอีกครั้ง";
            if (!string.IsNullOrEmpty(hint))
                message += "\n" + hint;

            return FindPage(source)?.DisplayAlertAsync("กล้องไม่ตอบสนอง", message, "ลองใหม่", "ปิด")
                ?? Task.FromResult(false);
        }
    }
}
