namespace Caminco.Views
{
    public partial class MainPage : ContentPage
    {
        public MainPage()
        {
            InitializeComponent();
            BindingContext = new MainViewModel { Host = this };
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            // ประวัติอาจเพิ่มจากการสแกนผ่าน Intent ระหว่างที่หน้านี้อยู่เบื้องหลัง
            (BindingContext as MainViewModel)?.Reload();
        }
    }
}
