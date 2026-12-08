# Charge & Smash — Hướng dẫn Level Chart Tool

Tool web dùng để xếp level theo nhịp nhạc. Chạy offline, không cần cài đặt và không cần server.

```
Tools/LevelChartTool/
├── index.html        ← mở file này bằng Edge hoặc Chrome (double-click)
├── styles.css
├── js/analysis.js    ← dò beat: BPM, offset, phách mạnh, năng lượng
├── js/generator.js   ← gợi ý nốt, kiểm tra luật GDD, xuất JSON
├── js/app.js         ← giao diện: timeline, phát nhạc, chơi thử
├── levels/           ← các file Level JSON đã xuất (level_01.json, ...)
└── HUONG_DAN.md
```

---

## 1. Quy trình làm một level mới (checklist)

1. **Mở `index.html`** bằng Edge hoặc Chrome, rồi bấm **🎵 Mở nhạc** và chọn file mp3/wav/ogg.
   Sau khoảng 3–5 giây, tool sẽ tự:
   - dò **BPM** và **Offset** (thời điểm của beat 0 trong file nhạc),
   - đoán **phách 1 của ô nhịp**,
   - gợi ý sẵn một chart theo độ khó đang chọn.
2. **Kiểm tra nhịp bằng tai** (quan trọng nhất):
   - Bật **Metronome (M)**, bấm **▶ Phát** (hoặc Space) và nghe ở vài đoạn khác nhau: đầu bài, điệp khúc, cuối bài.
   - Tiếng click khớp trống/nhịp → OK.
   - Click đều nhưng *trước hoặc sau* nhạc một chút → chỉnh **±1 / ±10 ms** cho tới khi khớp.
   - Click nhanh hoặc chậm gấp đôi → bấm **÷2** hoặc **×2**, hoặc chọn một chip BPM ứng viên.
   - Click lúc đầu khớp, càng về sau càng lệch → BPM sai một chút. Gõ BPM chính xác vào ô BPM, tool sẽ tự căn lại offset.
   - Không đoán được BPM → bấm **Tap (T)** theo nhịp khoảng 8 lần khi nhạc đang phát.
3. **Chỉnh "Phách 1 của ô nhịp"** sao cho vạch đậm có số ô nhịp rơi đúng chỗ nhạc "vào câu" (tiếng bass/trống lớn đầu câu). Vạch metronome cao tiếng hơn là phách 1.
4. **Chọn Độ khó**, kéo **Mật độ**, rồi bấm **✨ Gợi ý nốt**. Muốn ra biến thể khác thì đổi **Seed**.
5. **Sửa tay** trên timeline (xem mục 3).
6. Mục **4 · Kiểm tra** phải **không còn lỗi đỏ ⛔**. Cảnh báo vàng ⚠️ là chỗ nên xem lại.
7. Chuyển sang **🎮 Chơi thử**:
   - Bấm Enter để phát, giữ Space để nạp, thả để đập.
   - Hoặc bật **Bot tự chơi Perfect** để xem cả chart chạy.
8. Điền **levelId / levelName / audioTrack**, rồi bấm **💾 Xuất JSON**. Lưu file vào `Tools/LevelChartTool/levels/`.
9. Đưa sang Unity: copy file nhạc vào đúng đường dẫn `audioTrack`, và copy file JSON vào thư mục level của game (xem mục 6).

> Tool tự lưu bản nháp trong trình duyệt. Mở lại tool sẽ khôi phục chart, nhưng bạn cần mở lại file nhạc.
> Muốn sửa một level đã xuất: bấm **📂 Mở JSON**, rồi **🎵 Mở nhạc**. BPM/offset trong JSON được giữ nguyên.

---

## 2. Quy ước thời gian (giống GDD)

| Khái niệm | Ý nghĩa |
|---|---|
| `bpm` | Tempo bài nhạc. 1 beat = 60 / bpm giây. |
| `offsetMs` | Thời điểm (ms) trong file nhạc của **beat 0**. Mọi `hitBeat` được tính từ mốc này. |
| `hitBeat` | Beat mà vật nằm dưới búa, cũng là lúc **thả** để đập. Có thể lẻ (12.5 = nửa phách). |
| `spawnBeat` | `hitBeat − T0`: lúc vật xuất hiện, Charge Circle bắt đầu thu nhỏ. Phải ≥ 0. |
| Bắt đầu giữ | `hitBeat − T1` = lúc Charge Circle khép lại. T1: Mềm 0.8 · Trung bình 1.4 · Cứng 2.0 beat. |

Thời điểm trong file nhạc của một nốt = `offsetMs/1000 + hitBeat × 60/bpm` (giây).

Trên timeline, mỗi nốt là một hình thoi tại `hitBeat`, kèm **thanh màu phía trước** là khoảng giữ nạp (`hitBeat − T1 → hitBeat`). Chọn một nốt sẽ hiện thêm vạch đứt **spawn**.

---

## 3. Thao tác trên timeline

