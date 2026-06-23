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
