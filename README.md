# AssetOps

Hệ thống quản lý thiết bị, bảo trì và kiểm định cho chuỗi phòng khám. Thiết kế: [docs/DESIGN.md](docs/DESIGN.md).

## Cần có

.NET SDK 10, Node.js 22.13 trở lên, Docker.

## Chạy local

Lần đầu:

```bash
cp .env.example .env    # rồi đổi POSTGRES_PASSWORD
npm --prefix web install
```

Mỗi phần chạy ở một terminal, từ thư mục gốc:

```bash
docker compose up             # PostgreSQL, cổng 5433
dotnet watch --project api    # API, http://localhost:5080
npm --prefix web run dev      # Web, http://localhost:5173
```

Web gọi API qua `/api`; Vite chuyển tiếp sang cổng 5080 và bỏ tiền tố này. Đặt `VITE_API_BASE_URL` nếu API ở địa chỉ khác.

## Kiểm tra

```bash
dotnet test
npm --prefix web run lint
npm --prefix web run build
```
