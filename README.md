# Caminco

A .NET MAUI (Android) barcode/QR scanner app, built from the scanner in the **SDA – Sylar X Dragon** app
(`SdBarcodeScanner`, `CameraStallWatchdog`, BarcodeScanning.Native.Maui / ML Kit).
It can also **take photos** with CameraX, using the same camera code as SDA's QC photos (`SdDocumentCamera`), one at a time or several in a row ("หลายรูป" on the camera screen; the app remembers the choice).
**Other apps can call both scanning and photo capture through an Android Intent and get the result back.**

- Package: `th.co.inisis.caminco` (change `ApplicationId` in `Caminco.csproj`)
- Requires Android 10 (API 29) or later

## Build / Run

```powershell
dotnet build Caminco/Caminco.csproj -f net11.0-android -c Debug
dotnet run   --project Caminco/Caminco.csproj -f net11.0-android      # install on a connected device
dotnet publish Caminco/Caminco.csproj -f net11.0-android -c Release  # APK (signing must be set up first)
```

## Auto update

Same as SDA: Google Play In-App Updates, flexible type. Each time the main page's activity resumes, the app asks Play for a newer version code. If there is one, Play shows its own dialog; the download runs in the background, then the app asks to restart ("รีสตาร์ทเลย" / "ไว้ก่อน").

- A version the user turned down is offered again after 24 hours; a newer version is offered right away.
- Nothing is shown while a camera or PDF page is open (a restart would lose photos not saved yet); it waits until the main page is back. Scans and photos requested by other apps never show it.
- Works only when the app was installed from Google Play. On a device with a sideloaded APK it does nothing. To publish an update, upload an `.aab` with a higher `ApplicationVersion`.

## Scanning

- **สแกน** on the main page opens the camera. The arrow next to it opens a menu: สแกนด้วยกล้อง / สแกนจากภาพ / สแกนจาก PDF.
- **Zoom:** the scan camera opens at the zoom used last time (2x the first time), also when opened by another app. The value is limited to what the camera supports. The preview stays black until the zoom is applied, so the 1x picture is not shown first.
- **Aim mode (โหมดเล็งเป้า):** off by default: any barcode in view is read (the first one found if there are several). When on, a red dot is shown and only the barcode under it is read. Switch it with the target button at the top left of the scan camera or in ⋮ → ตั้งค่า; it is remembered and also applies when another app opens the scanner.
- **สแกนจากภาพ (from an image):** pick a picture in the system photo picker (no storage permission needed) and the app reads the barcode in it. Several barcodes in one picture: choose one from a list. None found: pick another picture. Pictures are reduced to at most 4000 px on the long side before reading. The result goes to the history like a camera scan; the picture itself is not kept. Main page only, not available to Intent callers.
- **สแกนจาก PDF (from a PDF):** pick a file in the system file picker. If it has more than one page, the app asks which pages to read (`3`, `1-5`, `1,3,5-8`; default all). Each page is rendered with Android's `PdfRenderer` (3500 px on the long side, about 300 dpi for A4) and read, one page at a time (a page with no barcode is read again in four enlarged parts, for small barcodes), with progress and a cancel button. Several barcodes: choose one from a list that shows the page number. Password-protected files: the app asks for the password (used once, not stored). This needs Android 12 or later with `PdfRendererPreV` (SDK extension 13, delivered through Google Play system updates); on other devices the app says the file cannot be opened. Main page only.
- **Share to the app:** in another app, share or open ("เปิดด้วย") one image or PDF and choose Caminco ("สแกน Barcode"). It is read the same way as above (page selection, list of codes, history). If the app is busy or on another page, the file waits until the main page is free. Only `content://` files are accepted; the temporary copy is deleted after reading.

## Taking photos

