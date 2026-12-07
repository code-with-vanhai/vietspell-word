# VietSpell Word — đề xuất Tier 2 ngoại tuyến

**Đã chọn C: Tier 1 → OOV theo cụm (Phase 1) → real-word bằng n-gram (Phase 2).** Chạy theo yêu cầu từ nút Kiểm tra, hoàn toàn ngoại tuyến. ONNX là non-goal v1.

## Bằng chứng và giới hạn

- Đối chứng tổng hợp với Wiktionary/LibreOffice chỉ bổ sung gợi ý cho lỗi đã phát hiện. Gợi ý mới đúng **12/13**; bản nền không phát hiện lỗi nào trong **19** ca nhầm cụm. Kết quả gợi ý không chứng minh khả năng phát hiện lỗi mới.
- Đối chứng tổng hợp theo cụm (40 lỗi/1.156 tiếng sạch): dò theo cặp trực tiếp có **63** báo nhầm; thêm phủ cụm lân cận bắt **17/20** lỗi real-word nhưng có **9** báo nhầm; OOV theo cụm bắt **8/12** ca OOV, **0** báo nhầm. Bộ luật cấu trúc thử nghiệm bắt **7/8** ca cấu trúc, **0** báo nhầm. Bigram từ riêng phần giải nghĩa/ví dụ chỉ bắt **4/20** real-word, **1** báo nhầm; không dùng con số này làm dự báo cho mô hình huấn luyện trên văn xuôi. Đây là đối chứng đã lộ nhãn, không phải phép đo trên tài liệu Word thật.
- `dực rỡ` → `rực rỡ`, `líu no` → `líu lo`, `trò truyện` → `trò chuyện`: sinh ứng viên từ nhóm nhầm âm đầu/cuối, dấu và một phép sửa; xếp hạng cả phương án **giữ nguyên** trong ngữ cảnh. `chọng` → `trọng` trong `trân chọng`: nếu thiếu chứng thực trong kho tiếng sạch, dùng OOV làm tín hiệu; chỉ báo khi có ứng viên cụm duy nhất được chứng thực mạnh và ngữ cảnh ủng hộ. Không kết luận sai chỉ vì thiếu từ trong kho. Các ca này dùng để hồi quy, không nhập làm danh sách cặp hoặc chọn ngưỡng theo chúng.

## Phương án

Ước tính **phần tăng thêm** trên Windows x64, CPU laptop 4–8 lõi, khoảng 350 tiếng/trang, 7.000 tiếng/20 trang; độ trễ chạy ấm chỉ tính bộ dò, **không** tính Word COM/hiển thị. Kích thước là gói nén, RAM là bộ nhớ tăng khi hoạt động. Chưa đo.

| Phương án | Gói / RAM | 1 trang / 20 trang; lần dùng đầu | Recall và báo nhầm; quyền phân phối |
|---|---:|---|---|
| A. Từ điển tiếng + cụm 2–3 tiếng, n-gram làm trơn/backoff, tập nhầm có cấu trúc | +3–15 MB / +15–60 MB | 5–30 ms / 0,1–0,6 s; nạp thêm 50–300 ms | Rẻ và giải thích được; bỏ sót khi ngữ cảnh ngắn hoặc lạ. Thiếu bao phủ y khoa/pháp lý làm tăng FP nếu chọn theo tần suất tuyệt đối. Cần quyền tái phân phối corpus, kho từ và chỉ mục dẫn xuất. |
| B. MLM tiếng Việt nhỏ, ONNX INT8, tiến trình riêng; chấm ứng viên/bản gốc trong cùng cửa sổ | +45–150 MB / +150–400 MB | 80–400 ms / 1,6–8 s; nạp thêm 0,5–2 s | Có thể xếp hạng theo ngữ cảnh xa hơn; hiếm từ và token hóa tiếng lạ vẫn có thể sinh FP. Không cho mô hình viết lại tự do. Cần quyền rõ cho weights, tokenizer, bản lượng tử và runtime; license mã nguồn không cấp quyền cho weights. |
| C. Lai: Tier 1 hiện tại + OOV theo cụm + chỉ chấm n-gram cho ứng viên đạt điều kiện | +2–10 MB / +10–45 MB | 3–20 ms / 0,06–0,4 s; nạp thêm 30–200 ms | Đánh đổi recall lấy ít FP và độ trễ thấp; giữ cảnh báo Tier 1, ngưỡng riêng cho OOV/real-word. Không cần ONNX hoặc runtime khác. Cùng điều kiện quyền như A, nhưng tập dữ liệu phát hành nhỏ hơn. |

