using Caminco.Platforms.Android;

namespace Caminco.Views
{
    public partial class MainPage : ContentPage
    {
        public MainPage()
        {
            InitializeComponent();
            var vm = new MainViewModel { Host = this };
            BindingContext = vm;
            // กำหนดทับ ไม่ใช่ += : หน้าแรกของ activity เก่าที่ปิดไปแล้วต้องไม่แย่งไฟล์
            SharedFile.Received = vm.OnSharedFileReceived;
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            // ประวัติอาจเพิ่มจากการสแกนผ่าน Intent ระหว่างที่หน้านี้อยู่เบื้องหลัง
            (BindingContext as MainViewModel)?.Reload();
            // ไฟล์ที่แชร์มาตอนเปิดแอพ หรือรออยู่ระหว่างที่เปิดหน้าอื่น
            (BindingContext as MainViewModel)?.ScanPendingShared();
            PlayAppUpdate.CheckDeferred();
        }

        /// <summary>ลูกศรข้างปุ่ม "สแกน" — เลือกสแกนด้วยกล้อง จากภาพ หรือจาก PDF</summary>
        private async void OnScanMenuClicked(object? sender, EventArgs e)
        {
            // async void: exception ที่หลุดจากตรงนี้จะทำให้แอปเด้ง
            try
            {
                if (BindingContext is not MainViewModel vm)
                    return;
                var choice = await DropdownMenu.ShowAsync(ScanSplitButton, Color.FromArgb("#117A8B"),
                    ("\uf206", "สแกนด้วยกล้อง"),
                    ("\ue413", "สแกนจากภาพ"),   // photo_library
                    ("\ue415", "สแกนจาก PDF")); // picture_as_pdf
                if (choice == 0)
                    vm.ScanCommand.Execute(null);
                else if (choice == 1)
                    vm.ScanImageCommand.Execute(null);
                else if (choice == 2)
                    vm.ScanPdfCommand.Execute(null);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"scan menu failed: {ex}");
            }
        }
    }
}
