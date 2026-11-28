import { useQuery } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { AuthCard } from '@/components/AuthCard'
import { Field } from '@/components/Field'
import { FormError } from '@/components/FormError'
import { Button } from '@/components/ui/button'
import { Label } from '@/components/ui/label'
import { RoomCombobox } from '@/components/RoomCombobox'
import type { ScoreRow } from '@/components/ScoreList'
import { TermScores } from '@/components/TermScores'
import { api } from '@/lib/api'
import { routes } from '@/lib/keys'
import { useSubmit } from '@/lib/useSubmit'
import { validate } from '@/lib/validate'

/** ห้องชื่อเดียวกันของทุกวิชาที่เปิดอยู่ถูกรวมเป็นตัวเลือกเดียวจาก server แล้ว */
type PublicRoom = { name: string; nos: number[] }
type Result = {
  name: string
  classroom: string
  no: number
  /** หนึ่งก้อนต่อหนึ่งวิชา (ภาคเรียนในระบบ) เรียงใหม่สุดก่อน */
  terms: { term: string; items: ScoreRow[] }[]
}

// เลขที่ใช้ select ของเบราว์เซอร์ เพราะบนมือถือมันเด้ง picker ของเครื่องขึ้นมา กดง่ายกว่า dropdown ที่ทำเอง
// (ห้องใช้ RoomCombobox เพราะห้องเยอะขึ้นเรื่อย ๆ พิมพ์กรองเร็วกว่าเลื่อนหา)
// ตอน disabled ต้องดูต่างจริง ๆ ไม่งั้นเด็กกดแล้วงงว่าทำไมไม่มีอะไรขึ้น
const selectClass =
  'h-10 w-full rounded-md border border-input bg-card px-3 text-sm outline-none focus-visible:ring-2 focus-visible:ring-ring ' +
  'disabled:cursor-not-allowed disabled:border-dashed disabled:bg-muted disabled:text-muted-foreground'

function roomPlaceholder(isPending: boolean, count: number) {
  if (isPending) return 'กำลังโหลด...'
  return count === 0 ? 'ยังไม่มีห้องที่เปิดให้ดูคะแนน' : 'พิมพ์หรือเลือกห้อง เช่น 1/4'
}

/**
 * ดูคะแนนด่วนโดยไม่ต้องล็อกอิน — ห้อง (พิมพ์กรองหรือเลือก) + เลขที่ (dropdown) + รหัสนักเรียน (พิมพ์)
 * ไม่มี dropdown ชื่อ เพราะหน้านี้เปิดสาธารณะ จะกลายเป็นใครก็ดูรายชื่อเด็กทั้งห้องได้
 * เลือกห้องครั้งเดียวได้คะแนนทุกวิชาที่ครูเปิดไว้ เด็กไม่ต้องรู้ว่าตัวเองอยู่ภาคเรียนไหน
 * ผลลัพธ์อยู่ในหน้านี้เท่านั้น ไม่เก็บลงเครื่อง iPad ที่ใช้ร่วมกันคนต่อไปจะไม่เห็นของคนก่อน
 */
export default function QuickScores() {
  const rooms = useQuery({ queryKey: ['public', 'classrooms'], queryFn: () => api<PublicRoom[]>('/public/classrooms') })
  const [roomName, setRoomName] = useState('')
  const [result, setResult] = useState<Result | null>(null)
  const { busy, error, run, check } = useSubmit()

  const roomNames = rooms.data?.map((r) => r.name) ?? []
  const room = rooms.data?.find((r) => r.name === roomName)

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = new FormData(e.currentTarget)
    const studentCode = String(form.get('studentCode') ?? '')
    const no = Number(form.get('no'))

    if (!check(!roomName ? 'กรุณาเลือกห้อง' : !no ? 'กรุณาเลือกเลขที่' : validate.studentCode(studentCode))) return

    await run(async () => {
      setResult(
        await api<Result>('/public/scores', {
          method: 'POST',
          json: { classroom: roomName, no, studentCode },
        }),
      )
    })
  }

  if (result) {
    return (
      <AuthCard
        title={result.name}
        description={
          <span>
            ห้อง {result.classroom} เลขที่ {result.no}
          </span>
        }
      >
        {/* ต่อวิชาด้วยหัวข้อยุบ/กาง ไม่ซ้อนการ์ดในการ์ด · วิชาใหม่สุด (ตัวแรก) เปิดไว้ วิชาเก่ายุบเหลือบรรทัดเดียว */}
        <div className="grid gap-4">
          {result.terms.map((t, index) => (
            <TermScores key={t.term} term={t.term} items={t.items} defaultOpen={index === 0} />
          ))}
        </div>

        <div className="grid gap-2">
          <Button variant="outline" onClick={() => setResult(null)}>
            กรอกใหม่
          </Button>
          <p className="text-center text-xs text-muted-foreground">
            มีคำถามเรื่องคะแนน?{' '}
            <Link to={routes.login} className="underline underline-offset-2">
              เข้าสู่ระบบด้วย Google
            </Link>
          </p>
        </div>
      </AuthCard>
    )
  }

  return (
    <AuthCard title="ดูคะแนนด่วน">
      <form onSubmit={onSubmit} className="grid gap-4">
        <div className="grid gap-2">
          <Label htmlFor="room">ห้อง</Label>
          <RoomCombobox
            id="room"
            rooms={roomNames}
            value={roomName}
            onChange={(next) => {
              setRoomName(next)
              // เลื่อนไปช่องถัดไปให้เลย จะได้ไม่ต้องเล็งกดเองอีกทีบนมือถือ
              if (next) requestAnimationFrame(() => document.getElementById('no')?.focus())
            }}
            placeholder={roomPlaceholder(rooms.isPending, roomNames.length)}
            disabled={rooms.isPending || roomNames.length === 0}
          />
        </div>

        <div className="grid gap-2">
          <Label htmlFor="no">เลขที่</Label>
          {/* key ทำให้ล้างค่าที่เลือกไว้เมื่อเปลี่ยนห้อง เลขที่ของห้องเก่าจะได้ไม่ค้าง */}
          <select key={roomName} id="no" name="no" defaultValue="" className={selectClass} disabled={!room}>
            <option value="">{room ? 'เลือกเลขที่' : 'เลือกห้องก่อน'}</option>
            {room?.nos.map((n) => (
              <option key={n} value={n}>
                {n}
              </option>
            ))}
          </select>
        </div>

        <Field label="รหัสนักเรียน" name="studentCode" inputMode="numeric" autoComplete="off" required />

        <FormError message={error || (rooms.isError ? 'โหลดรายชื่อห้องไม่สำเร็จ กรุณาลองใหม่' : '')} />

        <Button type="submit" disabled={busy}>
          {busy ? 'กำลังค้นหา...' : 'ดูคะแนน'}
        </Button>
      </form>

      <Link to={routes.login} className="text-center text-sm text-muted-foreground underline underline-offset-2">
        ← กลับไปหน้าเข้าสู่ระบบ
      </Link>
    </AuthCard>
  )
}
