using Caminco.Platforms.Android;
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
        private bool isReceivingShared;
        private string? busyText;
        private CancellationTokenSource? scanCancel;

        /// <summary>กำลังบันทึก/แชร์รูป</summary>
        public bool IsBusy
        {
            get => isBusy;
            private set
            {
                isBusy = value;
                OnPropertyChanged();
                if (!value)
                    ScanPendingShared();
            }
        }

        /// <summary>กำลังสแกน/ถ่ายรูปอยู่ (รวม dialog ที่ถามผู้ใช้) — เริ่มงานใหม่ซ้อนไม่ได้</summary>
        private bool IsScanning
        {
            get => isScanning;
            set
            {
                isScanning = value;
                if (!value)
                    ScanPendingShared();
            }
        }

        /// <summary>ความคืบหน้าของงานที่ยกเลิกได้ (อ่าน PDF ทีละหน้า) — null = แสดงแค่วงหมุน</summary>
        public string? BusyText
        {
            get => busyText;
            private set { busyText = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasBusyText)); }
        }

        public bool HasBusyText => BusyText != null;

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
            "แชร์รูปหรือ PDF มาที่แอพนี้เพื่อสแกนได้เลย\n\n" +
            "สแกน\n• th.co.inisis.caminco.SCAN\n• com.google.zxing.client.android.SCAN\nผลอยู่ใน extra SCAN_RESULT\n\n" +
            "ถ่ายรูป\n• th.co.inisis.caminco.CAPTURE\n• android.media.action.IMAGE_CAPTURE\nได้ content:// Uri ใน data / PHOTO_URI";

        public ICommand ScanCommand { get; }
        public ICommand ScanImageCommand { get; }
        public ICommand ScanPdfCommand { get; }
        public ICommand CancelScanCommand { get; }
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
        public ICommand HelpCommand { get; }
        public ICommand AboutCommand { get; }
        public ICommand SettingsCommand { get; }
        public ICommand ExportPdfCommand { get; }

        /// <summary>หน้าที่ใช้แสดง dialog / เปิดหน้าสแกน — ตั้งจาก MainPage</summary>
        public Page? Host { get; set; }

        public MainViewModel()
        {
            ScanCommand = new Command(async () => await ScanAsync());
            ScanImageCommand = new Command(async () => await ScanImageAsync());
            ScanPdfCommand = new Command(async () => await ScanPdfAsync());
            CancelScanCommand = new Command(() =>
            {
                if (scanCancel == null)
                    return;
                BusyText = "กำลังยกเลิก…";
                scanCancel.Cancel();
            });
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
            HelpCommand = new Command(async () => { if (Host != null) await Host.Navigation.PushAsync(new HelpPage()); });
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
            IsScanning = true;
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
                IsScanning = false;
            }
        }

        /// <summary>เลือกภาพจากคลังภาพแล้วอ่าน barcode ในภาพ</summary>
        /// <param name="sharedPath">ไฟล์ที่แอพอื่นแชร์มา — อ่านไฟล์นี้เลยแทนการเปิดตัวเลือกรูป</param>
        private Task ScanImageAsync(string? sharedPath = null) => ScanFileAsync(
            sharedPath,
            // ตัวเลือกรูปของระบบ — ไม่ต้องขอสิทธิ์อ่านคลังภาพ
            async () => (await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions { SelectionLimit = 1 }))?.FirstOrDefault(),
            async path => (await BarcodeImageReader.ReadAsync(path)).Select(r => (0, r)).ToList(),
            "อ่านภาพนี้ไม่ได้",
            "ไม่พบ Barcode / QR Code ในภาพนี้ — ลองใช้ภาพที่ชัดขึ้น หรือครอบให้เห็น Barcode ใหญ่ขึ้น",
            "เลือกภาพอื่น");

        /// <summary>เลือกไฟล์ PDF แล้วอ่าน barcode ทุกหน้า (กดยกเลิกระหว่างอ่านได้)</summary>
        /// <param name="sharedPath">ไฟล์ที่แอพอื่นแชร์มา — อ่านไฟล์นี้เลยแทนการเปิดตัวเลือกไฟล์</param>
        private Task ScanPdfAsync(string? sharedPath = null) => ScanFileAsync(
            sharedPath,
            () => FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "เลือกไฟล์ PDF", FileTypes = FilePickerFileType.Pdf }),
            async path =>
            {
                using var cancel = new CancellationTokenSource();
                scanCancel = cancel;
                try
                {
                    return await BarcodePdfReader.ReadAsync(path, AskPdfPasswordAsync, ChoosePagesAsync,
                        (page, number, total) => BusyText = total == 1 ? $"กำลังอ่านหน้า {page}" : $"กำลังอ่านหน้า {page} ({number}/{total})",
                        cancel.Token);
                }
                finally
                {
                    scanCancel = null;
                    BusyText = null;
                }
            },
            "อ่าน PDF นี้ไม่ได้",
            "ไม่พบ Barcode / QR Code ในหน้าที่เลือก",
            "เลือกไฟล์อื่น");

        /// <summary>แอพอื่นแชร์ไฟล์มาระหว่างที่แอพเปิดอยู่</summary>
        public void OnSharedFileReceived()
        {
            if (!CanScanShared)
                Toast.Show("จะอ่านไฟล์ที่แชร์มาเมื่อกลับไปหน้าแรก");
            ScanPendingShared();
        }

        /// <summary>อยู่ที่หน้าแรกและไม่มีงานค้าง — ไม่แทรกระหว่างถ่ายรูปหรือตั้งค่าอยู่</summary>
        private bool CanScanShared => !isScanning && !isBusy && !isReceivingShared
            && Host is { Navigation: { ModalStack.Count: 0, NavigationStack.Count: <= 1 } };

        /// <summary>อ่านไฟล์ที่แชร์มา ถ้ามีรออยู่และพร้อมอ่าน (ไม่พร้อม = ถูกเรียกอีกครั้งเมื่องานเดิมจบหรือกลับมาหน้าแรก)</summary>
        public void ScanPendingShared()
        {
            if (SharedFile.HasPending)
                // รอให้งานที่เรียกมาทำขั้นตอนของตัวเองจบก่อน
                Host?.Dispatcher.Dispatch(async () => await ScanSharedAsync());
        }

        private async Task ScanSharedAsync()
        {
            if (!SharedFile.HasPending || !CanScanShared)
                return;
            string? path = null;
            isReceivingShared = true;
            try
            {
                bool isPdf;
                IsBusy = true;
                try
                {
                    (path, isPdf) = await SharedFile.CopyPendingAsync();
                }
                finally
                {
                    IsBusy = false;
                }
                await (isPdf ? ScanPdfAsync(path) : ScanImageAsync(path));
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
            finally
            {
                if (path != null)
                    DeletePickedCopy(path);
                isReceivingShared = false;
                ScanPendingShared(); // แชร์ไฟล์ใหม่มาระหว่างอ่านไฟล์เดิม
            }
        }

        /// <summary>PDF ที่ตั้งรหัสผ่าน — ใช้เปิดไฟล์ครั้งนี้เท่านั้น ไม่เก็บไว้ (null = ยกเลิก)</summary>
        private Task<string?> AskPdfPasswordAsync(bool wrong)
            => Host!.DisplayPromptAsync("PDF นี้ตั้งรหัสผ่านไว้", wrong ? "รหัสผ่านไม่ถูกต้อง ลองอีกครั้ง" : "ป้อนรหัสผ่านเพื่อเปิดไฟล์",
                "เปิด", "ยกเลิก", placeholder: "รหัสผ่าน", keyboard: Keyboard.Password)!;

        /// <summary>PDF หลายหน้า — ถามว่าจะอ่านหน้าไหน พิมพ์ผิด = ถามใหม่ (null = ยกเลิก)</summary>
        private async Task<IReadOnlyList<int>?> ChoosePagesAsync(int pageCount)
        {
            var text = $"1-{pageCount}";
            var error = "";
            while (true)
            {
                var message = $"PDF นี้มี {pageCount} หน้า — พิมพ์หน้าที่จะอ่าน เช่น 3 หรือ 1-5 หรือ 1,3,5-8";
                text = await Host!.DisplayPromptAsync("เลือกหน้าที่จะอ่าน", error.Length == 0 ? message : $"{error}\n{message}",
                    "อ่าน", "ยกเลิก", placeholder: "ทุกหน้า", initialValue: text);
                if (text == null)
                    return null;
                if (PageRange.TryParse(text, pageCount, out var pages, out error))
                    return pages;
            }
        }

        /// <summary>เลือกไฟล์ → อ่าน barcode → เก็บในประวัติ — ไม่พบ = เลือกไฟล์อื่นได้ / พบหลายตัว = ให้เลือก</summary>
        /// <param name="read">คืน barcode พร้อมเลขหน้า (0 = ไม่มีเลขหน้า) — OperationCanceledException = ผู้ใช้ยกเลิก</param>
        private async Task ScanFileAsync(string? sharedPath, Func<Task<FileResult?>> pick, Func<string, Task<IReadOnlyList<(int Page, ScanResult Result)>>> read,
            string readError, string notFound, string pickAnother)
        {
            if (isScanning || IsBusy || Host == null)
                return;
            IsScanning = true;
            try
            {
                while (true)
                {
                    var file = sharedPath != null ? new FileResult(sharedPath) : await pick();
                    sharedPath = null; // รอบถัดไป ("เลือกไฟล์อื่น") ใช้ตัวเลือกไฟล์ตามปกติ
                    if (file == null)
                        return;

                    IReadOnlyList<(int Page, ScanResult Result)> results;
                    IsBusy = true;
                    try
                    {
                        results = await read(file.FullPath);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        throw new InvalidOperationException($"{readError}\n{ex.Message}", ex);
                    }
                    finally
                    {
                        IsBusy = false;
                        DeletePickedCopy(file.FullPath);
                    }

                    if (results.Count == 0)
                    {
                        if (await Host.DisplayAlertAsync("ไม่พบ Barcode", notFound, pickAnother, "ปิด"))
                            continue;
                        return;
                    }

                    if ((results.Count == 1 ? results[0].Result : await ChooseResultAsync(results)) is { } result)
                    {
                        ScanHistory.Add(result); // Changed -> Reload
                        LastResult = History.FirstOrDefault();
                    }
                    return;
                }
            }
            catch (OperationCanceledException)
            {
                // ผู้ใช้กดยกเลิกระหว่างอ่าน
            }
            catch (Exception ex)
            {
                await ShowErrorAsync(ex);
            }
            finally
            {
                IsScanning = false;
            }
        }

        /// <summary>พบ barcode หลายตัว — ให้ผู้ใช้เลือก (null = ยกเลิก)</summary>
        private async Task<ScanResult?> ChooseResultAsync(IReadOnlyList<(int Page, ScanResult Result)> results)
        {
            // เลขนำหน้าทำให้ข้อความไม่ซ้ำกัน แม้ตัดข้อความยาวแล้วเหมือนกัน
            var labels = results
                .Select((r, i) =>
                {
                    var value = r.Result.Value;
                    var text = (value.Length > 60 ? value[..60] + "…" : value).ReplaceLineEndings(" ");
                    return r.Page > 0 ? $"{i + 1}. หน้า {r.Page}: {text}" : $"{i + 1}. {text}";
                })
                .ToArray();
            var choice = await Host!.DisplayActionSheetAsync($"พบ {results.Count} รายการ", "ยกเลิก", null, labels);
            var index = Array.IndexOf(labels, choice);
            return index < 0 ? null : results[index].Result;
        }

        /// <summary>ตัวเลือกรูป/ไฟล์คัดลอกไฟล์มาไว้ใน cache ของแอพ — ลบเมื่ออ่านเสร็จ (ไม่แตะไฟล์นอก cache)</summary>
        private static void DeletePickedCopy(string path)
        {
            try
            {
                // เทียบ path จริง: ระบบคืนทั้ง /data/data/… และ /data/user/0/… (symlink ของโฟลเดอร์เดียวกัน)
                using var file = new Java.IO.File(path);
                using var cache = new Java.IO.File(FileSystem.CacheDirectory);
                if (file.CanonicalPath.StartsWith(cache.CanonicalPath + "/", StringComparison.Ordinal))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"delete picked copy failed: {ex}");
            }
        }

        private async Task TakePhotoAsync()
        {
            if (isScanning || Host == null)
                return;
            IsScanning = true;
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
                    // ตามลำดับที่ถ่าย (หรือที่ผู้ใช้เรียงใหม่) — รูปสุดท้ายอยู่บนสุดของประวัติ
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
                IsScanning = false;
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
                PdfViewer.Open(path);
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
