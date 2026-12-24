using Android.App;
using Android.Gms.Extensions;
using Xamarin.Google.Android.Play.Core.AppUpdate;
using Xamarin.Google.Android.Play.Core.AppUpdate.Install;
using PlayAppUpdateType = Xamarin.Google.Android.Play.Core.AppUpdate.Install.Model.AppUpdateType;
using PlayInstallStatus = Xamarin.Google.Android.Play.Core.AppUpdate.Install.Model.InstallStatus;
using PlayUpdateAvailability = Xamarin.Google.Android.Play.Core.AppUpdate.Install.Model.UpdateAvailability;

namespace Caminco.Platforms.Android
{
    /// <summary>
    /// Google Play In-App Update แบบ Flexible (นำมาจาก PlayAppUpdateService ของแอพ SDA): ดาวน์โหลดเบื้องหลัง
    /// ใช้งานแอพต่อได้ แล้วค่อยถามผู้ใช้ให้รีสตาร์ทเพื่อติดตั้ง
    ///  - ใช้ได้เฉพาะแอพที่ติดตั้งผ่าน Play Store — เครื่องที่ลงจาก APK จะเงียบ
    ///  - ตรวจจากหน้าแรกเท่านั้น (<see cref="MainActivity"/>) ไม่รบกวนตอนแอพอื่นเรียกสแกน/ถ่ายรูปผ่าน Intent
    ///  - เปิดหน้ากล้อง/PDF (modal) อยู่ = เลื่อนไปถามตอนกลับหน้าแรก — รีสตาร์ทกลางทางแล้วรูปที่ถ่ายค้างจะหาย
    /// </summary>
    public static class PlayAppUpdate
    {
        /// <summary>request code ของ update flow</summary>
        public const int RequestCode = 1701;

        /// <summary>ผู้ใช้ปฏิเสธเวอร์ชันนี้ไปแล้ว รอครบเท่านี้ก่อนถามซ้ำ</summary>
        private static readonly TimeSpan PromptCooldown = TimeSpan.FromHours(24);

        private const string PromptVersionKey = "app_update_prompt_version";
        private const string PromptTimeKey = "app_update_prompt_time";

        private static readonly SemaphoreSlim Gate = new(1, 1);
        private static IAppUpdateManager? manager;
        private static InstallStateListener? listener;
        private static bool restartPromptVisible;
        private static bool deferred;

        /// <summary>เรียกทุกครั้งที่เปิด/กลับเข้าแอพ — ไม่โยน exception</summary>
        public static async Task CheckAsync(Activity activity)
        {
            // OnResume ยิงถี่ (กลับจากแอพอื่น) — รอบก่อนยังไม่เสร็จให้ข้ามไป
            if (!await Gate.WaitAsync(0))
                return;
            try
            {
                if (DeferWhileModalOpen())
                    return;

                manager ??= AppUpdateManagerFactory.Create(activity.ApplicationContext!);
                var info = await manager!.GetAppUpdateInfo()!.AsAsync<AppUpdateInfo>();
                if (info == null)
                    return;

                // โหลดครบตั้งแต่รอบก่อน (ปิดแอพระหว่างดาวน์โหลด) — เหลือแค่รีสตาร์ท
                if (info.InstallStatus() == PlayInstallStatus.Downloaded)
                {
                    await PromptRestartAsync();
                    return;
                }
                if (info.UpdateAvailability() != PlayUpdateAvailability.UpdateAvailable
                    || !info.IsUpdateTypeAllowed(PlayAppUpdateType.Flexible)
                    || !ShouldPrompt(info.AvailableVersionCode()))
                    return;

                // ผู้ใช้อาจเปิดกล้องหรือออกจากแอพไประหว่างที่รอ Play ตอบ
                if (activity.IsFinishing || activity.IsDestroyed || DeferWhileModalOpen())
                    return;

                RegisterListener();
                Preferences.Default.Set(PromptVersionKey, info.AvailableVersionCode());
                Preferences.Default.Set(PromptTimeKey, DateTime.UtcNow.Ticks);
                manager.StartUpdateFlowForResult(info, activity,
                    AppUpdateOptions.NewBuilder(PlayAppUpdateType.Flexible)!.Build()!, RequestCode);
            }
            catch (Exception ex)
            {
                // ลงจาก APK = ERROR_APP_NOT_OWNED (-10), ไม่มี Play Store = ERROR_PLAY_STORE_NOT_FOUND — ห้ามให้แอพเด้ง
                System.Diagnostics.Debug.WriteLine($"in-app update check failed: {ex.Message}");
            }
            finally
            {
                Gate.Release();
            }
        }

