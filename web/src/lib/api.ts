import { z } from 'zod'

// Nơi duy nhất biết địa chỉ API. Local dùng "/api" để đi qua proxy của Vite.
const API_BASE_URL: string = import.meta.env.VITE_API_BASE_URL || '/api'

const problemSchema = z.object({
  detail: z.string().optional(),
  code: z.string().optional(),
})

/** API có trả lời, nhưng báo lỗi. */
export class ApiError extends Error {
  readonly status: number
  readonly code: string | undefined
  readonly detail: string | undefined

  constructor(status: number, problem: z.infer<typeof problemSchema>) {
    super(`API trả lỗi ${status} ${problem.code ?? ''}`.trim())
    this.name = 'ApiError'
    this.status = status
    this.code = problem.code
    this.detail = problem.detail
  }
}

/** Không nhận được câu trả lời nào từ API: mất mạng, hết giờ, bị CORS chặn, hoặc máy chủ chưa dậy. */
export class ServerUnavailableError extends Error {
  constructor(cause?: unknown) {
    super('Không nhận được trả lời từ API', { cause })
    this.name = 'ServerUnavailableError'
  }
}

export async function apiFetch(path: string, init?: RequestInit) {
  let response: Response
  try {
    // Web và API khác origin, nên trình duyệt chỉ gửi và nhận cookie khi có "include".
    response = await fetch(`${API_BASE_URL}${path}`, { credentials: 'include', ...init })
  } catch (error) {
    throw new ServerUnavailableError(error)
  }

  if (response.ok) return response
  // Các mã này do proxy của Render trả khi API chưa chạy, không phải do API.
  if ([502, 503, 504].includes(response.status)) throw new ServerUnavailableError()

  const problem = problemSchema.safeParse(await response.json().catch(() => null))
  throw new ApiError(response.status, problem.data ?? {})
}

export async function apiJson<T>(path: string, schema: z.ZodType<T>, init?: RequestInit) {
  const response = await apiFetch(path, init)
  let body: unknown
  try {
    body = await response.json()
  } catch (error) {
    // Trang chờ hoặc index.html cũng có thể trả mã 200 mà không phải JSON của API.
    throw new ServerUnavailableError(error)
  }
  return schema.parse(body)
}

export function describeError(error: unknown) {
  if (error instanceof ServerUnavailableError) {
    return 'Không kết nối được máy chủ. Hãy kiểm tra mạng rồi thử lại.'
  }
  if (error instanceof ApiError && error.detail) return error.detail
  return 'Máy chủ đang gặp lỗi. Vui lòng thử lại sau.'
}
