import { Button } from '@/components/ui/button'
import { MessagePage } from '@/components/MessagePage'

export function RouteErrorPage() {
  return (
    <MessagePage title="Trang gặp lỗi">
      <p className="text-muted-foreground">Có lỗi ngoài dự kiến. Hãy tải lại trang.</p>
      <Button size="lg" onClick={() => window.location.reload()}>
        Tải lại trang
      </Button>
    </MessagePage>
  )
}
