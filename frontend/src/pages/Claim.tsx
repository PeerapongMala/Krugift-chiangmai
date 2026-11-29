import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Navigate, useNavigate } from 'react-router'
import { AuthCard } from '@/components/AuthCard'
import { Field } from '@/components/Field'
import { FormError } from '@/components/FormError'
import { RoomNoFields, type RoomOption } from '@/components/RoomNoFields'
import { Button, buttonVariants } from '@/components/ui/button'
import { api } from '@/lib/api'
import { homeOf, useMe } from '@/lib/auth'
import { qk, routes } from '@/lib/keys'
import { useSubmit } from '@/lib/useSubmit'
import { validate } from '@/lib/validate'

/**
 * เชื่อมบัญชี Google กับนักเรียนครั้งแรก — ห้อง + เลขที่ + รหัสนักเรียน ต้องตรงครบ
 * รหัสอย่างเดียวไม่พอ เพื่อนที่รู้รหัสจะผูกก่อนแล้วเห็นคะแนนได้ตลอด
 * ไม่ให้พิมพ์รหัสซ้ำ เพราะพิมพ์ผิดไปตรงกับคนอื่น ห้อง/เลขที่ก็ไม่ตรง server ไม่ยอมผูกอยู่แล้ว
 */
export default function Claim() {
  const { data: me, isPending } = useMe()
  const isPendingClaim = me?.role === 'pending'
  const rooms = useQuery({
    queryKey: qk.claimRooms,
    queryFn: () => api<RoomOption[]>('/auth/claim/classrooms'),
    enabled: isPendingClaim,
  })
  const [roomName, setRoomName] = useState('')
  const [no, setNo] = useState('')
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { busy, error, run, check } = useSubmit()

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const studentCode = String(new FormData(e.currentTarget).get('studentCode') ?? '')
    if (!check(!roomName ? 'กรุณาเลือกห้อง' : !no ? 'กรุณาเลือกเลขที่' : validate.studentCode(studentCode))) return

    const ok = await run(async () => {
      await api('/auth/claim', { method: 'POST', json: { classroom: roomName, no: Number(no), studentCode } })
      await queryClient.invalidateQueries({ queryKey: qk.me })
    })
    if (ok) navigate(routes.student, { replace: true })
  }

  if (isPending) return null
  if (!me) return <Navigate to={routes.login} replace />
  if (!isPendingClaim) return <Navigate to={homeOf(me.role)} replace />

  return (
    <AuthCard
      title="ยืนยันตัวตนครั้งแรก"
      description={<>เชื่อมบัญชี <b>{me.name}</b> กับข้อมูลนักเรียน โดยกรอกห้อง เลขที่ และรหัสนักเรียน</>}
    >
      <form onSubmit={onSubmit} className="grid gap-4">
        <RoomNoFields
          rooms={rooms.data}
          isPending={rooms.isPending}
          roomName={roomName}
          onRoomChange={setRoomName}
          no={no}
          onNoChange={setNo}
          nextId="studentCode"
          emptyRoomsText="ยังไม่มีข้อมูลห้องเรียน"
        />
        <Field label="รหัสนักเรียน" name="studentCode" inputMode="numeric" autoComplete="off" required />

        {/* อยู่ก่อนปุ่ม อ่านก่อนกด · เชื่อมแล้วแก้เองไม่ได้ ผู้ดูแล (ครู) ต้องยกเลิกให้ · ข้อความกลาง ๆ แบบแอปทั่วไป ไม่พูดกับเด็กหรือแทนครู */}
        <div className="grid gap-1 rounded-lg bg-muted px-3 py-2 text-sm">
          <p className="font-medium">หมายเหตุ</p>
          <ul className="grid list-disc gap-1 pl-5 text-muted-foreground">
            <li>เชื่อมบัญชีได้เพียงครั้งเดียว ครั้งถัดไปเข้าสู่ระบบด้วยบัญชีนี้ได้ทันที</li>
            <li>กรอกเฉพาะข้อมูลของตนเอง</li>
            <li>หากระบบแจ้งว่าข้อมูลถูกเชื่อมกับบัญชีอื่นแล้ว กรุณาติดต่อผู้ดูแลระบบ</li>
          </ul>
        </div>

        <FormError message={error || (rooms.isError ? 'โหลดรายชื่อห้องไม่สำเร็จ กรุณาลองใหม่' : '')} />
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
