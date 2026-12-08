# UniAssets — Hệ thống Quản lý Tài sản & Cơ sở vật chất Trường Đại học

Ứng dụng quản lý vòng đời tài sản, cơ cấu đơn vị/phòng học, bàn giao luân chuyển, sửa chữa, kiểm kê, thanh lý và báo cáo dành cho trường đại học.

## Tải về và chạy local để xem dự án

Mỗi người có thể clone repository và chạy trên máy Windows của mình, không cần hosting, Azure hoặc tên miền. Cần cài **.NET SDK 10.0.403**, **Node.js 24 từ phiên bản 24.15 trở lên** (kèm npm 11), và **SQL Server Express LocalDB**. LocalDB thường có trong bộ cài Visual Studio với thành phần SQL Server Data Tools/LocalDB.

```powershell
git clone https://github.com/huynq123123-code/Website-quan-ly-co-so-vat-chat.git
cd Website-quan-ly-co-so-vat-chat
powershell -ExecutionPolicy Bypass -File .\scripts\start-local.ps1 -Demo
```

Hoặc mở **`start-local.cmd`** trong thư mục gốc dự án. Script khôi phục thư viện, build backend, tạo database demo **`UniAssets_Local`**, khởi động API và giao diện. Lần đầu cần Internet để tải thư viện; sau đó dữ liệu được đọc và lưu trực tiếp trong SQL Server trên máy người chạy.

Mở **http://127.0.0.1:4200/**. Tài khoản demo mới:

| Vai trò | Email |
|---|---|
| Quản trị viên | `admin.demo@uniassets.local` |
| Trưởng Phòng Thiết bị | `quanly.demo@uniassets.local` |
| Nhân viên kiểm kê | `kiemke.demo@uniassets.local` |
| Kỹ thuật viên | `kythuat.demo@uniassets.local` |
| Cán bộ bộ môn | `bomon.demo@uniassets.local` |
| Giảng viên | `giangvien.demo@uniassets.local` |

Mật khẩu chung của **database demo mới**: `UniAssets@2026`. Đây không phải mật khẩu tài khoản đang dùng trong database riêng của tác giả. Chạy lại script không nạp đè dữ liệu khi database đã có tài khoản hoặc thiết bị.

Nếu đã có database, chọn tên cụ thể, ví dụ:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\start-local.ps1 -DatabaseName UniAssets_Run_20261206
```

Script có tham số `-DotnetPath` và `-NodePath` nếu runtime không nằm trong PATH. Log nằm ở `.local/local-run/`. Các tiến trình chỉ chạy khi máy được bật; địa chỉ `127.0.0.1` thuộc riêng từng máy. Để nhà tuyển dụng xem dự án, chia sẻ link GitHub kèm hướng dẫn này.

## Luồng nghiệp vụ hiện tại

- **Phòng Thiết bị** quản lý hồ sơ thiết bị toàn trường. Đơn vị sử dụng, phòng đặt thiết bị và đầu mối quản lý được lưu riêng.
- Phòng Thiết bị tiếp nhận và cấp phát trực tiếp đến đơn vị/phòng sử dụng. Vị trí chỉ thay đổi khi bên nhận xác nhận; người lập phiếu không tự xác nhận nhận.
- Kiểm kê theo một hoặc nhiều phòng: lập kế hoạch → phân công → duyệt kế hoạch → ghi nhận thực tế → xử lý chênh lệch → gửi kết quả → duyệt độc lập → chốt.
- Danh sách theo sổ được giữ làm mốc đối chiếu. Người ghi nhận không tự duyệt hoặc chốt kết quả của mình.
- Đơn vị sử dụng báo hỏng; Phòng Thiết bị tiếp nhận và phân công kỹ thuật viên. Hồ sơ sửa chữa và thanh lý lưu lịch sử xử lý.

Các vai trò gồm Quản trị viên, Trưởng Phòng Thiết bị (`manager`), Cán bộ Phòng Thiết bị (`equipment_officer`), Trưởng khoa, Cán bộ bộ môn, Nhân viên kiểm kê, Giảng viên và Kỹ thuật viên. Danh mục quyền nằm tại `src/UniAssets.Infrastructure/Authorization/role-catalog.json`.

## Chạy với database hiện có

Repository chứa mã nguồn và EF Core migrations. Database đang sử dụng, bản sao lưu, tài khoản đăng nhập thực tế và khóa xác thực không được đưa lên Git.

Cần .NET SDK theo `global.json` (10.0.403 hoặc feature band tương thích), Node.js 24.15–24.x, npm 11 và SQL Server. Cấu hình Development mặc định kết nối LocalDB, database `UniAssets_Run_20261206`. Có thể đổi bằng biến môi trường trong PowerShell:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__Main = 'Server=(localdb)\MSSQLLocalDB;Database=TEN_DATABASE;Integrated Security=true;TrustServerCertificate=true'
dotnet restore UniAssets.sln
dotnet run --project src/UniAssets.Api -- --migrate
dotnet run --project src/UniAssets.Api -- --urls http://127.0.0.1:5180
```

Mở terminal thứ hai:

```powershell
cd web
npm ci
npm start
```

Truy cập `http://127.0.0.1:4200`. Lệnh `--migrate` áp dụng schema và cập nhật danh mục vai trò hệ thống, không nạp dữ liệu mẫu. Với database mới, tạo quản trị viên đầu tiên bằng `--init-admin` và các tham số Bootstrap ở phần dưới; sau đó tạo tài khoản và nhập thiết bị qua ứng dụng.

Kiểm tra biên dịch và giao diện:

```powershell
dotnet build UniAssets.sln --no-restore
cd web
npm test
npm run build
```

