# Hướng dẫn tìm kiếm trong dự án

Khi đọc, tìm kiếm hoặc phân tích mã nguồn, Codex phải ưu tiên phạm vi sau:

- `Assets/`
- `Packages/`
- `ProjectSettings/`

Hạn chế truy cập và tìm kiếm trong các thư mục dưới đây để tránh đọc dữ liệu sinh tự động, dữ liệu tạm thời hoặc làm tốn token không cần thiết:

- `Library/`
- `Temp/`
- `Logs/`
- `Obj/`
- `Build/`
- `Builds/`
- `UserSettings/`

Chỉ truy cập các thư mục bị hạn chế khi yêu cầu của người dùng trực tiếp liên quan đến chúng, hoặc khi không thể chẩn đoán hay hoàn thành tác vụ bằng các thư mục ưu tiên. Khi tìm kiếm toàn dự án, phải loại trừ các thư mục bị hạn chế theo mặc định.

# Quy ước chuyển động với DOTween

- Với các tác vụ di chuyển object theo thời gian, ưu tiên dùng DOTween thay cho coroutine hoặc tự nội suy trong `Update`.
- Mỗi tween phải được giữ reference rõ ràng; kill tween đang chạy trước khi tạo hoặc start tween thay thế để tránh tween chồng nhau.
- Kill tween trong `OnDisable`/`OnDestroy` (tùy vòng đời component), và xử lý `OnComplete` sao cho callback của tween cũ không làm thay đổi state của tween mới.
- Chỉ giữ cách cập nhật trực tiếp theo frame cho chuyển động/tracking liên tục mà việc tạo lại tween mỗi frame sẽ gây tween churn; cần nêu rõ lý do khi áp dụng ngoại lệ.
