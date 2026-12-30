import { useQuery } from '@tanstack/react-query'
import { Outlet } from 'react-router'
import { MessagePage } from '@/components/MessagePage'
import { Button } from '@/components/ui/button'
import { WaitingNotice } from '@/components/WaitingNotice'
import { describeError } from '@/lib/api'
import { meQuery } from './me'

/** Chờ tới khi biết chắc đã đăng nhập hay chưa, để không nháy trang đăng nhập rồi mới vào trong. */
export function AuthGate() {
  const { data, error, refetch } = useQuery(meQuery)
  if (data !== undefined) return <Outlet />

  return (
    <MessagePage title="AssetOps">
      {error ? (
        <>
          <p role="alert" className="text-destructive">
            {describeError(error)}
          </p>
          <Button size="lg" onClick={() => void refetch()}>
            Thử lại
          </Button>
        </>
      ) : (
        <WaitingNotice>Đang tải…</WaitingNotice>
      )}
    </MessagePage>
  )
}