        /// <summary>กลับมาหน้าแรกแล้ว — ตรวจต่อถ้ารอบก่อนถูกเลื่อนไว้</summary>
        public static async void CheckDeferred()
        {
            // async void: exception ที่หลุดจากตรงนี้จะทำให้แอปเด้ง
            try
            {
                if (!deferred)
                    return;
                await Task.Delay(500); // รอหน้าที่เพิ่งปิดออกจาก ModalStack
                if (deferred && ActivityStateManager.Default.GetCurrentActivity() is MainActivity activity)
                    await CheckAsync(activity);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"deferred update check failed: {ex}");
            }
        }

        /// <summary>ผลของหน้าต่างอัปเดตจาก Play (<see cref="MainActivity"/>.OnActivityResult)</summary>
        public static void OnFlowResult(Result result)
        {
            // Ok = Play เริ่มดาวน์โหลดแล้ว รอ listener แจ้งตอนเสร็จ; ยกเลิก/ล้มเหลว = ถามใหม่เมื่อครบ PromptCooldown
            if (result != Result.Ok)
                ReleaseListener();
        }

        public static void ReleaseListener()
        {
            if (listener == null)
                return;
            try
            {
                manager?.UnregisterListener(listener);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"unregister install listener failed: {ex.Message}");
            }
            listener.Dispose();
            listener = null;
        }

        private static void RegisterListener()
        {
            if (listener != null)
                return;
            listener = new InstallStateListener(state =>
            {
                if (state.InstallStatus() == PlayInstallStatus.Downloaded)
                    MainThread.BeginInvokeOnMainThread(async () => await PromptRestartAsync());
            });
            manager!.RegisterListener(listener);
        }

        private static async Task PromptRestartAsync()
        {
            if (restartPromptVisible || DeferWhileModalOpen() || MainRoot is not { } page)
                return;
            restartPromptVisible = true;
            try
            {
                if (!await page.DisplayAlertAsync("อัปเดตพร้อมติดตั้ง",
                    "ดาวน์โหลดเวอร์ชันใหม่เสร็จแล้ว ต้องรีสตาร์ทแอพเพื่อติดตั้ง", "รีสตาร์ทเลย", "ไว้ก่อน"))
                    return;
                ReleaseListener();
                manager?.CompleteUpdate();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"complete update failed: {ex.Message}");
            }
            finally
            {
                restartPromptVisible = false;
            }
        }

        /// <summary>หน้าแรกของ MainActivity — หน้าต่างที่แอพอื่นเรียกผ่าน Intent ไม่มี NavigationPage</summary>
        private static NavigationPage? MainRoot =>
            Microsoft.Maui.Controls.Application.Current?.Windows.Select(w => w.Page).OfType<NavigationPage>().LastOrDefault();

        private static bool DeferWhileModalOpen() =>
            deferred = MainRoot is { } root && root.Navigation.ModalStack.Count > 0;

        /// <summary>เวอร์ชันที่ยังไม่เคยถาม หรือถามไปนานเกิน <see cref="PromptCooldown"/> แล้ว</summary>
        private static bool ShouldPrompt(int versionCode) =>
            Preferences.Default.Get(PromptVersionKey, 0) != versionCode
            || DateTime.UtcNow.Ticks - Preferences.Default.Get(PromptTimeKey, 0L) >= PromptCooldown.Ticks;

        private sealed class InstallStateListener(Action<InstallState> changed) : Java.Lang.Object, IInstallStateUpdatedListener
        {
            public void OnStateUpdate(InstallState? state)
            {
                if (state != null)
                    changed(state);
            }
        }
    }
}
