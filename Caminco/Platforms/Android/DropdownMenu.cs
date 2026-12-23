using Android.Views;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.Platform;

namespace Caminco.Platforms.Android
{
    /// <summary>เมนู dropdown ของระบบ เปิดติดกับปุ่ม (ปุ่มอยู่ล่างจอ = เมนูเปิดขึ้นด้านบนเอง)</summary>
    public static class DropdownMenu
    {
        /// <param name="items">ไอคอน (Material Icons Round) และข้อความของแต่ละรายการ</param>
        /// <returns>ลำดับรายการที่เลือก หรือ null = ปิดเมนูโดยไม่เลือก</returns>
        public static async Task<int?> ShowAsync(Microsoft.Maui.Controls.View anchor, Color iconColor, params (string Glyph, string Text)[] items)
        {
            if (anchor.Handler is not { PlatformView: global::Android.Views.View view, MauiContext: { } context })
                return null;

            using var popup = new PopupMenu(view.Context!, view, (int)GravityFlags.End);
            popup.SetForceShowIcon(true);
            for (var i = 0; i < items.Length; i++)
            {
                var item = popup.Menu.Add(0, i, i, items[i].Text)!;
                var icon = new FontImageSource { FontFamily = "Material", Glyph = items[i].Glyph, Color = iconColor, Size = 24 };
                if (await icon.GetPlatformImageAsync(context) is { Value: { } drawable })
                    item.SetIcon(drawable);
            }

            var tcs = new TaskCompletionSource<int?>();
            popup.MenuItemClick += (_, e) => tcs.TrySetResult(e.Item!.ItemId);
            // Dismiss อาจมาก่อน MenuItemClick — รอรอบถัดไปของ UI thread ก่อนถือว่าไม่ได้เลือก
            popup.DismissEvent += (_, _) => view.Post(() => tcs.TrySetResult(null));
            popup.Show();
            return await tcs.Task;
        }
    }
}
