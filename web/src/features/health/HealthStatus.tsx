import { useEffect, useState } from 'react'
import { apiFetch } from '../../lib/api'

type Status = 'checking' | 'waking' | 'up' | 'down'

const LABELS: Record<Status, string> = {
  checking: 'Đang kiểm tra API…',
  waking: 'Máy chủ đang khởi động, vui lòng chờ khoảng 1 phút',
  up: 'API đang hoạt động',
  down: 'Không kết nối được API',
}

const COLORS: Record<Status, string> = {
  checking: 'text-slate-600',
  waking: 'text-amber-700',
  up: 'text-green-700',
  down: 'text-red-700',
}

// API miễn phí trên Render ngủ khi không có request và cần khoảng 1 phút để thức dậy.
const SLOW_AFTER_MS = 3_000
const REQUEST_TIMEOUT_MS = 10_000
const RETRY_DELAY_MS = 5_000
const GIVE_UP_AFTER_MS = 120_000

async function isHealthy(signal: AbortSignal) {
  try {
    const response = await apiFetch('/health', {
      signal: AbortSignal.any([signal, AbortSignal.timeout(REQUEST_TIMEOUT_MS)]),
    })
    // Trang chờ hoặc index.html cũng có thể trả mã 200, nên phải xem cả nội dung.
    return response.ok && (await response.text()) === 'Healthy'
  } catch {
    // fetch báo lỗi khi mất mạng, hết giờ hoặc bị CORS chặn: đều là chưa dùng được API.
    return false
  }
}

export function HealthStatus() {
  const [status, setStatus] = useState<Status>('checking')
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    let retryTimer: number | undefined
    const slowTimer = window.setTimeout(() => setStatus('waking'), SLOW_AFTER_MS)
    const giveUpTimer = window.setTimeout(() => finish('down'), GIVE_UP_AFTER_MS)

    function stop() {
      controller.abort()
      window.clearTimeout(slowTimer)
      window.clearTimeout(giveUpTimer)
      window.clearTimeout(retryTimer)
    }

    function finish(result: 'up' | 'down') {
      stop()
      setStatus(result)
    }

    async function check() {
      const healthy = await isHealthy(controller.signal)
      if (controller.signal.aborted) return
      if (healthy) {
        finish('up')
        return
      }
      setStatus('waking')
      retryTimer = window.setTimeout(check, RETRY_DELAY_MS)
    }

    void check()
    return stop
  }, [attempt])

  function retry() {
    setStatus('checking')
    setAttempt((current) => current + 1)
  }

  return (
    <div className="flex flex-col items-center gap-4">
      <p role="status" className={`text-center text-lg font-medium ${COLORS[status]}`}>
        {LABELS[status]}
      </p>
      {status === 'down' && (
        <button
          type="button"
          onClick={retry}
          className="rounded-md bg-slate-900 px-4 py-2 text-white hover:bg-slate-700"
        >
          Thử lại
        </button>
      )}
    </div>
  )
}
