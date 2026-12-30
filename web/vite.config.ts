import { fileURLToPath } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'

// Static site trả index.html với mã 200 cho mọi đường dẫn lạ, nên bản build gọi nhầm "/api"
// sẽ nhận trang web thay vì API. Chặn ngay lúc build.
function assertApiBaseUrl(value: string | undefined) {
  if (!value || !/^https?:\/\/\S*[^/\s]$/.test(value)) {
    throw new Error(
      `VITE_API_BASE_URL phải là địa chỉ đầy đủ, không có dấu / ở cuối, ví dụ https://api.example.com. Giá trị hiện tại: "${value ?? ''}"`,
    )
  }
}

export default defineConfig(({ command, mode }) => {
  if (command === 'build') {
    assertApiBaseUrl(loadEnv(mode, process.cwd()).VITE_API_BASE_URL)
  }

  return {
    plugins: [react(), tailwindcss()],
    resolve: {
      alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
    },
    server: {
      port: 5173,
      strictPort: true,
      proxy: {
        // Regex để chỉ bắt đúng /api; khóa '/api' thường bắt cả /apiabc.
        '^/api(/|$)': {
          target: 'http://localhost:5080',
          rewrite: (path) => path.replace(/^\/api(?=\/|$)/, ''),
        },
      },
    },
  }
})
