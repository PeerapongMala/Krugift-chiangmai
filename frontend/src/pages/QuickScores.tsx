import { useQuery } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { AuthCard } from '@/components/AuthCard'
import { Field } from '@/components/Field'
import { FormError } from '@/components/FormError'
import { RoomNoFields, type RoomOption } from '@/components/RoomNoFields'
import { buttonVariants, Button } from '@/components/ui/button'
import type { ScoreRow } from '@/components/ScoreList'
import { TermScores } from '@/components/TermScores'
import { api } from '@/lib/api'
import { qk, routes } from '@/lib/keys'
import { useSubmit } from '@/lib/useSubmit'
import { validate } from '@/lib/validate'

type Result = {
  name: string
  nickname: string
  classroom: string
  no: number
  /** หนึ่งก้อนต่อหนึ่งวิชา (ภาคเรียนในระบบ) เรียงใหม่สุดก่อน */
  terms: { term: string; items: ScoreRow[] }[]
}

/**
 * ดูคะแนนด่วนโดยไม่ต้องล็อกอิน — ห้อง + เลขที่ (combobox พิมพ์หาหรือกดเลือก) + รหัสนักเรียน (พิมพ์)
 * ไม่มี dropdown ชื่อ เพราะหน้านี้เปิดสาธารณะ จะกลายเป็นใครก็ดูรายชื่อเด็กทั้งห้องได้
 * เลือกห้องครั้งเดียวได้คะแนนทุกวิชาที่ครูเปิดไว้ เด็กไม่ต้องรู้ว่าตัวเองอยู่ภาคเรียนไหน
 * ผลลัพธ์อยู่ในหน้านี้เท่านั้น ไม่เก็บลงเครื่อง iPad ที่ใช้ร่วมกันคนต่อไปจะไม่เห็นของคนก่อน
 */
export default function QuickScores() {
  const rooms = useQuery({ queryKey: qk.publicRooms, queryFn: () => api<RoomOption[]>('/public/classrooms') })
  const [roomName, setRoomName] = useState('')
  const [no, setNo] = useState('')
  const [result, setResult] = useState<Result | null>(null)
  const { busy, error, run, check } = useSubmit()

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = new FormData(e.currentTarget)
    const studentCode = String(form.get('studentCode') ?? '')

    if (!check(!roomName ? 'กรุณาเลือกห้อง' : !no ? 'กรุณาเลือกเลขที่' : validate.studentCode(studentCode))) return

    await run(async () => {
      setResult(
        await api<Result>('/public/scores', {
          method: 'POST',
          json: { classroom: roomName, no: Number(no), studentCode },
        }),
      )
    })
  }

  if (result) {
    return (
      <AuthCard
        title={result.nickname ? `${result.name} (${result.nickname})` : result.name}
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
          {/* คงห้องไว้ (iPad ห้องเดียวกันใช้ต่อกัน) แต่ล้างเลขที่ คนถัดไปจะได้ไม่เห็นของคนก่อน */}
          <Button
            variant="outline"
            onClick={() => {
              setNo('')
              setResult(null)
            }}
          >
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

  // ครูปิดดูคะแนนด่วนทุกภาคเรียน · ไม่โชว์ฟอร์มว่าง ๆ ให้เด็กงง พาไปเข้าสู่ระบบแทน
  if (rooms.data?.length === 0) {
    return (
      <AuthCard title="ดูคะแนนด่วน" description="หน้านี้ปิดใช้งานอยู่ กรุณาเข้าสู่ระบบเพื่อดูคะแนน">
        <a href="/api/auth/google" className={buttonVariants()}>
          เข้าสู่ระบบด้วย Google
        </a>
        <Link to={routes.login} className="text-center text-sm text-muted-foreground underline underline-offset-2">
          ← กลับไปหน้าเข้าสู่ระบบ
        </Link>
      </AuthCard>
    )
  }

  return (
    <AuthCard title="ดูคะแนนด่วน">
      <form onSubmit={onSubmit} className="grid gap-4">
        <RoomNoFields
          rooms={rooms.data}
          isPending={rooms.isPending}
          roomName={roomName}
          onRoomChange={setRoomName}
          no={no}
          onNoChange={setNo}
          nextId="studentCode"
          emptyRoomsText="ยังไม่มีห้องที่เปิดให้ดูคะแนน"
        />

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
