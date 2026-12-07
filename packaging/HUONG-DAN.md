# Tạo VietSpell-Phase2-Setup.exe offline — cài toàn máy (x64)

Bộ đóng gói này tạo một tệp cài đặt ngoại tuyến duy nhất (`out\VietSpell-Phase2-Setup.exe`) cho **VietSpell v6**, gồm tệp VSTO đã ký, dữ liệu nhị phân `lexicon-vi.bin`, `ngram-vi.bin` và bộ tài liệu giấy phép (`LICENSE`, `DATA-LICENSES.md`, `NOTICE`). Luật Biên tập `JournalismRules.tsv` nằm trong `VietSpell.Probe.dll`; script đóng gói từ chối DLL thiếu dữ liệu này. Dùng Windows PowerShell 5.1 (`powershell.exe`).

Máy đóng gói cần Windows, PowerShell và .NET SDK 8 x64 trở lên (8.0.428 / 9.0.205 đã đủ). Máy đích cần Windows 10/11 desktop **x64 native (AMD64)**, Word desktop x86 hoặc x64 đã cài và kích hoạt, và quyền admin để cài/gỡ. Launcher chặn Windows x86, ARM64 (kể cả giả lập), Windows Server và Windows cũ.

## 1. Chuẩn bị bản Release có đủ dữ liệu Phase 2

1. Sinh trước `data\lexicon-vi.bin` và `data\ngram-vi.bin` theo đúng hash ghim trong `DATA-LICENSES.md` (xem mục *Tạo và phân phối dữ liệu Tier 2* trong `README.md`).
2. Build sạch cấu hình `Release` bằng MSBuild 17 (VS 2022 / Build Tools) với chứng chỉ ký manifest hợp lệ trên máy Windows:

   ```powershell
   & 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\amd64\MSBuild.exe' .\VietSpell.Probe.csproj /t:Rebuild /p:Configuration=Release "/p:ManifestCertificateThumbprint=$thumbprint"
   ```

3. Xác nhận `bin\Release` có đủ **9 tệp**:
   - `VietSpell.Probe.dll`, `VietSpell.Probe.dll.manifest`, `VietSpell.Probe.vsto`, `Microsoft.Office.Tools.Common.v4.0.Utilities.dll`
   - `lexicon-vi.bin`, `ngram-vi.bin`
   - `LICENSE`, `DATA-LICENSES.md`, `NOTICE`

## 2. Đóng gói trên Windows — cần mạng lần đầu

