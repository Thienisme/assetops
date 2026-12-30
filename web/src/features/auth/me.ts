import { queryOptions, useQuery } from '@tanstack/react-query'
import { z } from 'zod'
import { ApiError, ServerUnavailableError, apiJson } from '@/lib/api'

const roleSchema = z.enum(['Admin', 'Manager', 'Technician', 'Employee'])

export const meSchema = z.object({
  id: z.string(),
  userName: z.string(),
  fullName: z.string(),
  role: roleSchema,
  branch: z.object({ id: z.string(), code: z.string(), name: z.string() }).nullable(),
})

export type Role = z.infer<typeof roleSchema>
export type Me = z.infer<typeof meSchema>

export const ROLE_LABELS: Record<Role, string> = {
  Admin: 'Quản trị viên',
  Manager: 'Quản lý cơ sở',
  Technician: 'Kỹ thuật viên',
  Employee: 'Nhân viên',
}

// API miễn phí trên Render ngủ khi không có request và cần khoảng 1 phút để thức dậy.
const REQUEST_TIMEOUT_MS = 10_000
const RETRY_DELAY_MS = 5_000
const GIVE_UP_AFTER_MS = 120_000

/** Trả null khi chưa đăng nhập hoặc phiên đã hết. */
async function fetchMe(signal: AbortSignal): Promise<Me | null> {
  const giveUpAt = Date.now() + GIVE_UP_AFTER_MS
  for (;;) {
    try {
      return await apiJson('/me', meSchema, {
        signal: AbortSignal.any([signal, AbortSignal.timeout(REQUEST_TIMEOUT_MS)]),
      })
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) return null
      const canRetry = error instanceof ServerUnavailableError && Date.now() < giveUpAt
      if (signal.aborted || !canRetry) throw error
    }
    await new Promise((resolve) => setTimeout(resolve, RETRY_DELAY_MS))
  }
}

export const meQuery = queryOptions({
  queryKey: ['me'],
  queryFn: ({ signal }) => fetchMe(signal),
  // Quay lại tab sau thời gian này thì hỏi lại API, để biết phiên đã hết hoặc vai trò đã đổi.
  staleTime: 60_000,
  // Giới hạn chờ tính theo thời gian, không theo số lần, nên fetchMe tự thử lại.
  retry: false,
})

/** Chỉ dùng bên trong RequireAuth. */
export function useCurrentUser(): Me {
  const { data } = useQuery(meQuery)
  if (!data) throw new Error('useCurrentUser phải nằm trong RequireAuth')
  return data
}
