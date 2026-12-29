# AssetOps

Hệ thống quản lý thiết bị, bảo trì và kiểm định cho chuỗi phòng khám. Thiết kế: [docs/DESIGN.md](docs/DESIGN.md).

## Cần có

.NET SDK 10, Node.js theo phiên bản trong `.node-version`, Docker.

## Chạy local

Lần đầu:

```bash
cp .env.example .env    # rồi đổi POSTGRES_PASSWORD
npm --prefix web install
dotnet tool restore     # dotnet-ef, dùng cho migration
```

Lưu connection string vào user-secrets, thay `<mật khẩu>` bằng `POSTGRES_PASSWORD` trong `.env`:

```bash
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5433;Database=assetops;Username=assetops;Password=<mật khẩu>" --project api
```

Tạo bảng, và chạy lại mỗi khi có migration mới. API không tự chạy migration khi khởi động:

```bash
docker compose up -d --wait
dotnet ef database update --project api
```

Mỗi phần chạy ở một terminal, từ thư mục gốc:

```bash
docker compose up             # PostgreSQL, cổng 5433
dotnet watch --project api    # API, http://localhost:5080
npm --prefix web run dev      # Web, http://localhost:5173
```

Web gọi API qua `/api`; Vite chuyển tiếp sang cổng 5080 và bỏ tiền tố này. Đặt `VITE_API_BASE_URL` nếu API ở địa chỉ khác.

## Kiểm tra

`dotnet test` cần Docker đang chạy, vì test tự tạo một PostgreSQL riêng.

```bash
dotnet test
npm --prefix web run lint
VITE_API_BASE_URL=http://localhost:10000 npm --prefix web run build
```

Chạy thử image API giống bản deploy:

```bash
docker build -f api/Dockerfile -t assetops-api .
docker run --rm -p 10000:10000 -e PORT=10000 -e Cors__AllowedOrigins__0=http://localhost:4173 assetops-api
npm --prefix web run preview    # ở terminal khác, http://localhost:4173
```

## Biến môi trường khi deploy

| Biến | Nơi đặt | Ý nghĩa |
| --- | --- | --- |
| `PORT` | API | Cổng API lắng nghe, Render tự đặt. Mặc định 8080 |
| `Cors__AllowedOrigins__0` | API | Địa chỉ web được phép gọi API, không có dấu `/` ở cuối. Bắt buộc, thiếu thì API không khởi động |
| `VITE_API_BASE_URL` | Web, lúc build | Địa chỉ đầy đủ của API, không có dấu `/` ở cuối. Đổi giá trị thì phải build lại |
