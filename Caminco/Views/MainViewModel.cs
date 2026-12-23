using Caminco.Services;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Caminco.Views
{
    public class MainViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        private ScanHistoryItem? lastResult;
        private bool isScanning;
        private bool isBusy;

        /// <summary>กำลังบันทึก/แชร์รูป</summary>
        public bool IsBusy
        {
            get => isBusy;
            private set { isBusy = value; OnPropertyChanged(); }
        }

        public ObservableCollection<ScanHistoryItem> History { get; } = [];

        public ScanHistoryItem? LastResult
        {
            get => lastResult;
            private set { lastResult = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasLastResult)); OnPropertyChanged(nameof(ShowWelcome)); OnPropertyChanged(nameof(LastResultIsLink)); OnPropertyChanged(nameof(LastResultIsPhoto)); OnPropertyChanged(nameof(LastResultIsText)); OnPropertyChanged(nameof(LastResultIsPdf)); }
        }

        public bool HasLastResult => LastResult != null;

        /// <summary>ยังไม่มีผลลัพธ์เลย — แสดงการ์ดต้อนรับ</summary>
        public bool ShowWelcome => LastResult == null;

        public bool LastResultIsLink => LastResult?.IsLink == true;

        public bool LastResultIsPhoto => LastResult?.IsPhoto == true;

        public bool LastResultIsText => LastResult?.IsText == true;

        public bool LastResultIsPdf => LastResult?.IsPdf == true;

        public bool HasHistory => History.Count > 0;

        public string HistoryCountText => $"{History.Count} รายการ";

        private const string IntentInfo =
            "แอพอื่นเรียกใช้ Caminco ได้ด้วย startActivityForResult\n\n" +
            "สแกน\n• th.co.inisis.caminco.SCAN\n• com.google.zxing.client.android.SCAN\nผลอยู่ใน extra SCAN_RESULT\n\n" +
            "ถ่ายรูป\n• th.co.inisis.caminco.CAPTURE\n• android.media.action.IMAGE_CAPTURE\nได้ content:// Uri ใน data / PHOTO_URI";

        public ICommand ScanCommand { get; }
        public ICommand TakePhotoCommand { get; }
        public ICommand SharePhotoCommand { get; }
        public ICommand ViewPhotoCommand { get; }
        public ICommand SaveToGalleryCommand { get; }
        public ICommand OpenPdfCommand { get; }
        public ICommand SharePdfCommand { get; }
        public ICommand SavePdfCommand { get; }
        public ICommand CopyCommand { get; }
        public ICommand ShareCommand { get; }
        public ICommand OpenLinkCommand { get; }
        public ICommand SelectHistoryCommand { get; }
        public ICommand ClearHistoryCommand { get; }
        public ICommand DeleteHistoryCommand { get; }
        public ICommand IntentInfoCommand { get; }
        public ICommand AboutCommand { get; }
        public ICommand SettingsCommand { get; }
        public ICommand ExportPdfCommand { get; }

        /// <summary>หน้าที่ใช้แสดง dialog / เปิดหน้าสแกน — ตั้งจาก MainPage</summary>
        public Page? Host { get; set; }

        public MainViewModel()
        {
            ScanCommand = new Command(async () => await ScanAsync());
            TakePhotoCommand = new Command(async () => await TakePhotoAsync());
            SharePhotoCommand = new Command<string>(async path => await SharePhotoAsync(path));
            ViewPhotoCommand = new Command<string>(async path => await ViewPhotoAsync(path));
            SaveToGalleryCommand = new Command<string>(async path => await SaveToGalleryAsync(path));
            OpenPdfCommand = new Command<string>(async path => await OpenPdfAsync(path));
            SharePdfCommand = new Command<string>(async path => await SharePdfAsync(path));
            SavePdfCommand = new Command<string>(async path => await SavePdfAsync(path));
            CopyCommand = new Command<string>(async text => await CopyAsync(text));
            ShareCommand = new Command<string>(async text => await ShareAsync(text));
            OpenLinkCommand = new Command<string>(async text => await OpenLinkAsync(text));
            SelectHistoryCommand = new Command<ScanHistoryItem>(item => { if (item != null) LastResult = item; });
            ClearHistoryCommand = new Command(async () => await ClearHistoryAsync());
            DeleteHistoryCommand = new Command<ScanHistoryItem>(DeleteHistory);
            IntentInfoCommand = new Command(async () => await ShowIntentInfoAsync());
            AboutCommand = new Command(async () => { if (Host != null) await Host.Navigation.PushAsync(new AboutPage()); });
            ExportPdfCommand = new Command(async () => await ExportPdfFromHistoryAsync());
            SettingsCommand = new Command(async () => { if (Host != null) await Host.Navigation.PushAsync(new SettingsPage()); });

            ScanHistory.Changed += (_, _) => MainThread.BeginInvokeOnMainThread(Reload);
            Reload();
        }

        public void Reload()
        {
            var items = ScanHistory.Load();
            History.Clear();
            foreach (var item in items)
                History.Add(item);
            OnPropertyChanged(nameof(HasHistory));
            OnPropertyChanged(nameof(HistoryCountText));
            // รายการที่แสดงอยู่ถูกลบไปแล้ว (ลบรายการ / หลุดจากประวัติ) — แสดงรายการล่าสุดแทน
            if (LastResult != null && !items.Any(i => i.SameAs(LastResult)))
                LastResult = null;
            if (LastResult == null && items.Count > 0)
                LastResult = items[0];
        }

        private async Task ScanAsync()
        {
            if (isScanning || Host == null)
                return;
            isScanning = true;
            try
            {
                var tcs = new TaskCompletionSource<ScanResult?>();
                var page = new ScanPage(new ScanRequest { Prompt = "หรือป้อนข้อมูลด้วยตนเอง" });
                page.Completed += (_, result) => tcs.TrySetResult(result);

                await Host.Navigation.PushModalAsync(page, animated: true);
                var scanned = await tcs.Task;
                await Host.Navigation.PopModalAsync(animated: true);

                if (scanned != null)
                {
                    ScanHistory.Add(scanned); // Changed -> Reload
                    LastResult = History.FirstOrDefault();
                }
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
            finally
            {
                isScanning = false;
            }
        }

        private async Task TakePhotoAsync()
        {
            if (isScanning || Host == null)
                return;
            isScanning = true;
            try
            {
                var tcs = new TaskCompletionSource<IReadOnlyList<PhotoResult>?>();
                // เลือกความละเอียดเองในตั้งค่า = เก็บภาพตามที่กล้องถ่ายได้ ไม่ย่อ (หมุนด้วย EXIF ไม่ต้องถอดภาพใหญ่)
                var page = new PhotoPage(new PhotoRequest
                {
                    MaxSize = AppSettings.PhotoSize != null ? 0 : PhotoRequest.DefaultMaxSize,
                    MaxPhotos = PhotoRequest.DefaultMaxPhotos,
                    AllowModeSwitch = true,
                    Stamp = AppSettings.Stamp,
                });
                page.Completed += (_, result) => tcs.TrySetResult(result);

                await Host.Navigation.PushModalAsync(page, animated: true);
                var photos = await tcs.Task;
                await Host.Navigation.PopModalAsync(animated: true);

                if (photos is { Count: > 0 } && page.PdfOptions is { } pdfOptions)
                {
                    await CreatePdfAsync(photos, pdfOptions);
                }
                else if (photos is { Count: > 0 })
                {
                    // ตามลำดับที่ถ่าย — รูปล่าสุดอยู่บนสุดของประวัติ
                    foreach (var photo in photos)
                        ScanHistory.AddPhoto(photo); // Changed -> Reload
                    LastResult = History.FirstOrDefault();

                    var saved = 0;
                    var failed = 0;
                    foreach (var photo in photos)
                    {
                        switch (await PhotoStore.AutoSaveToGalleryAsync(photo.FilePath))
                        {
                            case true:
                                saved++;
                                break;
                            case false:
                                failed++;
                                break;
                        }
                    }
                    if (failed > 0)
                        Toast.Show(photos.Count == 1
                            ? "บันทึกลงคลังภาพไม่สำเร็จ — กด \"บันทึกลงคลังภาพ\" เพื่อลองอีกครั้ง"
                            : $"บันทึกลงคลังภาพไม่สำเร็จ {failed} รูป — กด \"บันทึกลงคลังภาพ\" ที่รูปนั้นเพื่อลองอีกครั้ง");
                    else if (saved > 0)
                        Toast.Show(saved == 1 ? "บันทึกลงคลังภาพแล้ว (Pictures/Caminco)" : $"บันทึก {saved} รูปลงคลังภาพแล้ว (Pictures/Caminco)");
                }
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
            finally
            {
                isScanning = false;
            }
        }

        /// <summary>รวมรูปเป็น PDF (รูปถูกลบหลังฝังใน PDF แล้ว) แล้วเก็บในประวัติ</summary>
        /// <summary>เมนู "Export เป็น PDF": เลือกรูปถ่ายในประวัติ → ตั้งค่า PDF → สร้าง (รูปเดิมยังอยู่ในประวัติ)</summary>
        private async Task ExportPdfFromHistoryAsync()
        {
            // async void ผ่าน Command: exception ที่หลุดจะทำให้แอปเด้ง
            try
            {
                if (Host == null || IsBusy || Host.Navigation.ModalStack.Count > 0)
                    return;
                var photos = History.Where(i => i.IsPhoto && File.Exists(i.PhotoPath)).ToList();
                if (photos.Count == 0)
                {
                    await Host.DisplayAlertAsync("Export เป็น PDF", "ยังไม่มีรูปถ่ายในประวัติ — กด \"ถ่ายรูป\" ก่อน", "ตกลง");
                    return;
                }

                var picker = new HistoryPhotoPickerPage(photos);
                await Host.Navigation.PushModalAsync(picker, animated: true);
                if (await picker.Result is not { } choice)
                    return;
                var pages = choice.Photos.Select(i => new PhotoResult(i.PhotoPath!, 0, 0)).ToList();
                await CreatePdfAsync(pages, choice.Options, fromHistory: true);
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
        }

        /// <param name="fromHistory">รูปมาจากประวัติ: ไม่ลบรูป และถ้าล้มเหลวไม่ต้องเพิ่มรูปกลับเข้าประวัติ</param>
        private async Task CreatePdfAsync(IReadOnlyList<PhotoResult> photos, PdfOptions options, bool fromHistory = false)
        {
            IsBusy = true;
            try
            {
                var pdf = await PhotoStore.CreatePdfAsync(photos, saveHistory: true, options, keepPhotos: fromHistory);
                ScanHistory.AddPdf(pdf); // Changed -> Reload
                LastResult = History.FirstOrDefault();
                Toast.Show($"สร้าง PDF {pdf.PageCount} หน้าแล้ว");
            }
            catch (Exception ex) when (fromHistory)
            {
                await ShowErrorAsync(new InvalidOperationException($"สร้าง PDF ไม่สำเร็จ\n{ex.Message}", ex));
            }
            catch (Exception ex)
            {
                // สร้างไม่สำเร็จ — เก็บรูปไว้ในประวัติแทน ไม่ให้รูปหาย
                foreach (var photo in photos.Where(p => File.Exists(p.FilePath)))
                    ScanHistory.AddPhoto(photo);
                LastResult = History.FirstOrDefault();
                await ShowErrorAsync(new InvalidOperationException($"สร้าง PDF ไม่สำเร็จ — เก็บเป็นรูปไว้ในประวัติแทน\n{ex.Message}", ex));
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>เปิด PDF ด้วยแอพอ่าน PDF ในเครื่อง</summary>
        private async Task OpenPdfAsync(string? path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return;
            try
            {
                await Launcher.Default.OpenAsync(new OpenFileRequest("เปิด PDF", new ReadOnlyFile(path, "application/pdf")));
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(new InvalidOperationException("ไม่พบแอพสำหรับเปิด PDF — ลองกด \"แชร์\" หรือ \"บันทึก\" แทน", ex));
            }
        }

        private async Task SharePdfAsync(string? path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return;
            try
            {
                await Share.Default.RequestAsync(new ShareFileRequest { Title = "แชร์ PDF", File = new ShareFile(path, "application/pdf") });
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
        }

        /// <summary>บันทึก PDF ลงโฟลเดอร์ Download/Caminco</summary>
        private async Task SavePdfAsync(string? path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path) || IsBusy)
                return;
            IsBusy = true;
            try
            {
                await PhotoStore.SaveToDownloadsAsync(path);
                Toast.Show("บันทึกลง Download/Caminco แล้ว");
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>ดูรูปเต็มจอ (ซูมได้)</summary>
        private async Task ViewPhotoAsync(string? path)
        {
            if (Host == null || string.IsNullOrEmpty(path) || !File.Exists(path))
                return;
            // กันกดซ้ำระหว่างเปิดหน้า
            if (Host.Navigation.ModalStack.Count > 0)
                return;
            await Host.Navigation.PushModalAsync(new PhotoViewerPage(path, () => SharePhotoAsync(path)), animated: true);
        }

        private async Task SharePhotoAsync(string? path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return;
            try
            {
                await Share.Default.RequestAsync(new ShareFileRequest { Title = "แชร์รูป", File = new ShareFile(path, "image/jpeg") });
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
        }

        private async Task SaveToGalleryAsync(string? path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path) || Host == null || IsBusy)
                return;
            IsBusy = true;
            try
            {
                await PhotoStore.SaveToGalleryAsync(path);
                Toast.Show("บันทึกลงคลังภาพแล้ว (Pictures/Caminco)");
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task CopyAsync(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return;
            try
            {
                await Clipboard.Default.SetTextAsync(text);
                Toast.ShowCopied();
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
        }

        private async Task ShareAsync(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return;
            try
            {
                await Share.Default.RequestAsync(new ShareTextRequest { Text = text, Title = "แชร์ผลการสแกน" });
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
        }

        private async Task OpenLinkAsync(string? text)
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
                return;
            try
            {
                await Launcher.Default.OpenAsync(uri);
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
        }

        private async Task ClearHistoryAsync()
        {
            if (Host == null || !await Host.DisplayAlertAsync("ล้างประวัติ", "ต้องการลบประวัติการสแกนและรูปถ่ายทั้งหมดหรือไม่", "ลบ", "ยกเลิก"))
                return;
            ScanHistory.Clear();
            LastResult = null;
        }

        private void DeleteHistory(ScanHistoryItem? item)
        {
            if (item == null)
                return;
            ScanHistory.Remove(item); // Changed -> Reload
            Toast.Show("ลบรายการแล้ว");
        }

        private Task ShowIntentInfoAsync()
            => Host?.DisplayAlertAsync($"Caminco {AppInfo.Current.VersionString}", IntentInfo, "ปิด") ?? Task.CompletedTask;

        private Task ShowErrorAsync(Exception ex)
            => Host?.DisplayAlertAsync("เกิดข้อผิดพลาด", ex.Message, "ตกลง") ?? Task.CompletedTask;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