Mở PowerShell trong thư mục `packaging\` và chạy:

```powershell
.\Build-Setup.ps1
```

Hoặc chỉ định rõ thư mục `bin\Release`:

```powershell
.\Build-Setup.ps1 -ReleaseDir 'C:\Projects\vietspell-word\bin\Release'
```

Script dùng đúng WiX `5.0.2` cùng hai extension (`WixToolset.BootstrapperApplications.wixext`, `WixToolset.Util.wixext`) cài cục bộ vào `packaging\.tools\`, tải và kiểm tra chữ ký Authenticode của `.NET Framework 4.8 Runtime offline` và `VSTO Runtime redistributable` lưu trong `packaging\redist\`, dựng `VietSpell-Phase2.msi` (x64) và `VietSpell-Phase2-Setup.exe` (launcher x86), sau đó chạy `wix burn extract -o ... -oba ...` để đối chiếu SHA-256 nguyên vẹn từng byte cả ba gói nhúng trước khi xuất `out\VietSpell-Phase2-Setup.exe`.

> **Lưu ý:** Không đưa `.tools\`, `redist\`, `out\` hay `.bin` vào Git.

## 3. Cài thử ngoại tuyến trên máy đích (tài khoản thường + Word x86/x64)

1. Đóng mọi phiên Word (`Get-Process WINWORD -ErrorAction SilentlyContinue` rỗng).
   - **Với người dùng cuối cài/nâng cấp qua `VietSpell-Phase2-Setup.exe`**: MSI dùng khóa cố định `HKLM\Software\Microsoft\Office\Word\Addins\VietSpell.Word` và `MajorUpgrade`; kiểm tra sau nâng cấp từ `1.0.4` lên `1.0.5` chỉ hiện một tab `VietSpell`.
   - **Với máy dev/kiểm thử từng build cục bộ hoặc dùng bản per-user cũ**: gỡ bản cài per-user cũ (nếu có) và dọn khóa dev thừa (`VietSpell.Probe`, `VietSpell.ReleaseTest`) trong `HKCU` để tránh Word nạp song song hai đăng ký gây trùng tab `VietSpell`:

     ```powershell
     $hkcuAddins = 'HKCU:\Software\Microsoft\Office\Word\Addins'
     Get-ChildItem -LiteralPath $hkcuAddins -ErrorAction SilentlyContinue |
         Where-Object { $_.PSChildName -in @('VietSpell.Probe', 'VietSpell.ReleaseTest') } |
         Remove-Item -Recurse -Force
     ```

   - Từ bản này, lệnh build `Release` trong `VietSpell.Probe.csproj` đã tự động đặt `RegisterAddIn=false` nên sẽ không tự tạo lại khóa `HKCU\...\VietSpell.Probe` nữa.
2. Chép duy nhất tệp `VietSpell-Phase2-Setup.exe` sang máy đích, ngắt mạng, đối chiếu SHA-256 rồi chạy:

   ```powershell
   $log = Join-Path $env:TEMP 'VietSpell-Phase2-install.log'
   $run = Start-Process .\VietSpell-Phase2-Setup.exe -ArgumentList @('-log', ('"{0}"' -f $log)) -Wait -PassThru
   $run.ExitCode
   ```

3. Kiểm tra sau khi cài (PowerShell x64):

   ```powershell
   $key = 'HKLM\Software\Microsoft\Office\Word\Addins\VietSpell.Word'
   reg.exe query $key /reg:32
   reg.exe query $key /reg:64
   Get-ChildItem -LiteralPath (Join-Path $env:ProgramFiles 'VietSpell.Word')
   ```

   Cả hai registry view (32-bit và 64-bit) phải có khóa `VietSpell.Word` với `LoadBehavior=3` và `Manifest=file:///C:\Program Files\VietSpell.Word\VietSpell.Probe.vsto|vstolocal`; thư mục `C:\Program Files\VietSpell.Word` chứa đủ **9 tệp** trên.

4. Đăng nhập tài khoản Windows thường, mở Word:
   - Xác nhận khởi động Word không tải `lexicon-vi.bin` hay `ngram-vi.bin` cho tới lần bấm **Kiểm tra** đầu tiên.
   - Kiểm tra tài liệu mẫu có lỗi chính tả + lỗi ngữ cảnh (`dực rỡ`, `líu no`, `trò truyện`, `trân chọng`, `thân iêu`) và `fixtures/vietspell-spelling.docx` (5/5).
   - Xác nhận luật báo chí và nhắc nghĩa xuất hiện ngay lần quét đầu. Bỏ chọn rồi bật lại **Tùy chọn → Nhắc nghĩa từ dễ dùng nhầm**: pane tự quét lại. Thêm từ thử qua **Quản lý từ hay sai…**, đóng hộp thoại và xác nhận từ đó được áp dụng khi quét lại.

## 4. Nâng cấp, gỡ cài đặt và ký phân phối

- Bộ này giữ nguyên `UpgradeCode` toàn máy của MSI và Burn, tăng phiên bản lên `1.0.5` và đổi `ProductCode` để nâng cấp từ bản toàn máy `1.0.4`.
- Gỡ qua **Settings → Apps → Installed apps → VietSpell** sẽ xóa cả 9 tệp và hai khóa registry, giữ nguyên runtime dùng chung.
- EXE/MSI chưa ký Authenticode; trước khi phát hành rộng, cần ký lại manifest bằng chứng chỉ tin cậy, ký MSI trước khi nhúng và ký Burn engine + EXE cuối.
- Chứng chỉ tự ký chỉ dành cho phát triển hoặc kiểm thử có kiểm soát. Máy khác không tự tin cậy chứng chỉ ký manifest; xác minh danh tính và dấu vân tay chứng chỉ trước khi quản trị viên thiết lập niềm tin theo chính sách máy thử. Không chia sẻ khóa riêng và không tắt SmartScreen hay hạ Trust Center để cài. Windows SmartScreen có thể cảnh báo nếu bộ cài chưa có uy tín, kể cả khi manifest đã ký.

**Trạng thái bàn giao:** đã kiểm tra cấu trúc XML/PowerShell; chưa chạy WiX build trên Windows và chưa chạy cài/gỡ/Word desktop thực tế.
