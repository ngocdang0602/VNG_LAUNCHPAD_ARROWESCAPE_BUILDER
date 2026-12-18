# Arrow Escape!

Một trò chơi casual puzzle được lấy cảm hứng từ **Maze Out!**: nhấn vào mũi tên để đưa nó ra khỏi khung, nhưng phải đi đúng thứ tự.

| | Link |
|---|---|
| **Tải APK (Android)** | https://github.com/ngocdang0602/VNG_LAUNCHPAD_ARROWESCAPE_BUILDER/releases/tag/v1.0 |
| **Video gameplay** | https://drive.google.com/file/d/1TrQiu-VqGyfjbyrJgAx44Y2DyNbBc_DZ/view?usp=sharing |
| **Source code** | https://github.com/ngocdang0602/VNG_LAUNCHPAD_ARROWESCAPE_BUILDER |
| **Nhật ký dùng AI** | [`AI_Log.docx`](AI_Log.docx) |

---

## Trả lời câu hỏi

### 1. Bạn chọn game nào, và vì sao?

Em chọn **Maze Out!**. Với khối lượng thời gian rất gấp rút cùng với yêu cầu là build một game có điều khiển mượt mà, em đã quyết định lựa chọn tựa game này vì core loop đơn giản, cơ chế không phức tạp nên có thể dành nhiều thời gian hơn để polish những khía cạnh khác.

Ngoài ra, dạng game arrow-tap này cũng rất dễ để tùy biến về mặt layout, concept và hình ảnh, giúp em dễ dàng có thể sử dụng những asset của riêng mình để thiết kế sao cho đẹp mắt hơn.

### 2. Bạn làm được gì, chưa làm được gì?

**Đã làm được:** một core loop rõ ràng, gameplay theo đúng bản gốc, hệ thống xây dựng màn chơi, kiểm thử màn chơi, feedback về mặt hình ảnh cho người chơi, polish cảm giác chơi,...

**Chưa làm được:** Main Menu, thiết kế background cho màn chơi, kiểm thử chuyên sâu với nhiều thiết bị hơn.

### 3. Màn 5 khó hơn màn 1 ở chỗ nào? Bạn tăng độ khó bằng cách nào?

| | Màn 1 | Màn 5 |
|---|---|---|
| Kích thước lưới | 3×3 | 8×8 |
| Số mũi tên | 3 | 14 |
| Mũi tên đi được ngay từ đầu | 3 (tất cả) | chỉ 2 |
| Số lớp phụ thuộc (thứ tự bắt buộc) | 1 | 8 |
| Màu mũi tên | nhiều màu | cùng một màu |
| Hướng dẫn | có tay chỉ | không |

**Khó hơn ở đâu:** Màn 1 mũi tên nào cũng đi được ngay, kèm hướng dẫn tay chỉ, nên người chơi hiểu luật trong vài giây. Màn 5 lúc đầu chỉ có 2 mũi tên đi được, các mũi tên đều cùng màu, và phải giải theo đúng thứ tự qua 8 lớp phụ thuộc: mũi tên này phải đi trước thì mũi tên kia mới có đường. Chạm sai là mất máu, nên người chơi phải quan sát trước khi chạm.

**Cách tăng độ khó:** em dùng generator để tạo màn, dùng solver để đo số lớp phụ thuộc và số mũi tên đi được lúc đầu, tùy chỉnh việc cả màn có dùng chung màu hay không, rồi chỉnh tay trong Level Editor sao cho độ khó tăng dần qua 5 màn (số lớp 1 → 2 → 4 → 4 → 8).

### 4. Nếu có thêm 1 tuần, bạn làm gì trước tiên?

Em sẽ làm theo thứ tự:

1. **Cho người thật chơi thử và chỉnh độ khó.** Em sẽ xem người chơi hay chạm sai ở đâu và mất bao lâu mỗi màn, rồi chỉnh lại. Cảm giác chơi quan trọng hơn thêm tính năng mới.
2. **Thêm nhiều màn hơn (khoảng 20–30 màn).** Generator và solver đã có, nên chủ yếu là tạo màn rồi sắp xếp.
3. **Nút Gợi ý (Hint) và Hoàn tác (Undo).** Hint dùng lại solver có sẵn để chỉ ra mũi tên nhấn được tiếp theo, giúp người chơi bị kẹt không bỏ game.
4. **Main Menu.** Làm hoàn thiện một Menu theo phong cách thiết kế riêng.

---

## Cách chơi

- **Nhấn vào mũi tên:** mũi tên sẽ di chuyển ra khỏi khung theo hướng của nó.
- **Bị chắn đường:** mũi tên bị bật lại, chuyển sang màu đỏ và bạn mất 1 máu.
- **Thắng:** dọn sạch tất cả mũi tên. **Thua:** mất 3 máu hoặc hết thời gian (3 phút).
- **Combo:** dọn các mũi tên thật nhanh liên tiếp.

## Chức năng

- **5 levels**, lưu thành file JSON (`Assets/Resources/Levels/Level_XX.json`). Thêm màn mới không cần sửa code.
- **Solver (điểm cộng):** kiểm tra level có thể giải được hay không.
- **Level Editor** (cửa sổ trong Unity): vẽ mũi tên trực tiếp, kiểm tra khả năng giải ngay khi sửa, có bộ sinh level tự động.
- **Cảm giác chơi:** hệ thống combo, confetti ăn mừng, hiệu ứng cho panel, hiệu ứng chuyển cảnh drone giữa các level, hiệu ứng bị trừ máu (rung điện thoại), tutorial nhỏ ở màn 1, hiệu ứng âm thanh, nhạc nền.
- **Android:** 60+ FPS, UI dùng được cho nhiều loại màn hình điện thoại.

## Format data của level

```json
{
  "width": 6, "height": 6,
  "arrows": [
    { "dir": "Right", "cells": [0,0] },
    { "dir": "Up",    "cells": [3,1, 3,0] }
  ]
}
```

- `cells`: danh sách tọa độ x,y liên tiếp, **ô đầu tiên là đầu mũi tên**.
- `arrowColor` (không bắt buộc): một màu cho cả màn, ví dụ `"#479FFF"`.

## Cách mở project

- Unity **6000.3.12f1** (Unity 6.3), URP, Input System mới
- Mở `Assets/Scenes/Loading.unity` → Play
- Level Editor: **Tools → Arrow Escape → Level Editor**
- Phím tắt khi test trong Editor: **R** = chơi lại, **N** = màn sau, **P** = màn trước

## Sử dụng AI

Em dùng **Claude (Claude Code)** để hỗ trợ viết code và **Gemini** để tạo concept art. Chi tiết từng việc AI làm và phần em phải sửa nằm trong [`AI_Log.docx`](AI_Log.docx).

## Credits

- **Hiệu ứng âm thanh:**
  - Kenney – "Impact Sounds", "Interface Sounds", "UI Audio" (CC0) – https://kenney.nl
  - "GUI Sound Effects" by Lokif (CC0) – https://opengameart.org/content/gui-sound-effects
- **Nhạc nền:** "calm bgm" by syncopika (CC-BY 3.0) – https://opengameart.org/content/calm-bgm
- **Smoke sprites:** Kenney "Smoke Particles" (CC0) – https://kenney.nl
- **Fonts** (SIL Open Font License, từ Google Fonts): Chakra Petch, Titillium Web, Teko, Share Tech Mono, Russo One, Rajdhani
- **Concept art, splash, nút và khung UI:** tạo bằng Google Gemini, sau đó em chỉnh sửa lại