- **รูปเดียว (single):** shoot → review (retake / ใช้รูปนี้). The review appears about 1.2 s after the shutter; the full image keeps saving in the background while the user looks at it.
- **หลายรูป (multiple):** the shutter is ready again right away, and full images save in the background one at a time. A thumbnail and "เสร็จ (n)" replace the close button. "เสร็จ" opens the set: delete photos, pick one filter for all, tap a photo to rotate/crop/filter just that one (swipe left/right there to go to the next/previous photo; edits are kept. While zoomed in, or inside a crop frame, a drag moves the photo or frame instead), press and hold then drag to change the order, "ถ่ายเพิ่ม" to go back, "ใช้ n รูป" to finish. Back with photos taken asks before discarding them. At most 20 photos per set from the main page.
  - **Changed order:** on "ใช้ n รูป" the set's own capture times are handed out again in the new order (first photo gets the earliest, at least 1 second apart), and each file's name (`IMG_yyyyMMdd_HHmmss_fff.jpg`), modified date and EXIF date are set to match, so sorting by name or by date gives the same order. The date printed on a photo (footer stamp) stays the real capture time. If the order was not changed, or the set becomes a PDF, files are not touched.
- **Document filters** (shown when "แก้ไขรูปหลังถ่าย" is on):

  | Filter | Result |
  |---|---|
  | ต้นฉบับ (`NONE`) | Unchanged |
  | เอกสาร (`DOCUMENT`) | Removes shadows and uneven light, paper becomes white, text darker; ink and stamp colors stay |
  | ขาวดำเทา (`GRAYSCALE`) | Same as เอกสาร, in gray |
  | ขาว-ดำ (`BLACK_WHITE`) | Scanner/photocopy look with smooth text edges |

  The filter estimates the paper color from a ~96 px copy of the photo and divides it out, so it is meant for documents; on ordinary photos dark areas get grainy. It runs on all CPU cores (about 0.2 s for a 12 MP photo, measured on a Galaxy A23 debug build). Edits are applied once, from the original file, when the user finishes.
- **Zoom:** in the review/editor, pinch or double-tap (2.5x at the tapped point, double-tap again to go back), up to 5x; drag with one finger to pan. The crop frame follows the zoomed image, so it can be placed precisely. Zoom stays when the filter changes and resets on rotate / เริ่มใหม่. Works with the editor off too (zoom only, no crop frame).
- **PDF from several photos:** in multiple mode, the set's review has a ⋮ menu (top right) with "Export เป็น PDF". It opens the export page:
  - every page in a row, numbered 1, 2, 3 … n; press and hold a page, then drag it to change the order (numbers update right away)
  - file name (default `Caminco_yyyyMMdd_HHmmss`; characters not allowed in file names become `_`)
  - paper size: `A4` or `Letter` (portrait or landscape to match each photo, scaled to fit with a ~8 mm margin), or `พอดีรูป` (each page is the photo's shape, no margin)
  - file size: ต้นฉบับ / มาตรฐาน / เล็ก (table below)

  Paper and file size are remembered for next time and are the defaults for Intent callers. "สร้าง PDF" applies each photo's edits (rotate/crop/filter), then puts the photos in one PDF in the order shown, one photo per page; ยกเลิก or back returns to the set. With ต้นฉบับ the JPEGs are embedded as they are (no re-encoding, file size ≈ the photos' total). The photo files are deleted afterwards, so the history gets one PDF item (file name and page count, first-page thumbnail, เปิด / แชร์ / บันทึก).
