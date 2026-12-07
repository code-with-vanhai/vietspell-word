# VietSpell Word — bản thử dò chính tả ngoại tuyến

Bấm **VietSpell → Kiểm tra** trong DOCX thông thường hoặc tài liệu Word mới chưa lưu mà Word nhận là DOCX không macro. Bản thử đọc nội dung hiện có trong Word, kể cả chỉnh sửa chưa lưu, không cần bookmark hay biến tài liệu. Danh sách bên phải theo thứ tự tài liệu, có nhãn `[Bảng]`. Bấm dòng hoặc dùng mũi tên rồi Enter để đến đúng lần xuất hiện; tự đặt con trỏ trong Word để sửa. **Không tự sửa, không chèn dấu vào DOCX, không gửi dữ liệu hoặc ghi nội dung ra đĩa.**

- **Trước/Tiếp** không vòng lại. **Ẩn mục này** (`Delete`) chỉ ẩn vị trí đã chọn trong cửa sổ hiện tại, và chỉ giữ qua lần quét lại nếu thân tài liệu chưa đổi. **Ẩn cả từ** (`Alt+C`) ẩn kết quả trùng chữ (không phân biệt hoa/thường hoặc NFC/NFD) trong các pane của tài liệu đang mở, kể cả sau khi sửa và quét lại; đóng rồi mở tài liệu sẽ xóa danh sách ẩn. Không lưu danh sách ra đĩa.
- `F5` quét lại. `Ctrl+C` trong danh sách, hoặc **Tùy chọn → Sao chép danh sách lỗi**, đưa các mục chưa ẩn vào bộ nhớ tạm dưới dạng văn bản thuần. Chỉ hiện banner nếu có đoạn bị loại hoặc lỗi không định vị được. Nếu thân tài liệu đã thay đổi, khung khóa danh sách cũ và đưa tiêu điểm về **Quét lại**. **Tùy chọn** mặc định đóng; **Dấu viền cam trên trang** mặc định tắt.
- Mỗi lần quét tự chạy kiểm tra chính tả, ngữ cảnh, chuẩn hóa báo chí và luật cá nhân. **Tùy chọn → Nhắc nghĩa từ dễ dùng nhầm** (`Alt+N`) mặc định bật; bỏ chọn chỉ ẩn nhắc nghĩa có sẵn, không tắt gợi ý sửa hay nhắc riêng do bạn tạo. Đổi tùy chọn quét lại khi đã có kết quả. Mục nhắc nghĩa có viền đứt và không có gợi ý thay thế.
- **Tùy chọn → Quản lý từ hay sai…** (`Alt+H`): thêm tối đa 500 mục, để trống **Từ đúng** nếu chỉ muốn nhắc. Lưu thay đổi sẽ tự quét lại nếu đã có kết quả. Luật v5 luôn được giữ; nếu luật riêng và luật báo chí chồng nhau, luật riêng được ưu tiên. Danh sách lưu tại `%APPDATA%\VietSpell\user-rules.tsv`, mỗi dòng `sai<TAB>đúng<TAB>ghi chú`; ghi chú và dòng chú thích không sửa trong hộp thoại. Có thể mở thư mục tệp từ hộp thoại.
- **0 lỗi nghi chính tả** chỉ nghĩa là không khớp luật hiện tại. Đây chưa phải từ điển tiếng Việt đầy đủ, chưa đo precision/recall trên ngữ liệu thực. Tên riêng, từ vay mượn và văn bản ngôn ngữ khác vẫn có thể bị báo nhầm.

## Bộ luật và quyền phân phối

