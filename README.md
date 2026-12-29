# 📚 EduSubmit — Hệ thống Nộp bài & Chấm tự động Phân tán

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet) ![MySQL](https://img.shields.io/badge/MySQL-8.0-4479A1?style=flat-square&logo=mysql&logoColor=white) ![RabbitMQ](https://img.shields.io/badge/RabbitMQ-3.x-FF6600?style=flat-square&logo=rabbitmq&logoColor=white) ![SignalR](https://img.shields.io/badge/SignalR-Realtime-0078D4?style=flat-square)

**EduSubmit** là hệ thống nộp bài tập và chấm điểm tự động thời gian thực được xây dựng theo kiến trúc **Hệ thống phân tán / Hướng sự kiện (Event-Driven Architecture)** cho học phần **Phát triển ứng dụng phân tán**.

Hệ thống tách biệt rõ ràng luồng tiếp nhận bài nộp (REST API), xử lý tác vụ chấm điểm bất đồng bộ (RabbitMQ + Worker nền có đảm bảo tính Idempotency) và đẩy kết quả thời gian thực về trình duyệt (SignalR WebSocket Hub).

---

## ✨ Tính năng nổi bật

* **Nộp bài bất đồng bộ (Async Pipeline):** API tiếp nhận bài nộp, lưu CSDL ở trạng thái `Submitted`, đẩy sự kiện vào hàng đợi RabbitMQ và phản hồi ngay cho sinh viên mà không phải chờ chấm xong.
* **Chấm điểm nền & Idempotency:** `GradingWorker` lắng nghe hàng đợi `grading.requested`, kiểm tra trùng lặp (idempotency check) trước khi chấm, cập nhật điểm + nhận xét vào MySQL.
* **Thông báo Realtime:** `NotificationService` tiêu thụ sự kiện chấm xong và đẩy trực tiếp đến đúng nhóm sinh viên (`JoinStudentGroup`) qua SignalR Hub.
* **Giao diện EduSubmit Studio v3.0:**
  * Thiết kế chuẩn Enterprise SaaS (Sidebar kiến trúc, Topbar breadcrumb, Split-Pane Workspace).
  * 4 thẻ KPI thời gian thực (Tổng bài nộp, Đang chờ chấm, Đã hoàn tất, Điểm trung bình).
  * Trình soạn thảo code nền tối (`JetBrains Mono`) đếm số dòng và ký tự trực tiếp.
  * Bộ lọc trạng thái (`Tất cả` / `Đang chấm` / `Đã chấm`), thẻ bài nộp đổi màu viền & huy hiệu điểm theo mức điểm (`/10`).
  * Cơ chế **Auto-Poll 3s dự phòng** tự động kích hoạt khi còn bài đang chấm và SignalR tạm gián đoạn.

---

## 🏗️ Kiến trúc hệ thống

```text
[Trình duyệt / Studio v3.0]
        │
        ├── (1) HTTP REST API (POST /assignments/{id}/submissions)
        ▼
[Server (.NET 10 - Port 5000)] ──► Lưu MySQL (Status: Submitted)
        │
        ├── (2) Publish: grading.requested
        ▼
[RabbitMQ Broker (Port 5672)]
        │
        ├── (3) Consume
        ▼
[Worker / GradingWorker] ──► Kiểm tra Idempotency & Chấm điểm ──► Cập nhật MySQL (Status: Graded)
        │
        ├── (4) Publish: grading.completed
        ▼
[NotificationService (Port 5002)] ──► SignalR Hub (/hubs/notifications)
        │
        └── (5) Push Event: SubmissionGraded ──► [Trình duyệt tự cập nhật điểm]
```

---

## 🛠️ Công nghệ sử dụng

| Thành phần | Công nghệ / Thư viện | Vai trò |
| :--- | :--- | :--- |
| **Backend API** | .NET 10 Minimal API, EF Core (Pomelo MySQL) | Cung cấp REST API & phục vụ giao diện tĩnh `wwwroot` |
| **Background Worker** | .NET Worker Service, RabbitMQ.Client | Xử lý chấm bài bất đồng bộ, đảm bảo idempotency |
| **Realtime Service** | ASP.NET Core SignalR | Quản lý WebSocket Hub & đẩy thông báo theo `StudentId` |
| **Message Broker** | RabbitMQ (`3-management`) | Hàng đợi tin nhắn tách rời Producer / Consumer |
| **Database** | MySQL 8.0 | Lưu trữ `Students`, `Assignments`, `Submissions` |
| **Frontend** | HTML5, CSS3 (Custom Design System), Vanilla JS | Giao diện Studio v3.0 + SignalR JS Client |

---

## 📂 Cấu trúc thư mục

```text
EduSubmit/
├── database/
│   └── init.sql                  # Script khởi tạo schema & dữ liệu mẫu MySQL
├── Shared/                       # DTOs, Contracts và các model sự kiện dùng chung
├── Server/                       # Web API (Port 5000) & Giao diện Frontend
│   ├── wwwroot/
│   │   ├── index.html            # Giao diện EduSubmit Studio v3.0
│   │   ├── css/style.css         # Hệ thống giao diện & responsive layout
│   │   └── js/app.js             # Logic gọi API, SignalR & auto-poll fallback
│   └── appsettings.Example.json  # Cấu hình mẫu (không chứa mật khẩu thật)
├── Worker/                       # GradingWorker xử lý hàng đợi RabbitMQ
├── NotificationService/          # SignalR Hub (Port 5002)
├── .gitignore                    # Loại trừ bin/, obj/, appsettings.json
└── README.md
```

---

## 🚀 Hướng dẫn cài đặt & chạy dự án

### 1. Khởi động hạ tầng (RabbitMQ & MySQL) bằng Docker

Mở PowerShell và chạy 2 container:

```powershell
# Khởi động RabbitMQ (AMQP: 5672, Management UI: 15672)
docker run -d --name rabbitmq -p 5672:5672 -p 15672:15672 rabbitmq:3-management

# Khởi động MySQL 8.0 (Port: 3306)
docker run -d `
  --name edusubmit-mysql `
  -e MYSQL_ROOT_PASSWORD=123456 `
  -e MYSQL_DATABASE=edusubmit_db `
  -p 3306:3306 `
  mysql:8.0
```

### 2. Nạp CSDL và dữ liệu mẫu

Đợi khoảng 15–20 giây để MySQL khởi động xong, sau đó tại thư mục gốc `EduSubmit` chạy:

```powershell
Get-Content database\init.sql | docker exec -i edusubmit-mysql mysql -u root -p123456
```

Kiểm tra các bảng đã tạo:

```powershell
docker exec -i edusubmit-mysql mysql -u root -p123456 -e "USE edusubmit_db; SHOW TABLES;"
```

### 3. Cấu hình chuỗi kết nối

Tạo file `appsettings.json` trong `Server/`, `Worker/`, và `NotificationService/` (dựa theo `appsettings.Example.json`):

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=localhost;Port=3306;Database=edusubmit_db;User=root;Password=123456;"
  },
  "RabbitMQ": {
    "HostName": "localhost",
    "Port": 5672
  }
}
```

### 4. Chạy cả 3 service (.NET 10)

Mở **3 cửa sổ terminal riêng biệt** tại thư mục gốc dự án:

```powershell
# Terminal 1: Backend API & Frontend (http://localhost:5000)
dotnet run --project Server

# Terminal 2: Background Grading Worker
dotnet run --project Worker

# Terminal 3: SignalR Notification Service (http://localhost:5002)
dotnet run --project NotificationService
```

Sau đó mở trình duyệt và truy cập: **`http://localhost:5000`**

* Quản lý RabbitMQ UI: **`http://localhost:15672`** (tài khoản mặc định: `guest` / `guest`)

---

## 🔌 Danh sách API chính

| Phương thức | Endpoint | Mô tả |
| :--- | :--- | :--- |
| `GET` | `/assignments` | Lấy danh sách toàn bộ bài tập |
| `GET` | `/students/{studentId}/submissions` | Lấy lịch sử bài nộp & điểm của sinh viên |
| `POST` | `/assignments/{assignmentId}/submissions` | Nộp bài mới và đẩy yêu cầu chấm vào RabbitMQ |
| `GET` | `/submissions/{id}` | Xem chi tiết và trạng thái chấm của một bài nộp theo ID |
| `WS` | `/hubs/notifications` (Port `5002`) | SignalR Hub nhận sự kiện `SubmissionGraded` |

---

## 🔒 Lưu ý bảo mật Git

* Thư mục build (`**/bin/`, `**/obj/`) và file cấu hình nhạy cảm (`**/appsettings.json`) đã được khai báo trong `.gitignore` để không đẩy mật khẩu CSDL lên repository.
* Luôn tạo file `appsettings.Example.json` với thông tin giả định để chia sẻ cấu trúc cấu hình.

---

## 👨‍💻 Tác giả

* **Đinh Tiến Mạnh** — Sinh viên Công nghệ Thông tin, Trường Đại học Công nghệ Thông tin và Truyền thông (ICTU)
* Học phần: **Phát triển ứng dụng phân tán**