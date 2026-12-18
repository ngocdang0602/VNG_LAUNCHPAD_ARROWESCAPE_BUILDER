**Tải APK:** <https://github.com/ngocdang0602/VNG_LAUNCHPAD_ARROWESCAPE_BUILDER/releases/tag/v1.0>
**Source code:** https://github.com/ngocdang0602/VNG_LAUNCHPAD_ARROWESCAPE_BUILDER
**Video:** <https://drive.google.com/file/d/1TrQiu-VqGyfjbyrJgAx44Y2DyNbBc_DZ/view?usp=sharing>     


# Arrow Escape!: Một trò chơi casual puzzle được lấy cảm hứng từ Maze Out!


## Trả lời câu hỏi 

1. Về lí do chọn Maze Out!: Với khối lượng thời gian rất gấp rút cùng với yêu cầu là build một game có điều khiển mượt mà. Em đã quyết định lựa chọn tựa game này vì core loop đơn giản, cơ chế không phức tạp nên có thể dành nhiều thời gian hơn để Polish những khía cạnh khác. Ngoài ra, dạng game arrow-tap này cũng rất dễ để tùy biến về mặt layout, concept và hình ảnh, giúp em dễ dàng có thể sử dụng những asset của riêng mình để thiết kế sao cho đẹp mắt hơn.
2. Với bản build hiện tại, em đã có thể tạo dựng được một core loop rõ ràng, gameplay theo đúng bản gốc, hệ thống xây dựng màn chơi, kiểm thử màn chơi, feedback về mặt hình ảnh cho người chơi, polish cảm giác chơi,...
Em vẫn chưa làm được một số công đoạn như: Một Main Menu, thiết kế background cho màn chơi, kiểm thử chuyên sâu với nhiều thiết bị hơn.
3. Màn 5 hiện tại khó hơn màn 1 ở một số điểm như sau:
- Màn 1 (lưới 3×3, 3 mũi tên) mũi tên nào cũng đi được ngay, kèm hướng dẫn tay chỉ, nên người chơi hiểu luật trong vài giây. Màn 5 (lưới 8×8, 14 mũi tên) lúc đầu chỉ có 2 mũi tên đi được, các mũi tên đều cùng màu, và phải giải theo đúng thứ tự qua 8 lớp phụ thuộc: mũi tên này phải đi trước thì mũi tên kia mới có đường. Chạm sai là mất máu, nên người chơi phải quan sát trước khi chạm.
- Cách tăng độ khó: em dùng generator để tạo màn, dùng solver để đo số lớp phụ thuộc và số mũi tên đi được lúc đầu, tùy chỉnh nếu cả màn có dùng chung màu hay không, rồi chỉnh tay trong Level Editor sao cho độ khó tăng dần qua 5 màn (số lớp 1 → 2 → 4 → 4 → 8). 
4. Nếu có thêm 1 tuần, em sẽ làm theo thứ tự:
- Cho người thật chơi thử và chỉnh độ khó. Em sẽ xem người chơi hay chạm sai ở đâu và mất bao lâu mỗi màn, rồi chỉnh lại. Cảm giác chơi quan trọng hơn thêm tính năng mới.
- Thêm nhiều màn hơn (khoảng 20–30 màn). Generator và solver đã có, nên chủ yếu là tạo màn rồi sắp xếp.
- Nút Gợi ý (Hint) và Hoàn tác (Undo). Hint dùng lại solver có sẵn để chỉ ra mũi tên nhấn được tiếp theo, giúp người chơi bị kẹt không bỏ game.
- Main Menu. Làm hoàn thiện một Menu theo phong cách thiết kế riêng.


## Hướng dẫn cách chơi
- Nhấn vào mũi tên: Mũi tên sẽ di chuyển ra khỏi khung theo hướng của nó.
- Nếu một mũi tên khác chắn đường, nó sẽ bị bật lại, chuyển sang màu đỏ và bạn sẽ mất 1 máu.
- Dọn sạch tất cả mũi tên để thắng. Nếu mất 3 máu hoặc hết thời gian thì sẽ thua.
- Dọn các mũi tên nhanh để có combo.


## Chức năng
- **5 levels**, lưu thành file JSON (`Assets/Resources/Levels/Level_XX.json`)
- **Solver (bonus):** kiểm tra level có thể giải được hay không.
- **Level editor** (Unity editor): vẽ mũi tên thẳng trong Unity, có bộ kiểm tra khả năng giải, bộ sản sinh level tự động.
- Cảm giác chơi: hệ thống combo, hệ thống confetti ăn mừng, hiệu ứng cho panel, hiệu ứng chuyển cảnh drone giữa các level, hiệu ứng bị trừ máu, tutorial nhỏ ở màn 1, hiệu ứng âm thanh, nhạc nền.
- Android: 60+ FPS, UI có thể dùng cho đa dạng loại điện thoại.
## Format data của Level:
```json
{
  "width": 6, "height": 6,
  "arrows": [
    { "dir": "Right", "cells": [0,0] },
    { "dir": "Up",    "cells": [3,1, 3,0] }
  ]
}
```
## Cách mở project
- Unity **6000.3.12f1** (Unity 6.3), URP, Input System mới
- Mở `Assets/Scenes/Loading.unity` → Play
- Level Editor: Tools → Arrow Escape → Level Editor
- Phím tắt khi test trong Editor: R = chơi lại, N = màn sau, P = màn trước


## Sử dụng AI
Em dùng Claude (Claude Code) để hỗ trợ viết code và Gemini để tạo concept art. Chi tiết từng việc AI làm và phần em phải sửa nằm trong `AI_Log.docx`.


## Credits
- Hiệu ứng âm thanh:
 - Kenney – "Impact Sounds", "Interface Sounds", "UI Audio" (CC0) – https://kenney.nl
 - "GUI Sound Effects" by Lokif (CC0) – https://opengameart.org/content/gui-sound-effects
- Music: "calm bgm" by syncopika (CC-BY 3.0) – https://opengameart.org/content/calm-bgm
- Smoke sprites: Kenney "Smoke Particles" (CC0) – https://kenney.nl
- Fonts (SIL Open Font License, từ Google Fonts): Chakra Petch, Titillium Web, Teko, Share Tech Mono, Russo One, Rajdhani
- Concept art, splash, nút và khung UI: tạo bằng Google Gemini, sau đó em chỉnh sửa lại