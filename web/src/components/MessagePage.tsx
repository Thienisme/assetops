import type { ReactNode } from 'react'

export function MessagePage({ title, children }: { title: string; children: ReactNode }) {
  return (
    <main className="flex min-h-svh flex-col items-center justify-center gap-4 bg-muted/40 p-6 text-center">
      <h1 className="text-2xl font-semibold">{title}</h1>
      {children}
    </main>
  )
}
