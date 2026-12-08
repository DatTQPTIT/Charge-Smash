# Charge & Smash — Level Chart Tool (v2)

Tool web xếp level theo nhịp nhạc. Chạy offline, không cần cài đặt, không cần server.

```
Tools/LevelChartTool/
├── index.html        ← double-click để mở bằng Edge / Chrome
├── styles.css
├── js/analysis.js    ← dò nhịp: BPM, điểm bắt đầu nhịp, phách mạnh, năng lượng
├── js/generator.js   ← gợi ý nốt, kiểm tra luật GDD, tự sửa lỗi, xuất JSON
├── js/app.js         ← giao diện: timeline, phát nhạc, chơi thử
├── levels/           ← các file Level JSON đã xuất (level_01.json, ...)
└── HUONG_DAN.md
```

---

## 1. Làm một level trong 5 bước

Thanh ngay dưới thanh công cụ luôn hiện **bạn đang ở bước nào** và **nên bấm gì tiếp theo**. Làm theo nó là đủ.

| Bước | Việc cần làm |
|---|---|
| **1. Mở nhạc** | Kéo thả file nhạc (mp3 / wav / ogg) vào cửa sổ, hoặc bấm **🎵 Mở nhạc**. Sau vài giây tool tự dò BPM, điểm bắt đầu nhịp, và gợi ý sẵn một chart. |
| **2. Kiểm tra nhịp** | Bấm **🔔 Nghe thử nhịp**. Tiếng click phải trùng với trống / bass. Lệch thì chỉnh (xem bảng dưới). Bước này quan trọng nhất, vì cả chart dựa vào nhịp. |
| **3. Tạo nốt** | Chọn **Độ khó**, kéo **Số lượng nốt**, bấm **✨ Gợi ý nốt**. Chưa ưng thì bấm **🎲 Thử biến thể khác**. |
| **4. Chỉnh & chơi thử** | Sửa tay trên timeline. Mục **Kiểm tra chart** báo lỗi; bấm **🔧 Tự sửa lỗi** để tool xử lý. Sang **🎮 Chơi thử** để chơi bằng Space, hoặc bật **Bot** để xem cả chart chạy. |
| **5. Xuất JSON** | Điền **Mã level / Tên / Đường dẫn nhạc** (mục 4 bên trái), bấm **💾 Xuất JSON**. |

**Click lệch khỏi nhạc thì làm gì?**

| Hiện tượng | Cách xử lý |
|---|---|
| Click **nhanh gấp đôi** nhạc | **÷2 BPM** |
| Click **chậm gấp đôi** nhạc | **×2 BPM** |
| Click đều nhưng hơi sớm / hơi muộn | **±1 / ±10 ms**. Nhấn lúc nhạc đang phát cũng được |
| Đầu bài khớp, cuối bài càng lệch | BPM sai nhẹ. Gõ BPM chính xác hơn vào ô **Tốc độ (BPM)** (vd 134 thay cho 134.2); tool tự căn lại điểm bắt đầu |
| Không đoán được BPM | Vừa nghe nhạc vừa gõ phím **T** theo nhịp khoảng 8 lần |
| Vạch đậm (ô nhịp) không trùng chỗ nhạc "vào câu" | Mở **Tuỳ chọn nghe** → đổi **Phách 1 của ô nhịp rơi vào beat** |

> Tool tự lưu bản nháp trong trình duyệt. Mở lại tool sẽ khôi phục chart, nhưng cần mở lại file nhạc.
> Muốn sửa một level đã xuất: **📂 Mở JSON** (hoặc kéo thả file .json), rồi mở file nhạc. BPM và điểm bắt đầu nhịp trong JSON được giữ nguyên.

---

## 2. Thao tác trên timeline