- Chế độ chỉ dùng luật kiểm tra dấu thanh, ký tự lặp và cấu trúc âm tiết như `iê` đầu tiếng hoặc thiếu dấu móc trong `ươ`. Bỏ qua URL, mã và từ nối bằng dấu gạch; giữ các trường hợp hợp lệ như `cê`, `goòng`, `huơ` và `thuở`. Chế độ này không gợi ý sửa lỗi cấu trúc. Tham khảo [Kirby, Vietnamese (Hanoi Vietnamese), JIPA 2011](https://doi.org/10.1017/S0025100311000181) cho cấu trúc âm tiết và ràng buộc âm cuối/thanh.
- `data/VietnameseRules.tsv`, **VietSpell v3**, dữ liệu biên soạn riêng theo [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/legalcode). Chỉ giữ cặp lỗi được duyệt và luật lặp ký tự có ngữ cảnh; không tự sinh cặp lỗi bằng cách bỏ dấu thanh vì có thể tạo cụm đúng. Đánh dấu đúng tiếng cần sửa (`xung` → `sung` trong `bổ xung`) hoặc cả cụm nếu cả hai tiếng đổi. Không đưa dữ liệu LibreOffice vào sản phẩm.
- Lõi C# thuần chỉ nhận chuỗi và trả khoảng UTF‑16 nguyên gốc, không cần Word hay mạng; bản VSTO nạp TSV nhúng ở lần quét đầu. Không có worker, engine hay timer mới tại startup.
- Có `lexicon-vi.bin`: dò thêm tiếng ngoài từ điển khi có đúng một phương án sửa được chứng thực trong cụm; ngăn nối qua dấu câu và tránh tên từng viết hoa giữa câu trong tài liệu. Khung chi tiết hiện cụm trước/sau, nhưng chỉ chọn đúng tiếng lỗi.
- Có từ điển: gợi ý cho lỗi cấu trúc có đúng một cách sửa (`chậmm` → `chậm`), phát hiện Telex còn sót khi có từ tiếng Việt đứng cạnh xác nhận (`đi hojc` → `đi học`), và báo lặp từ chức năng như `và và`, không báo nếu cụm trước đó có trong từ điển như `tiền của của gia đình`.
- Có `ngram-vi.bin` (Phase 2): bổ sung kênh **[Ngữ cảnh]** dùng mô hình 3-gram hai chiều (Stupid Backoff), có cổng chống báo nhầm dựa trên chênh điểm, chứng thực cụm đích/PMI và phủ quyết bigram/trigram sạch. Thiếu mô hình hoặc lệch hash từ vựng thì tự lùi về Phase 1 + Tier 1.
- `data/JournalismRules.tsv` (CC0 1.0) được nhúng trong DLL và nạp ở lần quét đầu; thiếu dữ liệu thì pane báo trạng thái và giữ các kênh còn lại. Giấy phép mã [MIT](LICENSE); dữ liệu có [giấy phép riêng](DATA-LICENSES.md).
- Hai tập đã lộ nhãn chỉ dùng hồi quy, không đo khả năng tổng quát. V2 đã biết các nhãn `chuẩn đoán`, `xúc tích`, `chau chuốt`, `chỉnh chu`, `lãng mạng`, `sử lý`, `suất hiện`, `quy trìn`, `đièu kiên`, cùng các biến thể sinh từ `nghiên cứu`, `kết luận`, `thẩm định`, `triển khai`. Các luật âm tiết cũng đã được chỉnh sau khi xem nhóm báo nhầm. V3 không đưa lỗi của tập mù đã lộ vào dữ liệu; cần tập mù mới để đánh giá.
- Báo điểm khớp đúng span như trước, và báo riêng điểm **thay thế tương đương** (`python3 tests/score_equivalent.py REPORT.json`): chỉ ghép thêm nếu một phạm vi chứa phạm vi kia và áp dụng gợi ý cho ra cùng văn bản NFC sau khi coi chuỗi dấu cách/NBSP ngang là một dấu cách. Không đổi nhãn, không đánh đồng mọi giao nhau, không coi việc giữ nguyên khoảng trắng là lỗi chính tả.

## Phạm vi và điều hướng an toàn

- Không quét Protected View, hạn chế chỉnh sửa, Mark as Final, IRM hoặc định dạng không phải DOCX. Với tài liệu đã có đường dẫn, cần tên `.docx` và định dạng DOCX do Word xác nhận. Tài liệu mới chưa lưu có thể chưa có phần mở rộng nhưng vẫn cần Word báo định dạng DOCX và không có dự án VBA. Không suy đoán từ đuôi `.docx`: tệp 0 byte tạo bằng Explorer chỉ quét được nếu Word mở thành tài liệu thường và báo đúng định dạng; nếu Word báo định dạng khác/không đọc được trạng thái, VietSpell từ chối. Thông báo phân biệt lý do; chẩn đoán không ghi tên, đường dẫn hay nội dung.
- Đọc một lượt đoạn trong main story, gồm ô bảng; bỏ header, footer, comment, footnote/endnote, text box ngoài story chính. Không duyệt lại qua `Tables`.
- Bỏ **toàn đoạn** giao với field (mã và nội dung hiển thị, kể cả field lồng), content control, chữ ẩn, revision hoặc ký tự field/object không thể phân giải. Không phải chỉ bỏ citation hiển thị. Pane báo số đoạn bị loại và số kết quả không ánh xạ được. Field `QUOTE` tổng hợp không chứng minh tương thích với add-in tạo field phức tạp như EndNote; cần kiểm thử riêng trên Word desktop.
- NFC chỉ dùng để đối chiếu; điểm bắt đầu xác minh qua tiền tố Word và vùng lỗi phải khớp nguyên văn. Nếu độ dài theo UTF‑16 không ánh xạ thẳng được, điểm kết thúc cũng phải xác minh qua tiền tố. Không chèn bookmark. Khi bấm kết quả, kiểm tra lại cửa sổ, thân văn bản, vị trí, chữ và vùng loại. So toàn thân nguyên văn một lần mỗi cú bấm để bắt cả sửa cùng độ dài; không dựa vào độ dài, Undo hoặc cờ Saved. Chưa có số đo COM trên Windows.
- Không đổi định dạng, Track Changes, chế độ hiển thị field hoặc chính sách tin cậy. Thay đổi `TextRetrievalMode` chỉ áp vào đối tượng Range đọc trên luồng Word. Không có ghi/replace vào tài liệu.

## Build và thử trên Windows

1. Dùng Word desktop Office 16.x/Microsoft 365, VSTO Runtime, .NET Framework 4.8 targeting pack và MSBuild 17 có Office targets. Build với Visual Studio 2022 workload **Office/SharePoint development**, hoặc Rider chọn MSBuild của **VS 2022 Build Tools** trong **Toolset and Build**. Chuẩn bị hai tệp `.bin` theo hướng dẫn bên dưới trước khi build đầy đủ.
2. Manifest yêu cầu ký. Dùng chứng chỉ phát triển cục bộ đã được phép và có khóa riêng trong certificate store; không chia sẻ khóa riêng, không tắt ký hoặc hạ Trust Center. Có thể dùng chứng chỉ tự ký để phát triển: máy khác không tự tin cậy chứng chỉ đó, và Windows SmartScreen vẫn có thể cảnh báo khi mở bộ cài. Xem [hướng dẫn ký phân phối](packaging/HUONG-DAN.md#4-nâng-cấp-gỡ-cài-đặt-và-ký-phân-phối) trước khi chia sẻ `.exe`. Với Rider/Build Tools, đặt `$thumbprint` tại máy thử rồi chạy (điều chỉnh đường dẫn MSBuild nếu bản cài khác):

   ```powershell
   & 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\amd64\MSBuild.exe' .\VietSpell.Probe.csproj /t:Rebuild /p:Configuration=Debug "/p:ManifestCertificateThumbprint=$thumbprint"
   ```

3. Kiểm tra DLL, `.dll.manifest` và `.vsto` trong `bin\Debug` (hoặc `bin\Release`). Lưu ý: cấu hình `Debug` vẫn tự đăng ký khóa `HKCU\...\Word\Addins\VietSpell.Probe` cho F5 trong Visual Studio, còn cấu hình `Release` đã **tắt tự đăng ký (`RegisterAddIn=false`)** để không tạo tab `VietSpell` trùng khi đóng gói/cài bản MSI (`HKLM\...\VietSpell.Word`). Nếu máy thử từng build `Debug` hoặc tạo khóa thử nghiệm cũ (`VietSpell.Probe`, `VietSpell.ReleaseTest`) và thấy hai tab `VietSpell`, đóng Word rồi xóa riêng khóa dev thừa trong `HKCU:\Software\Microsoft\Office\Word\Addins\`; luôn chỉ giữ một đăng ký VietSpell duy nhất mỗi máy. Khi xong thử nghiệm dev, bỏ chọn **VietSpell — bản thử** trong COM Add-ins hoặc chạy Clean trong Visual Studio; không đổi đăng ký add-in khác.
4. Dùng bản sao `fixtures/vietspell-spelling.docx` (không có mốc). Trong **Print Layout**, bấm **Kiểm tra**. Dự kiến 5 lỗi: ba lần `xung` trong `bổ xung` (hai ở thân trang đầu, một cuối ô trang cuối) và hai `chậmm` (NFC sau emoji và NFD). Nếu có từ điển, cả hai mục `chậmm` có gợi ý `chậm`; nếu không, chỉ báo lỗi cấu trúc. Tên/từ đúng/tiếng Anh không bị báo; field, chữ ẩn và revision không hiện. Có thể chọn vùng NFD mà không vẽ được viền khi Word không ánh xạ trực tiếp khoảng UTF‑16. Đây là **kỳ vọng cần xác minh trên Word**.
5. Bấm hai lần trùng chữ từ các vị trí khác nhau; bỏ qua một lần và kiểm tra lần còn lại. Sửa thử `chậmm` → `chậmn` (cùng độ dài) hoặc sửa thành `chậm`, bấm lỗi khác từ kết quả cũ: phải yêu cầu Quét lại, không cuộn nhầm. Quét lại **không lưu file** phải phản ánh nội dung mới. Thử hai cửa sổ cùng DOCX và đóng/mở lại. Thử DOCX Protected View/IRM, `.docm`, bảng gộp, phần field bắt đầu ở đoạn trước, mục hết danh sách và pane hẹp/bàn phím. Không đổi bảo mật hoặc scale để cho ca đạt.
6. Kiểm Stitch A/B trên Word ở 100%, 125%, 150%, 200% và khi chuyển giữa hai màn hình có DPI khác nhau: pane 320, Segoe UI, không cắt chữ/nút (thanh hành động được xếp hai hàng khi thiếu chiều ngang), không nháy khi chọn nhanh, và 5 dòng fixture phân biệt được bằng ngữ cảnh. Thử lỗi dài, emoji, NFD, huy hiệu **Bảng**, dòng chọn viền xanh, đọc danh sách bằng Narrator và chế độ tương phản cao. Thu nhỏ chiều cao pane: nút, chi tiết và tùy chọn vẫn tới được bằng cuộn và Tab; dòng chọn gần cuối vẫn trong tầm nhìn.
7. Kiểm điều kiện quét và chẩn đoán cửa sổ trên Word thật:
   - `Ctrl+N` → nhập `thân iêu` → **Kiểm tra**, **Quét lại**, bấm vào kết quả `iêu`, chưa lưu ở mọi bước. So với DOCX mẫu người dùng, DOCX Strict và DOCX đã lưu có chỉnh sửa chưa lưu. Xác nhận không hiện hộp Save, không đổi `Saved`/định dạng hay dấu thời gian của file.
   - Explorer → **New → Microsoft Word Document**: ghi kích thước ban đầu, mở tệp mà không lưu, nhập mẫu rồi kiểm tra. Ghi riêng `Path` rỗng/có giá trị, `SaveFormat` và mã từ chối; thử cả sau khi tự lưu thành DOCX trên bản sao. Nếu Word không mở, ở Protected View hoặc không báo định dạng DOCX, không mở rộng luật chỉ vì tên file.
   - Thử riêng DOCX Restricted Editing, Mark as Final, IRM, Protected View (Ribbon có thể không hiện), và `.doc`, `.docm`, `.rtf`, `.txt`, `.odt`; thêm `.docm`/RTF đổi đuôi thành `.docx` nếu Word mở được mà không hạ bảo mật, và tài liệu chưa lưu có VBA nếu tạo được. Nếu Word tự từ chối mở, ghi nhận là chặn của Word, không tính là thử qua VietSpell.
   - Sau khi có kết quả, bật hạn chế chỉnh sửa hoặc Mark as Final rồi thử **Quét lại** và bấm kết quả cũ; không được đọc thân tài liệu hoặc chọn vùng. Đối chiếu thông báo và Trace (chỉ trạng thái/mã, không tên/đường dẫn/nội dung). Thử cả khi một DOCX hợp lệ và một cửa sổ Protected View cùng mở.
8. Thử Phase 1 trên Word x86 và x64: build sạch có/không có `data/lexicon-vi.bin`; kiểm tệp bên cạnh DLL đã nạp và các giấy phép đi kèm. Mở Word, xác nhận chưa mở lexicon đến khi bấm Kiểm tra; sau lần quét, xác nhận tệp không bị khóa. Thử bản không có tệp hoặc tệp hỏng sau khi khởi động lại Word: pane vẫn trả Tier 1. Không dùng bộ ký, Publish hay đăng ký khi chỉ kiểm biên dịch.
9. Với DOCX có `🙂 trân chọng` dạng NFC/NFD và hai cửa sổ cùng tài liệu: chọn đúng `chọng` và xem `trân chọng → trân trọng`. Thử `Delete` để ẩn một vị trí, `Alt+C` để ẩn cả từ, `F5` để quét lại và `Ctrl+C` để sao chép các mục chưa ẩn. Thử sao chép bằng nút trong **Tùy chọn**; thử `và và` để xác nhận thẻ chi tiết giải thích lỗi lặp từ. Với DOCX có field/EndNote, kiểm banner đếm đoạn bị loại. Sau chỉnh sửa cùng độ dài, bấm kết quả cũ: banner tài liệu đổi hiện, nút Trước/Tiếp bị vô hiệu, tiêu điểm vào **Quét lại**; quét lại xóa banner. Từ chối vì quyền bảo vệ phải báo riêng.

10. Thử Phase 2 trên Word x86 và x64 (kèm bộ đóng gói `packaging/`):
    - Build `Release` có đủ `data/lexicon-vi.bin` và `data/ngram-vi.bin`; kiểm đủ 9 tệp cạnh DLL (4 tệp VSTO + 2 `.bin` + `LICENSE`, `DATA-LICENSES.md`, `NOTICE`).
    - Mở Word, xác nhận cả hai tệp `.bin` chưa được mở khi khởi động Word; chỉ nạp khi bấm **Kiểm tra** lần đầu và đóng tay cầm tệp ngay sau khi đọc xong.
    - Quét tài liệu có `dực rỡ`, `líu no`, `trò truyện`, `trân chọng`, `thân iêu`, `quyết định sát nhập` và `yếu điểm`: gợi ý chính tả, ngữ cảnh và báo chí xuất hiện ngay. Bật/tắt **Nhắc nghĩa từ dễ dùng nhầm**: pane quét lại, chỉ mục nhắc nghĩa có sẵn thay đổi; các từ đã ẩn và luật cá nhân vẫn được giữ.
    - Xóa tạm hoặc thay `ngram-vi.bin` lệch từ vựng rồi khởi động lại Word: xác nhận pane vẫn trả đủ kết quả Tier 1 + Phase 1 và hiện thông báo trạng thái lùi an toàn, không lỗi ngoại lệ.
    - Đóng gói và cài thử ngoại tuyến từ `packaging/Build-Setup.ps1` theo [packaging/HUONG-DAN.md](packaging/HUONG-DAN.md).

### Tạo và phân phối dữ liệu Tier 2

Từ thư mục gốc của mã nguồn, chạy các lệnh sau theo thứ tự. Nếu GitHub Releases có phát hành dữ liệu, có thể lấy **cả hai tệp từ cùng một bản phát hành** thay cho việc tự dựng: đặt chúng trong `data/` trước khi build, và giữ `NOTICE` cùng `DATA-LICENSES.md` đi kèm.

```sh
curl -fL https://kaikki.org/viwiktionary/raw-wiktextract-data.jsonl.gz -o kaikki-vi.jsonl.gz
python3 tools/build_tier2_data.py kaikki-vi.jsonl.gz data/lexicon-vi.bin

curl -fL https://dumps.wikimedia.org/viwiki/20261201/viwiki-20261201-pages-articles1.xml-p1p832082.bz2 -o viwiki-20261201-p1.xml.bz2
python3 tools/build_ngram_data.py viwiki-20261201-p1.xml.bz2 data/lexicon-vi.bin data/ngram-vi.bin
```

Cả hai builder đều kiểm SHA‑256 của snapshot ghim trước khi ghi; nếu nguồn không khớp hash trong [DATA-LICENSES.md](DATA-LICENSES.md), builder dừng và không ghi đè tệp đích. Không đưa `.bin` vào Git. Build từ thư mục sạch: tạo `data/lexicon-vi.bin` và `data/ngram-vi.bin` **trước** khi build; gói VSTO/MSI phải chứa hai tệp `.bin` bên cạnh DLL cùng `LICENSE`, `DATA-LICENSES.md` và `NOTICE`. Một phiên Word dùng một bản chỉ mục; khởi động lại Word sau cập nhật.

Đề xuất phát hiện lỗi theo ngữ cảnh: [Tier 2 ngoại tuyến](docs/tier2-offline-proposal.md).

### Chạy kiểm tra và tạo fixture

```text
python3 -m unittest discover -s tests -v
python3 tools/make_fixture.py fixtures/vietspell-spelling.docx --case spelling
python3 tools/make_fixture.py artifacts/vietspell-spelling-20.docx --case spelling --pages 20
python3 tools/make_fixture.py artifacts/vietspell-spelling-100.docx --case spelling --pages 100
dotnet run --project tests/Rules.Checks.csproj
```

Trên Windows, dùng MSBuild của VS 2022 để kiểm thử các điều khiển WinForms độc lập với Word:

```powershell
MSBuild.exe tests\WinForms.Checks.csproj
.\tests\bin\WinForms\WinForms.Checks.exe
```
Để xuất ảnh WinForms 96 DPI, truyền đường dẫn PNG làm đối số cho `WinForms.Checks.exe`.


Python kiểm gói DOCX và builder; `RulesChecks` chạy lõi .NET 8 (không gọi Office), gồm fallback không có lexicon, bảo vệ tên, trường hợp mơ hồ, Unicode/offset, luật biên tập, kho từ cá nhân và ưu tiên không chồng lấn. Các fixture có bookmark từ probe cũ không phải nguồn kết quả của add-in.

### Đo hiệu năng (chưa chạy Windows)

Cùng Word, cấu hình và máy, không debugger; xen kẽ bản đối chứng và bản cần đo, chỉ nạp một bản mỗi lượt. Đo riêng: mở Word tới sẵn sàng (tắt/bật VietSpell; tách lần đầu sau đăng ký), bấm Ribbon tới danh sách, và bấm dòng tới khi vùng nhìn thấy. Dùng fixture 20/100 mục, đọc số trang thực từ Word, nếu đủ mẫu báo median/p95. Theo dõi riêng chi phí quét đồng bộ và chi phí đối chiếu toàn thân ở cú bấm. Trước khi mở rộng phạm vi, kiểm thử trên Word desktop với add-in tạo field phức tạp như EndNote.
