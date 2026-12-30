import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { Navigate, useLocation } from 'react-router'
import { z } from 'zod'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader } from '@/components/ui/card'
import { Field, FieldError, FieldGroup, FieldLabel } from '@/components/ui/field'
import { Input } from '@/components/ui/input'
import { WaitingNotice } from '@/components/WaitingNotice'
import { apiJson, describeError } from '@/lib/api'
import { meQuery, meSchema } from './me'

const loginSchema = z.object({
  userName: z.string().trim().min(1, 'Nhập tên đăng nhập'),
  password: z.string().min(1, 'Nhập mật khẩu'),
})

type LoginInput = z.infer<typeof loginSchema>

// "//abc.com" là địa chỉ của trang khác, không phải đường dẫn trong app.
const returnStateSchema = z.object({ from: z.string().regex(/^\/(?!\/)/) })

function login(input: LoginInput) {
  return apiJson('/auth/login', meSchema, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
  })
}

export function LoginPage() {
  const queryClient = useQueryClient()
  const location = useLocation()
  const { data: me } = useQuery(meQuery)
  const form = useForm<LoginInput>({
    resolver: zodResolver(loginSchema),
    defaultValues: { userName: '', password: '' },
  })
  const mutation = useMutation({
    mutationFn: login,
    onSuccess: async (user) => {
      // Một lần hỏi /me gửi từ trước khi đăng nhập có thể về sau và ghi đè thành "chưa đăng nhập".
      await queryClient.cancelQueries(meQuery)
      queryClient.setQueryData(meQuery.queryKey, user)
    },
  })

  if (me) {
    return <Navigate to={returnStateSchema.safeParse(location.state).data?.from ?? '/'} replace />
  }

  const { errors } = form.formState

  return (
    <main className="flex min-h-svh items-center justify-center bg-muted/40 p-4">
      <Card className="w-full max-w-sm">
        <CardHeader>
          <h1 className="text-xl font-semibold">Đăng nhập AssetOps</h1>
          <CardDescription>Quản lý thiết bị, bảo trì và kiểm định</CardDescription>
        </CardHeader>
        <CardContent>
          <form noValidate onSubmit={form.handleSubmit((input) => mutation.mutate(input))}>
            <FieldGroup>
              {mutation.error && (
                <Alert variant="destructive">
                  <AlertDescription>{describeError(mutation.error)}</AlertDescription>
                </Alert>
              )}
              <Field data-invalid={!!errors.userName}>
                <FieldLabel htmlFor="userName">Tên đăng nhập</FieldLabel>
                <Input
                  id="userName"
                  className="h-10"
                  autoComplete="username"
                  autoCapitalize="none"
                  spellCheck={false}
                  aria-invalid={!!errors.userName}
                  aria-describedby="userName-error"
                  {...form.register('userName')}
                />
                <FieldError id="userName-error" errors={[errors.userName]} />
              </Field>
              <Field data-invalid={!!errors.password}>
                <FieldLabel htmlFor="password">Mật khẩu</FieldLabel>
                <Input
                  id="password"
                  type="password"
                  className="h-10"
                  autoComplete="current-password"
                  aria-invalid={!!errors.password}
                  aria-describedby="password-error"
                  {...form.register('password')}
                />
                <FieldError id="password-error" errors={[errors.password]} />
              </Field>
              <Button type="submit" className="h-10 w-full" disabled={mutation.isPending}>
                {mutation.isPending ? 'Đang đăng nhập…' : 'Đăng nhập'}
              </Button>
              {mutation.isPending && <WaitingNotice />}
            </FieldGroup>
          </form>
        </CardContent>
      </Card>
    </main>
  )
}