| Thao tác | Kết quả |
|---|---|
| Click vào hàng **Cứng / Trung bình / Mềm** | Thêm nốt loại đó, dính vào lưới "Hít lưới" |
| Kéo nốt | Dời nốt |
| Click một nốt | Chọn nốt; **thanh sửa nhanh** phía trên timeline hiện nút đổi loại, dời ◀ ▶ và xoá |
| Chuột phải / **Delete** | Xoá nốt |
| **1 / 2 / 3** | Đổi nốt đang chọn thành Mềm / Trung bình / Cứng |
| **← / →** | Dời nốt đang chọn một nấc "Hít lưới" |
| **Space** | Phát / dừng |
| Lăn chuột / **Ctrl + lăn** | Cuộn / zoom |
| Click thước hoặc sóng âm | Tua tới đó |
| Click thanh tổng quan phía trên | Nhảy tới đoạn đó |
| **Ctrl+Z / Ctrl+Y** | Hoàn tác / làm lại |
| **M** | Bật / tắt tiếng click |
| **Home** | Về đầu bài |
| **F1** | Mở hướng dẫn nhanh |

**Âm báo nốt:** khi phát ở chế độ Soạn, mỗi nốt kêu một tiếng tại `hitBeat` (trầm = Cứng, cao = Mềm). Nghe để biết nốt có rơi vào điểm nhấn của nhạc không.

**Tốc độ phát 0.75× / 0.5×** (trong *Tuỳ chọn nghe*): dùng để soạn đoạn khó.

---

## 3. Quy ước thời gian (giống GDD)

| Khái niệm | Ý nghĩa |
|---|---|
| `bpm` | Tempo bài nhạc. 1 beat = 60 / bpm giây. |
| `offsetMs` | (ô **Điểm bắt đầu nhịp**) Thời điểm (ms) trong file nhạc của **beat 0**. Mọi `hitBeat` tính từ mốc này. |
| `hitBeat` | Beat mà vật nằm dưới búa, cũng là lúc **thả** để đập. Có thể lẻ (12.5 = nửa phách). |
| `spawnBeat` | `hitBeat − T0` (ô **Thời gian bay**): lúc vật xuất hiện. Phải ≥ 0. |
| Bắt đầu giữ | `hitBeat − T1`. T1: Mềm 0.8 · Trung bình 1.4 · Cứng 2.0 beat. |

Thời điểm trong file nhạc của một nốt = `offsetMs/1000 + hitBeat × 60/bpm` (giây).

Trên timeline, mỗi nốt vẽ đủ **2 giai đoạn của gameplay thật** (trái → phải):

1. **Charge Circle** (đường vàng nét đứt): từ lúc vật xuất hiện (`hitBeat − T0`, vòng nhỏ ○) đến lúc **vòng vàng co chạm vòng 0** (`hitBeat − T1`, vòng đôi ◎). Đó là **lúc nên bấm giữ**. Thời gian này là `T2 = T0 − T1`.
2. **Charge Bar** (thanh màu): từ lúc bấm giữ đến `hitBeat`. Phần đậm đầu thanh là dưới ngưỡng tối thiểu (0.7 × T1, thả ở đó = Weak). **Ô xanh** quanh ◆ là cửa sổ thả ±0.1 s; **vạch đỏ** sau ◆ là giới hạn quá tải (giữ quá `T1 + 0.35 s`).

Chọn một nốt sẽ hiện thêm vạch đứt "vật xuất hiện".

> Trong game, **chỉ lúc thả mới bị chấm điểm**: thả trong ±0.1 s quanh lúc vật chạm búa, và độ dài giữ so với T1 quyết định Weak / Hit / Perfect. Vòng Charge Circle chỉ là tín hiệu báo trước lúc bấm; nếu bấm đúng lúc vòng chạm vòng 0 (±0.1 s) thì có hiệu ứng sóng vàng báo "bấm chuẩn".

---

## 4. Tool gợi ý nốt như thế nào

1. **Dò nhịp:** tính độ thay đổi phổ (spectral flux) theo thời gian; **tiếng bass / kick được tính nặng hơn** để hi-hat ở nửa phách không đánh lừa tool. Sau đó tìm tempo bằng autocorrelation, chọn quãng tám hợp lý trong khoảng 80–175 BPM, rồi dò tinh BPM (bước 0.05) và điểm bắt đầu nhịp (bước 1 ms) bằng cách đo độ khớp của lưới beat với cả bài. Ưu tiên BPM tròn (nguyên hoặc .5) nếu khớp tương đương.
   "Nhịp đều" cho biết lưới beat cố định có khớp suốt bài không. Nếu lệch trung vị lớn hơn 12 ms, bài có thể không giữ tempo cố định (thu live, ritardando). Tool chỉ hỗ trợ **một BPM cho cả bài**.