| Thao tác | Kết quả |
|---|---|
| Click vào hàng **Cứng / Trung bình / Mềm** | Thêm nốt loại đó, bám theo Snap |
| Kéo nốt | Dời nốt |
| Chuột phải / **Delete** | Xoá nốt |
| **1 / 2 / 3** | Đổi nốt đang chọn thành Mềm / Trung bình / Cứng |
| **← / →** | Dời nốt đang chọn 1 nấc Snap |
| **Space** | Phát / dừng (chế độ Soạn) |
| Lăn chuột / **Ctrl + lăn** | Cuộn / zoom |
| Click thước hoặc waveform | Tua tới đó |
| Click thanh tổng quan phía trên | Nhảy tới đoạn đó |
| **Ctrl+Z / Ctrl+Y** | Hoàn tác / làm lại |
| **M** | Bật/tắt metronome |
| **Home** | Về đầu bài |

**Âm báo nốt:** khi phát ở chế độ Soạn, mỗi nốt kêu một tiếng tại `hitBeat`. Tiếng trầm là Cứng, tiếng cao là Mềm. Nghe tiếng này để biết nốt có rơi vào điểm nhấn của nhạc không.

**Tốc độ phát 0.75× / 0.5×:** dùng để soạn đoạn khó (cao độ nhạc sẽ thay đổi theo).

---

## 4. Tool gợi ý nốt như thế nào

1. **Dò beat:** tính spectral flux ra đường onset (đường tím), dùng autocorrelation để tìm tempo, khớp lưới beat với độ chính xác 1 ms, và ưu tiên BPM tròn nếu khớp tương đương.
   "Độ ổn định nhịp" cho biết lưới beat cố định có khớp suốt cả bài không. Nếu lệch trung vị lớn hơn 12 ms, bài có thể không giữ tempo cố định (thu live, có ritardando). Tool chỉ hỗ trợ **một BPM cho cả bài**.
2. **Điểm cho từng vị trí trên lưới:** dựa vào độ nhấn (onset), bass/kick, vị trí trong ô nhịp (phách 1 > phách 3 > phách khác > nửa phách) và năng lượng của đoạn nhạc (nền xanh).
3. **Chọn nốt bằng quy hoạch động:** lấy tập vị trí có tổng điểm cao nhất, với điều kiện khoảng cách giữa hai nốt liên tiếp không nhỏ hơn mức tối thiểu. Mức tối thiểu này **co lại ở đoạn sôi động và giãn ra ở đoạn nhẹ**.
4. **Gán loại vật:** nốt nhấn mạnh và có khoảng trống dài phía trước sẽ thành **Cứng** (gồng lâu cho cú đập lớn). Nốt nhẹ thành **Mềm**. Tool tự hạ loại nếu không đủ chỗ giữ nạp, và tránh hơn 3 nốt cùng loại liên tiếp.

Bảng mặc định theo độ khó, chỉnh được ở `PRESETS` trong `js/generator.js`:

| Độ khó | Khoảng cách nốt (beat) | Đệm | Lưới | Tỉ lệ Mềm/TB/Cứng |
|---|---|---|---|---|
| Easy | 4 – 8 | 1.0 | 1 beat | 55 / 35 / 10 % |
| Normal | 2 – 6 | 0.5 | 1 beat | 40 / 35 / 25 % |
| Hard | 1.5 – 4 | 0.5 | ½ beat | 35 / 35 / 30 % |
| Expert | 1.25 – 3 | 0.25 | ½ beat | 30 / 35 / 35 % |

**Đệm** là số beat tối thiểu giữa lúc **thả** nốt trước và lúc **bắt đầu giữ** nốt sau.

---

## 5. Luật kiểm tra (mục 4 · Kiểm tra)

| Mức | Luật |
|---|---|
| ⛔ Lỗi | `spawnBeat < 0`: vật phải xuất hiện trước khi nhạc bắt đầu. |
| ⛔ Lỗi | Phải bắt đầu giữ nốt sau trước khi thả nốt trước (`hitBeat[k+1] − T1[k+1] < hitBeat[k]`): không thể chơi được, vì chỉ có 1 ngón tay. |
| ⛔ Lỗi | Hai nốt trùng `hitBeat`, hoặc nốt nằm sau khi bài nhạc kết thúc. |
| ⚠️ Cảnh báo | Khoảng giữa lúc thả và lúc giữ tiếp nhỏ hơn mức **Đệm**. |
| ⚠️ Cảnh báo | `T0 − T1 < 0.5 beat`: Charge Circle gần như không kịp báo hiệu. Ví dụ T0 = 2 với vật Cứng. |
| ℹ️ Thông tin | Độ dài 1 beat (ms) và dung sai Perfect ±0.1 s tính ra bao nhiêu beat. BPM càng cao thì Perfect càng "rộng" so với nhịp. |

> Luật khoảng cách ở đây chặt hơn GDD. GDD chỉ ghi `hitBeat[k+1] >= hitBeat[k]`, điều kiện này chart nào cũng thoả.

---

## 6. Chế độ Chơi thử: giống luật Unity

Chế độ này mô phỏng đúng logic của `ChargeSmash3DGame.cs`:

