import { useEffect, useState } from 'react'

const SLOW_AFTER_MS = 3_000

/** Hiện trong lúc chờ API. Chờ lâu thì gần như chắc chắn API đang ngủ, nên báo cho người dùng biết. */
export function WaitingNotice({ children }: { children?: string }) {
  const [slow, setSlow] = useState(false)

  useEffect(() => {
    const timer = window.setTimeout(() => setSlow(true), SLOW_AFTER_MS)
    return () => window.clearTimeout(timer)
  }, [])

  return (
    <p role="status" className={`text-center text-sm ${slow ? 'text-amber-700' : 'text-muted-foreground'}`}>
      {slow ? 'Máy chủ đang khởi động, vui lòng chờ khoảng 1 phút' : children}
    </p>
  )
}
