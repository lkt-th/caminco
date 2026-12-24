namespace Caminco.Views
{
    /// <summary>
    /// หน้าคู่มือการใช้งาน: แสดง docs/user-guide.html ที่ฝังมากับแอพ (ดู MauiAsset ใน Caminco.csproj) — ใช้ได้โดยไม่ต้องต่อเน็ต
    /// </summary>
    public class HelpPage : ContentPage
    {
        private readonly WebView webView = new() { Source = new UrlWebViewSource { Url = "user-guide.html" } };

        public HelpPage()
        {
            Title = "คู่มือการใช้งาน";
            BackgroundColor = (Color)Application.Current!.Resources["PageBackground"];
            SafeAreaEdges = SafeAreaEdges.Container; // ไม่ให้แถบนำทางของเครื่องบังท้ายหน้าและปุ่ม "สารบัญ"
            Content = webView;
        }

        /// <summary>ปุ่มย้อนกลับของเครื่อง: กลับไปหัวข้อก่อนหน้าก่อน (แตะลิงก์ในสารบัญมา) แล้วค่อยปิดหน้า</summary>
        protected override bool OnBackButtonPressed()
        {
            if (!webView.CanGoBack)
                return base.OnBackButtonPressed();
            webView.GoBack();
            return true;
        }
    }
}
