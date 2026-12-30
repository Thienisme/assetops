import { useMutation } from '@tanstack/react-query'
import { House, LogOut, type LucideIcon } from 'lucide-react'
import { NavLink, Outlet } from 'react-router'
import { Button } from '@/components/ui/button'
import { ROLE_LABELS, useCurrentUser, type Role } from '@/features/auth/me'
import { ApiError, apiFetch, describeError } from '@/lib/api'

type NavItem = {
  to: string
  label: string
  icon: LucideIcon
  /** Bỏ trống nghĩa là mọi vai trò. Chỉ để ẩn hiện menu; quyền thật do API kiểm tra. */
  roles?: readonly Role[]
}

const NAV_ITEMS: readonly NavItem[] = [{ to: '/', label: 'Trang chủ', icon: House }]

async function logout() {
  try {
    await apiFetch('/auth/logout', { method: 'POST' })
  } catch (error) {
    // Phiên đã hết từ trước thì coi như đã đăng xuất.
    if (!(error instanceof ApiError && error.status === 401)) throw error
  }
}

export function AppLayout() {
  const me = useCurrentUser()
  const mutation = useMutation({
    mutationFn: logout,
    // Tải lại cả trang để xóa hết dữ liệu của người vừa đăng xuất khỏi bộ nhớ.
    onSuccess: () => window.location.assign('/login'),
  })
  const items = NAV_ITEMS.filter(({ roles }) => !roles || roles.includes(me.role))

  return (
    <div className="flex min-h-svh flex-col md:flex-row">
      <header className="flex flex-col gap-3 border-b bg-sidebar p-4 md:sticky md:top-0 md:h-svh md:w-60 md:shrink-0 md:gap-6 md:border-r md:border-b-0">
        <p className="text-lg font-semibold">AssetOps</p>
        <nav aria-label="Menu chính" className="flex flex-wrap gap-1 md:flex-col">
          {items.map(({ to, label, icon: Icon }) => (
            <NavLink
              key={to}
              to={to}
              end={to === '/'}
              className="flex h-10 items-center gap-2 rounded-lg px-3 text-sm font-medium hover:bg-sidebar-accent aria-[current=page]:bg-sidebar-accent"
            >
              <Icon aria-hidden className="size-4" />
              {label}
            </NavLink>
          ))}
        </nav>
        <div className="flex items-center justify-between gap-3 md:mt-auto md:flex-col md:items-stretch">
          <div className="min-w-0 text-sm">
            <p className="truncate font-medium">{me.fullName}</p>
            <p className="truncate text-muted-foreground">
              {ROLE_LABELS[me.role]}
              {me.branch && ` · ${me.branch.name}`}
            </p>
          </div>
          <Button
            variant="outline"
            className="h-10"
            disabled={mutation.isPending || mutation.isSuccess}
            onClick={() => mutation.mutate()}
          >
            <LogOut aria-hidden />
            Đăng xuất
          </Button>
        </div>
        {mutation.error && (
          <p role="alert" className="text-sm text-destructive">
            {describeError(mutation.error)}
          </p>
        )}
      </header>
      <main className="min-w-0 flex-1 p-4 md:p-8">
        <Outlet />
      </main>
    </div>
  )
}