2. **Điểm cho từng vị trí trên lưới:** dựa vào độ nhấn, bass/kick, vị trí trong ô nhịp (phách 1 > phách 3 > phách khác > nửa phách) và năng lượng của đoạn nhạc.
3. **Chọn nốt bằng quy hoạch động:** lấy tập vị trí có tổng điểm cao nhất, với điều kiện khoảng cách giữa hai nốt không nhỏ hơn mức tối thiểu. Mức này **co lại ở đoạn sôi động, giãn ra ở đoạn nhẹ**.
4. **Gán loại vật:** nốt nhấn mạnh có khoảng trống dài phía trước thành **Cứng**; nốt nhẹ thành **Mềm**. Tool tự hạ loại nếu không đủ chỗ giữ nạp, và tránh hơn 3 nốt cùng loại liên tiếp.

Mặc định theo độ khó (chỉnh ở `PRESETS` trong `js/generator.js`; mô tả hiện ngay dưới ô chọn Độ khó):

| Độ khó | Khoảng cách nốt (beat) | Nghỉ tối thiểu | Chia nhỏ phách | Tỉ lệ Mềm/TB/Cứng |
|---|---|---|---|---|
| Easy | 4 – 8 | 1.0 | 1 beat | 55 / 35 / 10 % |
| Normal | 2 – 6 | 0.5 | 1 beat | 40 / 35 / 25 % |
| Hard | 1.5 – 4 | 0.5 | ½ beat | 35 / 35 / 30 % |
| Expert | 1.25 – 3 | 0.25 | ½ beat | 30 / 35 / 35 % |

**Nghỉ tối thiểu** (trước đây gọi là "Đệm") là số beat tối thiểu giữa lúc **thả** nốt trước và lúc **bắt đầu giữ** nốt sau.

---

## 5. Kiểm tra chart & Tự sửa lỗi

| Mức | Luật |
|---|---|
| ⛔ Lỗi | `spawnBeat < 0`: vật phải xuất hiện trước khi nhạc bắt đầu. |
| ⛔ Lỗi | Lúc bấm giữ chuẩn của nốt sau (`hitBeat[k+1] − T1[k+1]`) nằm trước lúc thả nốt trước (`hitBeat[k]`): nút còn đang giữ cho vật trước nên **không thể Perfect** (chỉ có 1 nút). |
| ⛔ Lỗi | Hai nốt trùng `hitBeat`, hoặc nốt nằm sau khi bài nhạc kết thúc. |
| ⚠️ Cảnh báo | Khoảng giữa lúc thả và lúc giữ tiếp nhỏ hơn **Nghỉ tối thiểu** (và tối thiểu bằng dung sai ±0.1 s, vì người chơi có thể thả vật trước trễ tới +0.1 s). |
| ⚠️ Cảnh báo | `T0 − T1 < 0.5 beat`: Charge Circle gần như không kịp báo hiệu (vd T0 = 2 với vật Cứng). |
| ℹ️ Thông tin | Độ dài 1 beat (ms) và dung sai Perfect ±0.1 s tính ra bao nhiêu beat. |

Bấm vào một dòng lỗi để nhảy tới nốt đó.

**🔧 Tự sửa lỗi** làm theo thứ tự, thay đổi càng ít càng tốt:
1. Xoá nốt có `spawnBeat < 0` hoặc nằm sau khi bài kết thúc.
2. Xoá nốt trùng vị trí.
3. Nốt nào không kịp giữ sau nốt trước thì **hạ loại** (Cứng → Trung bình → Mềm); nếu Mềm cũng không kịp thì xoá.
4. Với cảnh báo "Nghỉ tối thiểu": chỉ hạ loại khi có ích, không xoá nốt.

