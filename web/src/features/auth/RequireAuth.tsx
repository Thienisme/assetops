import { useQuery } from '@tanstack/react-query'
import { Navigate, Outlet, useLocation } from 'react-router'
import { meQuery } from './me'

/** Chỉ để hiện đúng trang. Quyền thật do API kiểm tra. */
export function RequireAuth() {
  const { data: me } = useQuery(meQuery)
  const { pathname, search, hash } = useLocation()

  if (!me) return <Navigate to="/login" replace state={{ from: pathname + search + hash }} />
  return <Outlet />
}
