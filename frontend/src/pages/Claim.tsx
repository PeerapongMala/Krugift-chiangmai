import { useQueryClient } from '@tanstack/react-query'
import type { FormEvent } from 'react'
import { Navigate, useNavigate } from 'react-router'
import { AuthCard } from '@/components/AuthCard'
import { Field } from '@/components/Field'
import { FormError } from '@/components/FormError'
import { Button, buttonVariants } from '@/components/ui/button'
import { api } from '@/lib/api'
import { homeOf, useMe } from '@/lib/auth'
import { qk, routes } from '@/lib/keys'
import { useSubmit } from '@/lib/useSubmit'
import { validate } from '@/lib/validate'

/**
 * เชื่อมบัญชี Google กับนักเรียนครั้งแรก — รหัสนักเรียนอย่างเดียว พิมพ์ซ้ำ 2 ช่องกันพิมพ์ผิดไปตรงกับคนอื่น
 * ไม่ใช้ห้อง/เลขที่ เพราะเลขที่เปลี่ยนได้กลางปี (พ.ย. 2569)
 */
export default function Claim() {
  const { data: me, isPending } = useMe()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { busy, error, run, check } = useSubmit()

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = new FormData(e.currentTarget)
    const studentCode = String(form.get('studentCode') ?? '').trim()
    const confirmCode = String(form.get('confirmCode') ?? '').trim()
    if (!check(validate.studentCode(studentCode) ?? (studentCode !== confirmCode ? 'รหัสนักเรียนทั้ง 2 ช่องไม่ตรงกัน' : null))) return

    const ok = await run(async () => {
      await api('/auth/claim', { method: 'POST', json: { studentCode } })
      await queryClient.invalidateQueries({ queryKey: qk.me })
    })
    if (ok) navigate(routes.student, { replace: true })
  }

  if (isPending) return null
  if (!me) return <Navigate to={routes.login} replace />
  if (me.role !== 'pending') return <Navigate to={homeOf(me.role)} replace />

  return (
    <AuthCard
      title="ยืนยันตัวตนครั้งแรก"
      description={<>เชื่อมบัญชี <b>{me.name}</b> กับข้อมูลนักเรียน โดยกรอกรหัสนักเรียน</>}
    >
      <form onSubmit={onSubmit} className="grid gap-4">
        <Field label="รหัสนักเรียน" name="studentCode" inputMode="numeric" autoComplete="off" required />
        <Field label="ยืนยันรหัสนักเรียนอีกครั้ง" name="confirmCode" inputMode="numeric" autoComplete="off" required />

        {/* อยู่ก่อนปุ่ม อ่านก่อนกด · เชื่อมแล้วแก้เองไม่ได้ ผู้ดูแล (ครู) ต้องยกเลิกให้ · ข้อความกลาง ๆ แบบแอปทั่วไป ไม่พูดกับเด็กหรือแทนครู */}
        <div className="grid gap-1 rounded-lg bg-muted px-3 py-2 text-sm">
          <p className="font-medium">หมายเหตุ</p>
          <ul className="grid list-disc gap-1 pl-5 text-muted-foreground">
            <li>เชื่อมบัญชีได้เพียงครั้งเดียว ครั้งถัดไปเข้าสู่ระบบด้วยบัญชีนี้ได้ทันที</li>
            <li>กรอกเฉพาะรหัสนักเรียนของตนเอง</li>
            <li>หากระบบแจ้งว่าข้อมูลถูกเชื่อมกับบัญชีอื่นแล้ว กรุณาติดต่อผู้ดูแลระบบ</li>
          </ul>
        </div>

        <FormError message={error} />
        <Button type="submit" disabled={busy}>
          {busy ? 'กำลังตรวจสอบ...' : 'ยืนยันและเชื่อมบัญชี'}
        </Button>
      </form>

      {/* พาไปเลือกบัญชีใหม่เลย · server ล้าง cookie เดิมและบังคับ Google ถามบัญชีให้อยู่แล้ว */}
      <a href="/api/auth/google" className={buttonVariants({ variant: 'ghost' })}>
        ใช้บัญชี Google อื่น
      </a>
    </AuthCard>
  )
}