Tool nói rõ đã sửa những gì, và **Ctrl+Z** hoàn tác được.

> Luật khoảng cách ở đây chặt hơn GDD. GDD chỉ ghi `hitBeat[k+1] >= hitBeat[k]`, điều kiện chart nào cũng thoả.

---

## 6. Chế độ Chơi thử: giống luật Unity

Mô phỏng logic của `ChargeSmash3DGame.cs`:

- Khung chơi thử vẽ lại **HUD thật của Unity**: Charge Circle góc dưới trái (vòng T2 cố định, vòng 0 cố định, vòng vàng co từ T2 → 0 tính từ lúc vật xuất hiện, rồi nằm ở vòng 0 cho tới khi vật được xử lý), Charge Bar bên phải (dài T0 beat, đầy tuyến tính theo thời gian giữ, vạch cam = ngưỡng tối thiểu, ô xanh PERFECT = T1 ± 0.1 s, vạch đỏ = giới hạn quá tải), dải kết quả MISS/WEAK/HIT/PERFECT/OVERCHARGE, tim, điểm, combo, tụ điện 4 đèn LED.
- Vòng và thanh luôn hiển thị cho **vật chưa xử lý kế tiếp** (giống `FirstUnresolved()` trong Unity), kể cả khi đang giữ.
- Mỗi lần nhấn gán vào **vật chưa xử lý kế tiếp**.
- **Overcharge:** giữ quá `T1 + 0.35 s` → mất 1 tim, khoá input 1.2 beat.
- **Miss:** thả lệch `hitBeat` quá ±0.1 s, hoặc để vật trôi quá `hitBeat + 1`.
- **Weak:** giữ < 0.7 × T1. **Perfect:** |giữ − T1| ≤ 0.1 s. **Hit:** còn lại.
- Điểm: `100 × min(1 + combo × 0.1, 2)`; Hit được 60 %.

**Bù trễ âm thanh (ms)** (trong *Tuỳ chọn nghe*): nếu luôn bị "thả muộn", hãy tăng giá trị này (tai nghe Bluetooth thường cần 100–250 ms).

---

## 7. Đưa level vào Unity

1. Copy file nhạc vào project, ví dụ `Assets/Resources/Audio/Tracks/level_01.mp3`, rồi đặt **Đường dẫn nhạc trong Unity** = `Audio/Tracks/level_01` (đường dẫn `Resources.Load`, không có đuôi file). Ô này tự đổi theo **Mã level** cho đến khi bạn sửa tay.
2. Copy file JSON, ví dụ vào `Assets/Resources/Levels/level_01.json`.
3. Khối `"editor"` trong JSON chỉ để tool mở lại; `JsonUtility` của Unity bỏ qua nó.
4. **Offset:** mỗi bộ giải mã MP3 (trình duyệt, Unity, FMOD) có thể lệch nhau vài ms đến khoảng 25 ms ở đầu file. Nếu chơi trong Unity thấy cả bài lệch đều, chỉnh `offsetMs`. Dùng **WAV** hoặc **OGG** sẽ ít lệch hơn MP3.

> `ChargeSmash3DGame.cs` hiện **chưa đọc** Level JSON: nó vẫn sinh vật cứ 4 beat một cái và không phát nhạc. Cần thêm một bộ đọc chart (LevelLoader) để dùng file này trong game.

---

## 8. Mẹo làm level hay

- **Nốt Cứng (giữ 2 beat)** hợp ở chỗ nhạc "dồn" về một cú nhấn lớn: đầu điệp khúc, sau đoạn break.
- **Mềm** hợp với đoạn nhẹ, verse, intro.
- Intro nên thưa (6–8 beat một nốt) để người chơi bắt nhịp.
- Thử bật **Bot** và nghe: tiếng búa đập phải trùng điểm nhấn của bài.
- **Thời gian bay (T0):** 4 cho màn chậm / nhập môn, 3 mặc định, 2 cho màn dồn dập. T0 = 2 thì không nên dùng vật Cứng.

---

