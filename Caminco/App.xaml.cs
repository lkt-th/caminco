using Caminco.Views;

namespace Caminco
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            UserAppTheme = AppTheme.Light;
        }

        /// <summary>
        /// แต่ละ Activity ของ Android ได้ Window ของตัวเอง:
        ///  - ScanIntentActivity (แอพอื่นเรียกสแกนผ่าน Intent) → มีแต่หน้าสแกน ส่งผลกลับแล้วปิด
        ///  - PhotoIntentActivity (แอพอื่นเรียกถ่ายรูปผ่าน Intent) → มีแต่หน้าถ่ายรูป ส่งรูปกลับแล้วปิด
        ///  - MainActivity (เปิดจาก launcher) → หน้าแรกของแอพ
        /// </summary>
        protected override Window CreateWindow(IActivationState? activationState)
        {
#if ANDROID
            if (activationState?.Context.Context is Platforms.Android.ScanIntentActivity intentActivity)
            {
                var scanPage = new ScanPage(intentActivity.Request);
                scanPage.Completed += (_, result) => intentActivity.Complete(result);
                return new Window(scanPage);
            }
            if (activationState?.Context.Context is Platforms.Android.PhotoIntentActivity photoActivity)
            {
                var photoPage = new PhotoPage(photoActivity.Request);
                photoPage.Completed += (_, result) => photoActivity.Complete(result);
                return new Window(photoPage);
            }
#endif
            return new Window(new NavigationPage(new MainPage())
            {
                BarBackgroundColor = (Color)Resources["Primary"],
                BarTextColor = Colors.White
            });
        }
    }
}
