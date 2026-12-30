import { Link } from 'react-router'

export function NotFoundPage() {
  return (
    <div className="flex flex-col gap-3">
      <h1 className="text-2xl font-semibold">Không tìm thấy trang</h1>
      <p className="text-muted-foreground">Địa chỉ này không tồn tại hoặc đã bị đổi.</p>
      <Link to="/" className="w-fit font-medium underline underline-offset-4">
        Về trang chủ
      </Link>
    </div>
  )
}