## 9. Lỗi thường gặp

| Hiện tượng | Cách xử lý |
|---|---|
| BPM ra gấp đôi / một nửa | **÷2 / ×2 BPM**, hoặc chọn một BPM khác ở "BPM khác có thể đúng". Với gameplay nên chọn khoảng 90–150. |
| Tiếng click trễ / sớm đều cả bài | **±1 / ±10 ms**, hoặc **🎯 Tự căn lại điểm bắt đầu** |
| Quá ít / quá nhiều nốt | Kéo **Số lượng nốt**, hoặc đổi Độ khó rồi **✨ Gợi ý nốt** |
| Không mở được file nhạc | Dùng Edge/Chrome bản mới. Định dạng: mp3, wav, ogg |
| Đang bấm lỡ "Gợi ý nốt" mất chart | **Ctrl+Z** |

---

## 10. Có gì mới ở v2

**Dễ dùng hơn**
- Thanh 5 bước + dòng gợi ý "việc tiếp theo"; mục đang cần làm được tô sáng.
- Nút **🔔 Nghe thử nhịp** (bật click và phát từ đoạn nhạc đầu tiên).
- Nút **🔧 Tự sửa lỗi** cho mọi lỗi kiểm tra chart; thông báo cho biết đã sửa gì.
- **Kéo thả** file nhạc / JSON vào cửa sổ.
- **Thanh sửa nhanh nốt** (đổi loại, dời, xoá) — không còn bắt buộc nhớ phím tắt.
- Nhãn đổi sang tiếng Việt dễ hiểu (Offset → *Điểm bắt đầu nhịp*, Snap → *Hít lưới*, Đệm → *Nghỉ tối thiểu*, T0 → *Thời gian bay*, Seed → *Mã ngẫu nhiên*…), có chú thích khi rê chuột. Phần ít dùng (thông số vật lý, tuỳ chọn nghe, tuỳ chỉnh thêm) được gập lại.
- Thông báo trong trang thay cho hộp thoại hệ thống `alert` / `confirm`; bảng phím tắt (F1).
- `audioTrack` tự theo `levelId`; `tau` tự = R × C.

**Dò nhịp chính xác hơn** (thử trên 28 bản nhạc tổng hợp, BPM 90–170, 4 kiểu nhạc nền)
- Tool cũ dò đúng BPM 18/28 bài (còn lại nhầm nửa / gấp đôi) và lệch điểm bắt đầu nhịp khoảng 34 ms. Bản này đúng BPM 28/28, điểm bắt đầu nhịp lệch tối đa 12 ms (trung bình khoảng 2 ms).
- Sửa: căn khung phân tích theo tâm cửa sổ; tính nặng bass/kick; chọn quãng tám 80–175 BPM; dò tinh BPM theo độ khớp lưới cả bài.

**Nhẹ hơn:** không đọc lại màu CSS mỗi khung hình; khung game chỉ vẽ lại khi có chuyển động; bỏ một lần tính tempo thừa mỗi khi đổi BPM.

**Tương thích:** định dạng Level JSON không đổi; file cũ (như `levels/level_01.json`) mở bình thường.

---

## 11. Màn 1 (test): "Như Một Người Rưng"

File: `levels/level_01.json`

| Mục | Giá trị |
|---|---|
| BPM | **134**. Nhịp cố định. Ứng viên khác: 67 (nửa nhịp) |
| offsetMs | **421**: beat 0 ở giây 0.421 |
| Thời lượng bài | 2:57. Intro nhẹ khoảng 14 giây đầu, nhạc vào mạnh ở khoảng beat 31 |
| Độ khó | Normal, T0 = 3, mật độ 0.5, seed 1 |
| Chart | **94 nốt** (Mềm 35 · Trung bình 32 · Cứng 27), khoảng 34 nốt/phút |
| Kiểm tra | Không lỗi, không cảnh báo |
| Điểm tối đa | 18 250 |

Còn phải tự kiểm tra bằng tai: phách 1 của ô nhịp. Tool đoán là beat 2 nhưng độ tin cậy thấp.
