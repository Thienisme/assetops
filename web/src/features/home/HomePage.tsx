import { ROLE_LABELS, useCurrentUser } from '@/features/auth/me'

export function HomePage() {
  const me = useCurrentUser()

  return (
    <div className="flex flex-col gap-6">
      <h1 className="text-2xl font-semibold">Xin chào, {me.fullName}</h1>
      <dl className="grid max-w-md grid-cols-[auto_1fr] gap-x-6 gap-y-3 text-sm">
        <dt className="text-muted-foreground">Tên đăng nhập</dt>
        <dd>{me.userName}</dd>
        <dt className="text-muted-foreground">Vai trò</dt>
        <dd>{ROLE_LABELS[me.role]}</dd>
        <dt className="text-muted-foreground">Cơ sở</dt>
        <dd>{me.branch?.name ?? 'Tất cả cơ sở'}</dd>
      </dl>
    </div>
  )
}