- **PDF from photos in the history:** the main page's ⋮ menu has "Export เป็น PDF". It opens a grid of the photos in the history: tap photos in the order the pages should go (a number shows each page), "ทั้งหมด" picks every photo oldest first, then "Export เป็น PDF (n หน้า)" opens the same export page (ยกเลิก there returns to the selection). The photos stay in the history; only the PDF item is added. เปิด opens it in the device's PDF app, บันทึก copies it to `Download/Caminco`. PDFs are not written to the gallery. If creating the PDF fails, the photos are kept in the history instead.
- **Header / footer on photos:** set in ⋮ → ตั้งค่า → ข้อความบนรูป (header text, footer text, date and time). The app adds a white bar above and/or below the photo (the photo itself is not covered) and writes it into the JPEG, so it is in saved photos, gallery copies, shared files and PDF pages. Header is centered; in the footer, text is on the left and the date/time (when the photo was taken, `dd/MM/yyyy HH:mm` in the device's culture) on the right, or centered when only one is set. Text is one line in the app's Prompt font, about 3% of the photo width; long text shrinks to 70% and then ends with "…". It is applied in the same step as rotate/crop/filter (one decode, one JPEG encode). Leave everything empty to turn it off. The settings apply to photos taken from the main page only; Intent callers use `HEADER_TEXT` / `FOOTER_TEXT` / `STAMP_DATE_TIME`.
- **Full-screen viewer:** on the main page, tap the latest photo (expand icon in the corner) to open it full screen with the same zoom, plus ปิด / แชร์. Back first resets the zoom, then closes. To view an older photo, tap it in the history first.
- **Memory on large sensors:** `อัตโนมัติ` resolution captures at most ~50 MP (~12 MP on low-RAM devices), so 100–200 MP sensors do not capture the full sensor. Every decode checks a budget (half of the RAM available now, at most a quarter of total RAM) and decodes smaller instead of running out of memory; if it still fails, the user sees "หน่วยความจำไม่พอ…" instead of a crash. The editor decodes only the cropped region (`BitmapRegionDecoder`), edits share the one-at-a-time save queue, and multiple mode keeps at most 2 unsaved photos in memory (the shutter waits briefly if the user shoots faster than photos save).

## Using it from another app (Android Intent)

| | |
|---|---|
| Action | `th.co.inisis.caminco.SCAN` or `com.google.zxing.client.android.SCAN` (apps that used to call ZXing Barcode Scanner work unchanged) |
| Explicit component | `th.co.inisis.caminco/th.co.inisis.caminco.ScanIntentActivity` |

**Input extras** (all optional)

| Extra | Type | Description |
|---|---|---|
| `PROMPT_MESSAGE` | string | Message shown on the scan screen |
| `SCAN_FORMATS` | string / string[] | Formats to read, e.g. `"QR_CODE,CODE_128"` (omit = all formats) |
| `SCAN_MODE` | string | `QR_CODE_MODE`, `PRODUCT_MODE`, `ONE_D_MODE`, `DATA_MATRIX_MODE`, `AZTEC_MODE`, `PDF417_MODE` |
| `ALLOW_MANUAL_INPUT` | bool | Show the "manual entry" button (default `true`) |
| `TORCH_ON` | bool | Turn the flash on at start (default `false`) |
| `SAVE_HISTORY` | bool | Save the result to this app's history (default `true`) |

**Result**: `RESULT_OK` with these extras

| Extra | Type | Description |
|---|---|---|
| `SCAN_RESULT` | string | The scanned text |
| `SCAN_RESULT_FORMAT` | string | `QR_CODE`, `CODE_128`, `EAN_13`, … — manual entry = `MANUAL` |
| `SCAN_RESULT_BYTES` | byte[] | Raw data (if any) |
| `SCAN_RESULT_SOURCE` | string | `CAMERA` or `MANUAL` |

If the user presses back or denies camera permission, you get `RESULT_CANCELED`.

Supported formats: `QR_CODE, MICRO_QR_CODE, DATA_MATRIX, AZTEC, PDF_417, MICRO_PDF_417, CODE_128, CODE_39, CODE_93, CODABAR, EAN_13, EAN_8, ITF, UPC_A, UPC_E, RSS_14`

### Kotlin

```kotlin
private val scanLauncher = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { r ->
    if (r.resultCode == Activity.RESULT_OK) {
        val code = r.data?.getStringExtra("SCAN_RESULT")
        val format = r.data?.getStringExtra("SCAN_RESULT_FORMAT")
    }
}

scanLauncher.launch(Intent("th.co.inisis.caminco.SCAN").apply {
    putExtra("PROMPT_MESSAGE", "สแกน Serial ของเครื่อง")
    putExtra("SCAN_FORMATS", "CODE_128,QR_CODE")
})
```

Apps targeting Android 11+ must add this to their own `AndroidManifest.xml`:

```xml
<queries>
    <intent><action android:name="th.co.inisis.caminco.SCAN" /></intent>
</queries>
```

### .NET MAUI (the caller side, e.g. the SDA app)

```csharp
// MainActivity
public static TaskCompletionSource<string?>? ScanTcs;
const int ScanRequestCode = 4711;

public void LaunchExternalScan(string? prompt)
{
    var intent = new Intent("th.co.inisis.caminco.SCAN");
    intent.PutExtra("PROMPT_MESSAGE", prompt);
    StartActivityForResult(intent, ScanRequestCode);
}

protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
{
    base.OnActivityResult(requestCode, resultCode, data);
    if (requestCode == ScanRequestCode)
        ScanTcs?.TrySetResult(resultCode == Result.Ok ? data?.GetStringExtra("SCAN_RESULT") : null);
}
```

### Testing with adb

```sh
adb shell am start -a th.co.inisis.caminco.SCAN --es PROMPT_MESSAGE "test" --es SCAN_FORMATS QR_CODE
```

(`am start` does not receive the result. Use it to check that the scan screen opens; to see the result, look at the "Scan history" list in the app.)

## Photo capture from another app (Android Intent)

| | |
|---|---|
| Action | `th.co.inisis.caminco.CAPTURE` or `android.media.action.IMAGE_CAPTURE` (`MediaStore.ACTION_IMAGE_CAPTURE`) |
| Explicit component | `th.co.inisis.caminco/th.co.inisis.caminco.PhotoIntentActivity` |

> On Android 11+, the system only routes an implicit `IMAGE_CAPTURE` to the camera app that came with the device.
> To use this app, call `setPackage("th.co.inisis.caminco")`, or use the `th.co.inisis.caminco.CAPTURE` action.

**Input extras** (all optional)

| Extra | Type | Description |
|---|---|---|
| `output` (`MediaStore.EXTRA_OUTPUT`) | Uri | Write the JPEG to this Uri (you must grant write permission, e.g. `ActivityResultContracts.TakePicture` does) |
| `PROMPT_MESSAGE` | string | Message shown on the camera screen |
| `MAX_SIZE` | int | Scale so the longest side is at most this many px (default `4000`); `0` = original camera image (rotation stored in EXIF) |
| `JPEG_QUALITY` | int | 1–100 (default `90`) |
| `REVIEW` | bool | Show the photo for review before sending (retake allowed) (default `true`) |
| `TORCH_ON` | bool | Turn the flash on at start |
| `SAVE_HISTORY` | bool | Keep the photo in this app's history (default `true`; `false` = temporary file, deleted after 1 day) |
| `FILTER` | string | Document filter: `NONE`, `DOCUMENT`, `GRAYSCALE` or `BLACK_WHITE` (case-insensitive; unknown values are ignored). When "edit after capture" is on, this filter is preselected and the user can change it; otherwise (or with `REVIEW = false`) it is applied as is. Omitted = the user's last filter in the editor, none when the editor is off |
| `EDIT` | bool | Turn the editor after capture (rotate/crop/filter) on or off for this request, whatever the "แก้ไขรูปหลังถ่าย" setting says. Omitted = the setting. No effect with `REVIEW = false` |
| `MULTIPLE` | bool | Take several photos in a row and return them together (`Intent.EXTRA_ALLOW_MULTIPLE` also works). The user shoots without a review after each photo, then taps "เสร็จ" to review the set: delete or edit single photos, pick one filter for all. Ignored when `output` is given (a single Uri can hold only one photo) |
| `MAX_PHOTOS` | int | Most photos per set with `MULTIPLE` (default `20`, at most `100`). When reached, the review opens by itself |
| `PDF_QUALITY` | string | Image size in the PDF with `OUTPUT_FORMAT = PDF`: `ORIGINAL`, `STANDARD` or `SMALL` (see "PDF file size choices" below; case-insensitive). Omitted or unknown = the last choice on the export page (default `STANDARD`) |
| `PDF_PAGE_SIZE` | string | Paper size with `OUTPUT_FORMAT = PDF`: `A4`, `LETTER` or `FIT` (page = photo shape, no margin; case-insensitive). Omitted or unknown = the last choice on the export page (default `A4`) |
| `HEADER_TEXT` | string | Text in a bar added above the photo (one line, at most 200 characters; the photo is not covered). Also in PDF pages |
| `FOOTER_TEXT` | string | Text in a bar added below the photo |
| `STAMP_DATE_TIME` | bool | Put the date and time the photo was taken in the bottom bar (on the right when `FOOTER_TEXT` is set). If none of these three is sent, nothing is stamped; the app's own header/footer settings do not apply to Intent callers. Works with `REVIEW = false`, `MULTIPLE` and `OUTPUT_FORMAT = PDF` |
| `OUTPUT_FORMAT` | string | `JPEG` (default) or `PDF` (case-insensitive): return one PDF file with one photo per page instead of JPEGs. Works with or without `MULTIPLE`, and `MULTIPLE` also works with `output` here (the PDF is one file) |

**Result**: `RESULT_OK`

| | Description |
|---|---|
| `data` (`intent.data`) | `content://th.co.inisis.caminco.photos/...` with a temporary read grant, or the `output` Uri if one was given |
| `PHOTO_URI` | string, same as `data` |
| `PHOTO_WIDTH`, `PHOTO_HEIGHT` | int, size of the upright image |
| `PHOTO_MIME_TYPE` | `image/jpeg` |
| `PHOTO_FILTER` | string, the filter actually applied (`NONE`, `DOCUMENT`, `GRAYSCALE`, `BLACK_WHITE`); may differ from `FILTER` if the user changed it |
| extra `data` (Bitmap) | Thumbnail, only for `IMAGE_CAPTURE` without `output` (the standard Android contract) |
| `PHOTO_COUNT` | int, number of photos (always set; `1` without `MULTIPLE`) |
| `PHOTO_URIS` | string[], every photo in shooting order, or the order the user dragged them into; `ClipData` holds the same Uris with the same read grant |
| `PHOTO_WIDTHS`, `PHOTO_HEIGHTS` | int[], per photo |
| `PHOTO_FILTERS` | string[], per photo (a single photo's filter can differ from the set's) |

The single-photo fields (`data`, `PHOTO_URI`, `PHOTO_WIDTH`, …) describe the first photo, so callers that don't know about `MULTIPLE` keep working.

With `OUTPUT_FORMAT = PDF` the result has no `PHOTO_*` extras (the photos are inside the PDF):

| | Description |
|---|---|
| `data` (`intent.data`) | `content://` Uri of the PDF (type `application/pdf`, temporary read grant, same Uri in `ClipData`), or the `output` Uri if one was given |
| `PDF_URI` | string, same as `data` |
| `PDF_PAGE_COUNT` | int, number of pages (= photos) |

If the user closes the screen, denies camera permission, or saving fails, you get `RESULT_CANCELED`.

### Kotlin

```kotlin
// 1) Let this app return a content:// Uri
private val photoLauncher = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { r ->
    if (r.resultCode == Activity.RESULT_OK) {
        val uri = r.data?.data ?: return@registerForActivityResult
        contentResolver.openInputStream(uri)?.use { /* read the JPEG */ }
    }
}
photoLauncher.launch(Intent("th.co.inisis.caminco.CAPTURE").apply {
    putExtra("PROMPT_MESSAGE", "ถ่ายรูปหน้าร้าน")
    putExtra("MAX_SIZE", 1920)
    putExtra("FILTER", "DOCUMENT")
})

// 2) Several photos at once
private val batchLauncher = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { r ->
    if (r.resultCode == Activity.RESULT_OK) {
        val clip = r.data?.clipData ?: return@registerForActivityResult
        for (i in 0 until clip.itemCount) {
            contentResolver.openInputStream(clip.getItemAt(i).uri)?.use { /* read the JPEG */ }
        }
    }
}
batchLauncher.launch(Intent("th.co.inisis.caminco.CAPTURE").apply {
    putExtra("MULTIPLE", true)
    putExtra("MAX_PHOTOS", 10)
    putExtra("FILTER", "DOCUMENT")
})

// 2b) Several photos as one PDF
private val pdfLauncher = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { r ->
    if (r.resultCode == Activity.RESULT_OK) {
        val uri = r.data?.data ?: return@registerForActivityResult
        val pages = r.data?.getIntExtra("PDF_PAGE_COUNT", 0)
        contentResolver.openInputStream(uri)?.use { /* read the PDF */ }
    }
}
pdfLauncher.launch(Intent("th.co.inisis.caminco.CAPTURE").apply {
    putExtra("MULTIPLE", true)
    putExtra("OUTPUT_FORMAT", "PDF")
    putExtra("FILTER", "DOCUMENT")
})

// 3) Standard TakePicture: the caller prepares the Uri itself
private val takePicture = registerForActivityResult(object : ActivityResultContracts.TakePicture() {
    override fun createIntent(context: Context, input: Uri) =
        super.createIntent(context, input).setPackage("th.co.inisis.caminco")
}) { ok -> if (ok) { /* photo is already written to photoUri */ } }
takePicture.launch(photoUri)
```

Apps targeting Android 11+ must add this to their `<queries>`:

```xml
<intent><action android:name="th.co.inisis.caminco.CAPTURE" /></intent>
```

### Testing with adb

```sh
adb shell am start -a th.co.inisis.caminco.CAPTURE --es PROMPT_MESSAGE "test" --ei MAX_SIZE 1920
adb shell am start -a th.co.inisis.caminco.CAPTURE --es FILTER BLACK_WHITE --ez REVIEW false
adb shell am start -a th.co.inisis.caminco.CAPTURE --ez MULTIPLE true --ei MAX_PHOTOS 5
adb shell am start -a th.co.inisis.caminco.CAPTURE --ez EDIT true --es FILTER NONE
adb shell am start -a th.co.inisis.caminco.CAPTURE --ez MULTIPLE true --es OUTPUT_FORMAT PDF --es FILTER GRAYSCALE
adb shell am start -a th.co.inisis.caminco.CAPTURE --ez MULTIPLE true --es OUTPUT_FORMAT PDF --es PDF_QUALITY SMALL --es PDF_PAGE_SIZE FIT
adb shell "am start -a th.co.inisis.caminco.CAPTURE --es HEADER_TEXT 'Company Ltd.' --es FOOTER_TEXT 'Site A' --ez STAMP_DATE_TIME true"
```

## Settings (menu ⋮ → ตั้งค่า)

| Setting | Effect |
|---|---|
| โหมดเล็งเป้า (aim mode) | Off by default (any barcode in view is read). On = read only the barcode under the red dot. Same switch as the target button at the top left of the scan camera |
| แก้ไขรูปหลังถ่าย (edit after capture) | Off by default. When on, the review step after each photo becomes an editor: rotate left/right, drag a crop frame, and pick a document filter (original, document, grayscale, black & white; the last choice is remembered). In multiple mode the set's review gets the filter bar, and each photo opens in the same editor. Edits are applied once, from the original file, when the user taps "ใช้รูปนี้" / "ใช้ n รูป". Applies to Intent callers too, unless they send `REVIEW = false` |
| บันทึกลงคลังภาพอัตโนมัติ (auto-save to gallery) | Off by default. When on, a copy of each photo is written to `Pictures/Caminco` (MediaStore) as soon as the user taps "ใช้รูปนี้" / "ใช้ n รูป", so it survives history deletion and uninstall. Also applies to Intent callers, except temporary photos requested with `SAVE_HISTORY = false` |
| ความละเอียดภาพถ่าย (photo resolution) | `อัตโนมัติ` (default: at most ~50MP, ~12MP on low-RAM devices, scaled to 4000px) or one of the 4:3 sizes the main back camera reports through Camera2. When a size is chosen, photos from the main page are kept at that size (`MAX_SIZE = 0`); Intent callers still get their own `MAX_SIZE` |
| ข้อความบนรูป: Header / Footer / ใส่วันที่และเวลา | Empty and off by default. Adds a header bar and/or footer bar (text, date and time taken) to every photo taken from the main page, including PDF pages; see "Header / footer on photos" above. Not applied to Intent callers |

PDF file size choices (export page and `PDF_QUALITY`), measured with 3 photos at 3000×4000. Photos are shrunk one at a time, upright, and the temporary files are deleted afterwards:

| Choice | Long side | JPEG quality | 3 photos |
|---|---|---|---|
| ต้นฉบับ (`ORIGINAL`) | as taken | as taken | ~4.1 MB |
| มาตรฐาน (`STANDARD`, default) | 2000 px (~170 dpi on A4) | 80 | ~0.6 MB |
| เล็ก (`SMALL`) | 1400 px (~120 dpi on A4) | 70 | ~0.2 MB |

Photos already smaller than the limit are embedded as they are.

## User guide (menu ⋮ → คู่มือการใช้งาน)

Shows `docs/user-guide.html` (Thai) inside the app, offline. The file is packed into the app as an asset, so edit it only in `docs` and rebuild.

## About (menu ⋮ → เกี่ยวกับ)

The about page shows the app logo, version and build, a short description, the developer, the package name, and credits for the libraries, services and fonts the app uses (each one opens its project or license page in the browser):

| Credit | By | License |
|---|---|---|
| .NET MAUI | Microsoft | MIT |
| BarcodeScanning.Native.Maui | Alen Friščić | MIT |
| ML Kit Barcode Scanning | Google | ML Kit Terms of Service |
| AndroidX CameraX | Google / AOSP | Apache License 2.0 |
| Google Play In-App Updates | Google | Play Core SDK Terms of Service |
| Material Icons (Round) | Google | Apache License 2.0 |
| Prompt font | Cadson Demak | SIL Open Font License 1.1 |

When a package or font is added or removed, update the list in `Views/AboutPage.cs` too. The logo (`Resources/Images/about_logo.svg`) is the app icon's background and foreground combined, so change it together with `Resources/AppIcon/*.svg`.

## Project structure

| File | Purpose |
|---|---|
| `Controls/SdBarcodeScanner.cs` | Full-screen camera with flash and manual-entry buttons (from SDA) |
| `Controls/CameraStallWatchdog.cs` | Detects a stalled camera (from SDA, no longer depends on Shell) |
| `Views/ScanPage.cs` | Scan screen, used both from the main page and from an Intent |
| `Controls/SdCamera.cs` + `Platforms/Android/SdCameraHandler.cs` | CameraX camera: preview + full-resolution capture, picks the main lens, zoom/exposure, tap to focus (from SDA's `SdDocumentCamera`). The photo page captures without a new focus pass (continuous AF is already running; forcing AF added ~2 s) |
| `Views/PhotoPage.cs` | Photo screen: shutter, flash, single/multiple mode, review/editor (rotate, crop, filter), the set's review in multiple mode (⋮ menu → Export เป็น PDF) |
| `Services/PhotoStore.cs` + `Platforms/Android/PhotoProcessor.cs` | Rotates/scales and writes JPEG (in the background, one at a time), editor previews (cached base image), thumbnails, document filters (lookup table + `Parallel.For` over locked pixels, needs `AllowUnsafeBlocks`), saves to gallery, writes to an `output` Uri |
| `Services/PdfQuality.cs` | PDF options: size levels (`ORIGINAL` / `STANDARD` / `SMALL`) and paper sizes (`A4` / `LETTER` / `FIT`) with Thai names and Intent values |
| `Services/PdfWriter.cs` | Writes the PDF: A4, Letter or photo-shaped pages, JPEGs embedded as is (`DCTDecode`), EXIF rotation applied with the page matrix. `PdfDocument` from Android was not used because it stores images losslessly (hundreds of MB for 20 pages) |
| `Services/PhotoFilter.cs` | Filter list, Thai display names, Intent values (`NONE` / `DOCUMENT` / `GRAYSCALE` / `BLACK_WHITE`) |
| `Platforms/Android/PhotoIntentActivity.cs` / `PhotoIntentContract.cs` | Receives photo Intents and returns the photos through FileProvider (`${applicationId}.photos`), with every Uri in `ClipData` |
| `Views/MainPage.xaml` | Main page: scan / take-photo buttons, latest result (copy/share/open link, or share/save photo to gallery; tap the photo to view it full screen), history |
| `Views/HistoryPhotoPickerPage.cs` | Main menu "Export เป็น PDF": pick photos from the history in page order |
| `Views/PdfExportPage.cs` | "Export เป็น PDF" page: numbered pages you can drag to reorder, file name, paper size, file size |
| `Views/PhotoViewerPage.cs` | Full-screen photo viewer with pinch / double-tap zoom and share |
| `Platforms/Android/ScanIntentActivity.cs` | Activity that receives the Intent, returns `setResult` and finishes |
| `Platforms/Android/ScanIntentContract.cs` | Action/extra names, reads the request, builds the result |
| `Platforms/Android/ShareTargetActivity.cs` + `SharedFile.cs` | Receives `SEND` / `VIEW` of an image or PDF without a screen of its own, forwards it to `MainActivity` in this app's task, and copies the file to the cache for reading |
| `Platforms/Android/BarcodePdfReader.cs` + `PdfPages.cs` | Reads barcodes from PDF pages; opens the file with `PdfRenderer`, or `PdfRendererPreV` when it has a password |
| `Platforms/Android/PdfViewer.cs` | Opens a PDF from the history in another app; leaves Caminco itself out of the list |
| `Services/BarcodeFormatMap.cs` | Converts between format names (library ↔ ZXing) |
| `Platforms/Android/PlayAppUpdate.cs` | Google Play in-app update (from SDA) |
| `Views/HelpPage.cs` | User guide page: a WebView showing `docs/user-guide.html` |
| `Views/AboutPage.cs` | About page: logo, version, developer, credits |
| `Views/SettingsPage.cs` + `Services/AppSettings.cs` | Settings page and the values stored in Preferences |
| `Controls/CropOverlay.cs` | Crop frame drawn over the photo in the editor (drag corners / move), and pinch / double-tap zoom and pan of the image under it (also used by the viewer with the crop frame off) |
| `Services/DeviceMemory.cs` | Low-RAM detection, the `อัตโนมัติ` capture limit, and the memory budget for decoding photos |
| `Services/ScanHistory.cs` | Stores scan, photo and PDF history in Preferences (last 100 items; photo/PDF files are deleted when they drop out of history) |

`App.CreateWindow` checks which activity created the window: `ScanIntentActivity` → a window containing only `ScanPage`, `PhotoIntentActivity` → a window containing only `PhotoPage`;
`MainActivity` → the main page. Requests from other apps open in the caller's task and do not bring up this app's main page.