- Mỗi lần nhấn sẽ gán vào **vật chưa xử lý kế tiếp**.
- **Overcharge:** giữ quá `T1 + 0.35 s`. Bị mất 1 tim và khoá input 1.2 beat; phải nhấn lại mới giữ được.
- **Miss:** thả lệch `hitBeat` quá ±`toleranceSec` (0.1 s), hoặc để vật trôi quá `hitBeat + 1`.
- **Weak:** giữ < 0.7 × T1. **Perfect:** |giữ − T1| ≤ 0.1 s. **Hit:** các trường hợp còn lại.
- Điểm: `100 × min(1 + combo × 0.1, 2)`. Hit được 60 %.

**Bù trễ âm thanh (ms):** nếu bạn thấy mình luôn bị "thả muộn", hãy tăng giá trị này (tai nghe Bluetooth thường cần 100–250 ms).

---

## 7. Đưa level vào Unity

1. Copy file nhạc vào project, ví dụ `Assets/Resources/Audio/Tracks/level_01.mp3`, rồi đặt `audioTrack = "Audio/Tracks/level_01"` (đường dẫn `Resources.Load`, không có đuôi file).
2. Copy file JSON, ví dụ vào `Assets/Resources/Levels/level_01.json`.
3. Khối `"editor"` trong JSON chỉ để tool mở lại. `JsonUtility` của Unity sẽ bỏ qua khối này.
4. **Lưu ý offset:** mỗi bộ giải mã MP3 (trình duyệt, Unity, FMOD) có thể lệch nhau vài ms đến khoảng 25 ms ở đầu file. Nếu chơi trong Unity thấy cả bài lệch đều, hãy chỉnh `offsetMs` (hoặc thêm *Audio Offset* trong Settings như GDD ghi là Open Item). Dùng **WAV** hoặc **OGG** sẽ ít lệch hơn MP3.

> Hiện tại `ChargeSmash3DGame.cs` **chưa đọc** Level JSON: nó vẫn sinh vật cứ 4 beat một cái và không phát nhạc. Cần thêm một bộ đọc chart (LevelLoader) để dùng file này trong game.

---

## 8. Mẹo làm level hay

- **Nốt Cứng (giữ 2 beat)** hợp nhất ở chỗ nhạc "dồn" về một cú nhấn lớn: đầu điệp khúc, sau đoạn break. Người chơi gồng lực theo đoạn build-up.
- **Mềm** hợp với đoạn nhẹ, verse, intro: nhẹ nhàng, nhịp đều.
- Intro nên thưa (6–8 beat một nốt) để người chơi bắt nhịp. Đặt nốt Cứng đầu tiên ở chỗ nhạc vào.
- Lúc nhấn giữ cũng nên rơi gần một âm nhạc nào đó. Thử nghe khi Bot chơi: tiếng búa đập phải trùng điểm nhấn của bài.
- Đổi T0 theo màn: **4** cho màn chậm hoặc nhập môn, **3** mặc định, **2** cho màn dồn dập. Riêng T0 = 2 thì không nên dùng vật Cứng.

---

## 9. Lỗi thường gặp

| Hiện tượng | Cách xử lý |
|---|---|
| BPM ra gấp đôi hoặc một nửa | Bấm ÷2 / ×2. Với gameplay, nên chọn BPM trong khoảng 90–150. |
| Metronome trễ hoặc sớm đều cả bài | Chỉnh ±1 / ±10 ms, hoặc 🎯 Căn lại offset |
| Đầu bài khớp, cuối bài lệch | Gõ BPM chính xác hơn (vd 134 thay cho 134.2) |
| Vạch ô nhịp không trùng câu nhạc | Đổi "Phách 1 của ô nhịp" |
| Ít nốt hoặc nhiều nốt quá | Kéo Mật độ, hoặc đổi Độ khó |
| Không mở được file nhạc | Dùng Edge/Chrome bản mới. Định dạng nên dùng: mp3, wav, ogg |

---

## 10. Màn 1 (test): "Như Một Người Rưng"

File: `levels/level_01.json`

| Mục | Giá trị |
|---|---|
| BPM | **134**. Nhịp cố định, lệch trung vị 0 ms. Ứng viên khác: 67 (nửa nhịp) |
| offsetMs | **421**: beat 0 ở giây 0.421 |
| Thời lượng bài | 2:57. Intro nhẹ khoảng 14 giây đầu (beat 0–31), nhạc vào mạnh ở khoảng beat 31 |
| Độ khó | Normal, T0 = 3, mật độ 0.5, seed 1 |
| Chart | **94 nốt** (Mềm 35 · Trung bình 32 · Cứng 27), khoảng 34 nốt/phút |
| Khoảng cách | Nhỏ nhất 3 beat (1.34 s), trung bình khoảng 4 beat |
| Kiểm tra | Không lỗi, không cảnh báo |
| Điểm tối đa | 18 250 |

Còn phải tự kiểm tra bằng tai: phách 1 của ô nhịp. Tool đoán là beat 2 nhưng độ tin cậy thấp.
