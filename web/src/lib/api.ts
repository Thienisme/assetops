// Nơi duy nhất biết địa chỉ API. Local dùng "/api" để đi qua proxy của Vite.
const API_BASE_URL: string = import.meta.env.VITE_API_BASE_URL || '/api'

export function apiFetch(path: string, init?: RequestInit) {
  return fetch(`${API_BASE_URL}${path}`, init)
}
