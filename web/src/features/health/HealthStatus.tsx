import { useEffect, useState } from 'react'
import { apiFetch } from '../../lib/api'

type Status = 'checking' | 'up' | 'down'

const LABELS: Record<Status, string> = {
  checking: 'Đang kiểm tra API…',
  up: 'API đang hoạt động',
  down: 'Không kết nối được API',
}

const COLORS: Record<Status, string> = {
  checking: 'text-slate-600',
  up: 'text-green-700',
  down: 'text-red-700',
}

export function HealthStatus() {
  const [status, setStatus] = useState<Status>('checking')
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const controller = new AbortController()

    apiFetch('/health', { signal: controller.signal })
      // Phải xem response.ok: khi API tắt, proxy vẫn trả về một response lỗi 5xx.
      .then((response) => setStatus(response.ok ? 'up' : 'down'))
      .catch(() => {
        if (!controller.signal.aborted) setStatus('down')
      })

    return () => controller.abort()
  }, [attempt])

  function retry() {
    setStatus('checking')
    setAttempt((current) => current + 1)
  }

  return (
    <div className="flex flex-col items-center gap-4">
      <p role="status" className={`text-lg font-medium ${COLORS[status]}`}>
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