- **Word x86/.NET Framework 4.8:** đọc chỉ mục nhị phân một lần khi quét lần đầu, vào mảng phẳng (`char[]`, `uint[]`, `ulong[]`), đóng tệp ngay. Không `MemoryMappedFile`, không giữ chuỗi managed cho từng mục từ. Đo working set và bộ nhớ ảo riêng trên x86.
- **ONNX ngoài v1:** nếu đánh giá lại, tính đến [Defender ASR chặn Office sinh tiến trình con](https://learn.microsoft.com/en-us/defender-endpoint/attack-surface-reduction-rules-reference#block-all-office-applications-from-creating-child-processes). Không yêu cầu hạ chính sách.

Tất cả: mục tiêu **xấp xỉ 0 ms tăng thêm ở startup** vì không khởi tạo kho từ, model, worker hay IPC lúc mở Word. Đo riêng startup p50/p95, lần dùng đầu, độ trễ ấm của lõi và từ Ribbon đến danh sách trên Word desktop. Các lỗi real-word khó hơn OOV ở cả ba phương án; chưa có ước lượng recall đáng tin trên dữ liệu Word thực.

## Lộ trình và tiêu chí phát hành

1. **Phase 1 — OOV:** MIT cho mã, CC0-1.0 cho TSV, CC BY-SA 4.0 cho `lexicon-vi.bin` và `ngram-vi.bin` tương lai; nguồn, hash và attribution trong [DATA-LICENSES.md](../DATA-LICENSES.md) và [NOTICE](../NOTICE). Không dùng LibreOffice trong sản phẩm. VSLX 1 lưu ID theo thứ tự ordinal UTF‑16, reserve 0–15 (`UNK/BOS/EOS/NUM/CAP/ENG` = 0–5), chuẩn hóa `oa/oe/uy` và `i/y` trước tra ID. Một tiếng chưa chứng thực + một sửa đổi duy nhất qua ngữ cảnh 2–3 tiếng và chặn phủ cụm lân cận. Không đề xuất bản sửa trùng ID; không dùng tần suất lặp ≥3 để che OOV. `<CAP>` chỉ dựa trên cách viết hoa giữa câu đã thấy trong chính tài liệu. Ưu tiên TSV > cấu trúc > OOV; chỉ chọn phạm vi UTF‑16 của lỗi. **Bỏ qua từ này** chỉ sống trong RAM của phiên tài liệu. Không từ điển cá nhân trên đĩa.
2. **Phase 2 — Noisy Channel + 3-gram hai chiều:** dùng cùng ID với lexicon; buộc pin phiên bản và hash lexicon khi build/nạp n-gram. Ba mức ứng viên: (1) nhầm dấu/Telex và âm Việt có cấu trúc; (2) Damerau–Levenshtein 1; (3) hai phép sửa chỉ khi có ít nhất một lỗi có cấu trúc, phạt mạnh hơn. Bản gốc luôn là ứng viên không sửa. So tổng log-xác suất hai hướng (backoff 3→2→1) trừ chi phí sửa. Ba cổng chống báo nhầm: (1) bảo vệ tên riêng/thuật ngữ, mã và ranh giới; (2) đủ số chứng thực độc lập cho cụm đã sửa, không phá cụm đúng lân cận; (3) chênh điểm đủ lớn so với cả nguyên văn lẫn ứng viên thứ hai. Thiếu dữ liệu thì im lặng. Không cache theo hash đoạn trong Phase 1–2. Không truyền COM sang luồng nền; nếu chạy nền chỉ chuyển chuỗi đã lọc và bỏ kết quả khi nguồn đổi.
3. **Phase 2.5 — Field phức tạp:** Phase 1–2 vẫn bỏ toàn đoạn giao field. Chỉ đánh giá cắt vùng field sau khi kiểm thử trên Word desktop với add-in như EndNote, gồm field lồng, trích dẫn động, cập nhật danh mục tài liệu tham khảo và ánh xạ vị trí.
4. **Đo mù rồi mới phát hành:** tách theo tài liệu/nguồn; báo precision, recall OOV/real-word và FP/1.000 tiếng theo miền, gồm học thuật/EndNote, y tế, pháp lý, tên riêng và Việt–Anh. Mục tiêu thử nghiệm: precision ≥95%, ≤1 FP/1.000 tiếng sạch mỗi miền, 0 báo nhầm tên riêng/Việt–Anh trong tập thử, recall ≥60% OOV và ≥35% real-word. Đo startup, lần dùng đầu/độ trễ ấm, và xác nhận không lưu văn bản ra đĩa.