Các phần dưới mô tả thêm cấu trúc dự án và cách khởi tạo database demo riêng.

## Công nghệ sử dụng

- **Backend:** .NET 10 (ASP.NET Core RESTful API, Clean Architecture, EF Core)
- **Frontend:** Angular 22 (Standalone Components, SCSS)
- **Cơ sở dữ liệu & Cache:** SQL Server (LocalDB / SQL Server Express / Developer) + Redis *(tùy chọn, tự động đọc trực tiếp SQL Server khi tắt cache)*
- **Xác thực & Phân quyền:** OAuth2 / OpenID Connect (Authorization Code + PKCE với OpenIddict) + JWT Bearer, phân quyền đa cấp theo `Vai trò + Đơn vị + Phạm vi (All / Self / Subtree)`

## Cấu trúc mã nguồn

```text
├── src/
│   ├── UniAssets.Domain/                 # Thực thể nghiệp vụ và quy tắc phân quyền cốt lõi
│   ├── UniAssets.Application/            # Hợp đồng dịch vụ (Interfaces) và DTO
│   ├── UniAssets.Infrastructure/         # EF Core DbContext, xử lý nghiệp vụ, khóa giao dịch & Redis cache
│   ├── UniAssets.SqlServer.Migrations/   # EF Core Migrations cho SQL Server
│   └── UniAssets.Api/                    # REST Controllers, OIDC Server và bộ khởi tạo dữ liệu mẫu
├── web/                                  # Ứng dụng giao diện Angular 22
└── UniAssets.sln                         # Visual Studio / .NET Solution
```

## Yêu cầu môi trường

- **.NET 10 SDK** (`>= 10.0`)
- **Node.js** (`>= 24.15`) & **npm** (`>= 11`)
- **SQL Server** (SQL Server Express LocalDB `(localdb)\MSSQLLocalDB` có sẵn khi cài Visual Studio/SQL Server Express, hoặc SQL Server riêng)

## Hướng dẫn cài đặt và chạy dự án

### 1. Cấu hình chuỗi kết nối (nếu không dùng LocalDB mặc định)

Mặc định môi trường Development kết nối tới `(localdb)\MSSQLLocalDB` trong file `src/UniAssets.Api/appsettings.Development.json`:

```json
{
  "ConnectionStrings": {
    "Main": "Server=(localdb)\\MSSQLLocalDB;Database=UniAssets;Integrated Security=true;TrustServerCertificate=true"
  }
}
```

Nếu bạn dùng SQL Server Express (ví dụ `localhost\SQLEXPRESS`) hoặc tài khoản `sa`, hãy chỉnh lại `ConnectionStrings:Main` tương ứng trước khi chạy bước 2.

### 2. Khởi tạo Database và nạp dữ liệu mẫu

Mở terminal tại thư mục gốc dự án, khôi phục thư viện và chạy lệnh khởi tạo kèm gói dữ liệu mẫu (**4.468 tài sản, 25 đơn vị, 6 tòa nhà, 78 phòng, 4.396 phiếu bàn giao, 132 phiếu sửa chữa, 24 đợt kiểm kê**):

```bash
dotnet restore UniAssets.sln
dotnet run --project src/UniAssets.Api -- --seed-demo
```

> **Lưu ý:** Nếu chỉ muốn tạo cấu trúc bảng trống và tự tạo một tài khoản Quản trị viên đầu tiên (không nạp dữ liệu mẫu), dùng lệnh:
> ```bash
> dotnet run --project src/UniAssets.Api -- --init-admin --Bootstrap:Email="admin@uniassets.local" --Bootstrap:Password="MatKhauManh@123"
> ```

### 3. Chạy Backend API

```bash
dotnet run --project src/UniAssets.Api
```

API và máy chủ xác thực OIDC sẽ lắng nghe tại `http://127.0.0.1:5180`.

### 4. Chạy Frontend Angular

Mở một terminal mới tại thư mục `web/`:

```bash
cd web
npm install
npm start
```

Mở trình duyệt truy cập: **http://127.0.0.1:4200/**

## Tài khoản Demo (khi nạp bằng `--seed-demo`)

Tất cả tài khoản mẫu dùng chung mật khẩu mặc định: **`UniAssets@2026`**

| Vai trò | Email đăng nhập | Phạm vi phân quyền |
|---|---|---|
| Quản trị hệ thống | `admin.demo@uniassets.local` | Toàn trường (`All`) |
| Trưởng Phòng Thiết bị | `quanly.demo@uniassets.local` | Toàn trường (`All`) |
| Trưởng khoa | `truongkhoa.demo@uniassets.local` | Khoa CNTT & các bộ môn trực thuộc (`Subtree`) |
| Cán bộ bộ môn | `bomon.demo@uniassets.local` | Bộ môn Hệ thống thông tin (`Subtree`) |
| Nhân viên kiểm kê | `kiemke.demo@uniassets.local` | Toàn trường (`All`); chỉ ghi nhận đợt được phân công |
| Kỹ thuật viên | `kythuat.demo@uniassets.local` | Các khoa chuyên môn & Phòng CNTT |
| Giảng viên | `giangvien.demo@uniassets.local` | Bộ môn Hệ thống thông tin (`Self`) |

## Tùy chọn bật Redis Cache

Ứng dụng mặc định tắt Redis ở môi trường phát triển (`Redis:Enabled = false`) để chạy ngay không cần cài thêm dịch vụ ngoài. Khi cần bật Redis cache cho truy vấn đọc/báo cáo, cấu hình biến môi trường hoặc `appsettings.Development.json`:

```json
{
  "Redis": {
    "Enabled": true,
    "Connection": "127.0.0.1:6379"
  }
}
```
