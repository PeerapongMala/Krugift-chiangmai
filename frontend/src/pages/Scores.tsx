import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState, type KeyboardEvent } from 'react'
import { Link, useParams } from 'react-router'
import { ClassroomTabs } from '@/components/ClassroomTabs'
import { ExportButton } from '@/components/ExportButton'
import { FormError } from '@/components/FormError'
import { PageHeader } from '@/components/PageHeader'
import { QueryState } from '@/components/QueryState'
import { TabToolbar } from '@/components/TabToolbar'
import { api, errorMessage } from '@/lib/api'
import { qk, routes } from '@/lib/keys'
import { round2 } from '@/lib/utils'
import { validate } from '@/lib/validate'

/** rawMaxScore = คะแนนจริงเต็ม (เช่น 40) · null = รายการคอลัมน์เดียว · decimals = ทศนิยมของคะแนนที่ระบบคิดให้ */
type Item = { id: number; name: string; maxScore: number; teacherOnly: boolean; rawMaxScore: number | null; decimals: number }
type Pupil = { studentId: number; no: number; studentCode: string; firstName: string; lastName: string }
type Cell = { itemId: number; studentId: number; value: number | null; rawValue: number | null; absent: boolean }
type Grid = { termId: number; items: Item[]; students: Pupil[]; scores: Cell[] }

/** สิ่งที่ครูพิมพ์ในช่อง · absent = พิมพ์ ข · number = คะแนนจริง (รายการที่มีคะแนนจริง) หรือคะแนน · null = ล้างช่อง */
type Entry = { absent: true } | { absent: false; number: number | null }

const EMPTY: Cell = { itemId: 0, studentId: 0, value: null, rawValue: null, absent: false }

export default function Scores() {
  const classroomId = Number(useParams().classroomId)
  const queryClient = useQueryClient()
  const [error, setError] = useState('')

  const grid = useQuery({
    queryKey: qk.scores(classroomId),
    queryFn: () => api<Grid>(`/classrooms/${classroomId}/scores`),
    enabled: Number.isInteger(classroomId),
  })

  /**
   * บันทึกทีละช่อง · ส่งค่าที่หน้าจอเห็นอยู่ (expected) ไปด้วย
   * ถ้าครูอีกคนแก้ช่องนี้ไปก่อน server จะตอบ 409 แทนที่จะทับของเขา
   * รายการที่มีคะแนนจริง: ส่งคะแนนจริงไป server คิดคะแนนเก็บให้ (ROUND ตามทศนิยมของรายการ) แล้วตอบค่าที่คิดได้กลับมา
   */
  async function saveCell(item: Item, studentId: number, entry: Entry, current: Cell) {
    setError('')
    const hasRaw = item.rawMaxScore !== null
    try {
      const saved = await api<Cell>('/scores', {
        method: 'PUT',
        json: {
          itemId: item.id,
          studentId,
          absent: entry.absent,
          value: entry.absent || hasRaw ? null : entry.number,
          rawValue: !entry.absent && hasRaw ? entry.number : null,
          expected: current.value,
          expectedRaw: current.rawValue,
          expectedAbsent: current.absent,
        },
      })

      // อัปเดตแคชเฉพาะช่องที่แก้ ไม่ refetch ทั้งตาราง โฟกัสจะได้ไม่กระโดด
      const next: Cell = { itemId: item.id, studentId, value: saved.value, rawValue: saved.rawValue, absent: saved.absent }
      queryClient.setQueryData<Grid>(qk.scores(classroomId), (old) =>
        old === undefined
          ? old
          : {
              ...old,
              scores: [...old.scores.filter((s) => !(s.itemId === item.id && s.studentId === studentId)), next],
            },
      )
      return true
    } catch (err) {
      setError(errorMessage(err))
      // ชนกันหรือพลาดอย่างอื่น ดึงของจริงมาใหม่เพื่อไม่ให้หน้าจอค้างค่าเก่า
      await queryClient.invalidateQueries({ queryKey: qk.scores(classroomId) })
      return false
    }
  }

  return (
    <>
      <Link to={routes.teacher} className="mb-3 inline-block text-sm text-muted-foreground hover:text-foreground">
        ← ภาคเรียน
      </Link>

      <PageHeader title="ตารางคะแนน" />

      <ClassroomTabs classroomId={classroomId} active="scores" />

      <TabToolbar>
        <ExportButton classroomId={classroomId} />
      </TabToolbar>

      <p className="mb-3 text-sm text-muted-foreground">
        พิมพ์ <b>ข</b> ในช่อง หรือกดปุ่ม <b>ขาดสอบ</b> ใต้ช่อง = ขาดสอบ · สอบที่มีคะแนนจริง ให้กรอกคะแนนจริง ระบบคิดเป็นคะแนนเก็บให้
      </p>

      <FormError message={error} />

      <QueryState query={grid} empty="ยังไม่มีข้อมูล">
        {(data) =>
          data.items.length === 0 ? (
            <p className="py-10 text-center text-sm text-muted-foreground">
              ยังไม่มีรายการคะแนน —{' '}
              <Link to={routes.termItems(data.termId)} className="underline underline-offset-2">
                เพิ่มรายการก่อน
              </Link>
            </p>
          ) : data.students.length === 0 ? (
            <p className="py-10 text-center text-sm text-muted-foreground">
              ยังไม่มีนักเรียนในห้องนี้ —{' '}
              <Link to={routes.classroom(classroomId)} className="underline underline-offset-2">
                เพิ่มนักเรียนก่อน
              </Link>
            </p>
          ) : (
            <GridTable data={data} onSave={saveCell} />
          )
        }
      </QueryState>
    </>
  )
}

function GridTable({
  data,
  onSave,
}: {
  data: Grid
  onSave: (item: Item, studentId: number, entry: Entry, current: Cell) => Promise<boolean>
}) {
  const cellOf = (itemId: number, studentId: number) =>
    data.scores.find((s) => s.itemId === itemId && s.studentId === studentId) ?? EMPTY

  // รวมเฉพาะรายการที่นักเรียนเห็น ให้ตรงกับที่เด็กเห็นในหน้าของตัวเอง · คะแนนจริงไม่นับ (เป็นสอบเดียวกัน)
  const counted = data.items.filter((i) => !i.teacherOnly)
  const fullTotal = round2(counted.reduce((sum, i) => sum + Number(i.maxScore), 0))

  return (
    // ตารางกว้างเกินจอมือถือแน่ ให้เลื่อนในกล่องตัวเอง ไม่ใช่ทั้งหน้า
    <div className="overflow-x-auto rounded-lg border bg-card">
      <table className="w-full border-collapse text-sm">
        <thead>
          <tr className="border-b bg-muted">
            <th className="sticky left-0 z-10 max-w-36 bg-muted px-3 py-2 text-left font-medium sm:max-w-none">นักเรียน</th>
            {data.items.map((item) => (
              <th key={item.id} className="min-w-24 px-2 py-2 text-center font-medium">
                <span className="block truncate">{item.name}</span>
                <span className="block text-xs font-normal text-muted-foreground">
                  {item.rawMaxScore === null ? `เต็ม ${item.maxScore}` : `จริง ${item.rawMaxScore} → ${item.maxScore}`}
                </span>
                {item.teacherOnly && <span className="block text-xs font-normal text-primary">เฉพาะครู</span>}
              </th>
            ))}
            <th className="min-w-20 px-3 py-2 text-center font-medium">
              <span className="block">รวม</span>
              <span className="block text-xs font-normal text-muted-foreground">เต็ม {fullTotal}</span>
            </th>
          </tr>
        </thead>

        <tbody>
          {data.students.map((pupil) => {
            const total = round2(counted.reduce((sum, i) => sum + (cellOf(i.id, pupil.studentId).value ?? 0), 0))

            return (
              <tr key={pupil.studentId} className="border-b last:border-0">
                <th scope="row" className="sticky left-0 z-10 max-w-36 bg-card px-3 py-1.5 text-left font-normal sm:max-w-none">
                  <span className="block truncate">
                    <span className="text-muted-foreground">{pupil.no}.</span> {pupil.firstName} {pupil.lastName}
                  </span>
                  <span className="block text-xs text-muted-foreground">{pupil.studentCode}</span>
                </th>

                {data.items.map((item) => {
                  const current = cellOf(item.id, pupil.studentId)
                  return (
                    <td key={item.id} className="px-1 py-1 text-center align-top">
                      <ScoreCell
                        key={`${item.id}-${pupil.studentId}-${current.value}-${current.rawValue}-${current.absent}`}
                        item={item}
                        current={current}
                        onSave={(entry) => onSave(item, pupil.studentId, entry, current)}
                      />
                    </td>
                  )
                })}

                <td className="px-3 py-1.5 text-center font-medium tabular-nums">{total}</td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}

/** ข้อความเตือนใต้ช่องแสดงค้างไว้กี่มิลลิวินาที */
const NOTICE_MS = 3000

/** คำที่ถือว่าเป็นขาดสอบ · พิมพ์ ข ตัวเดียวพอ (แป้นไทย) หรือ x (แป้นอังกฤษ) */
const ABSENT_WORDS = ['ข', 'ขา', 'ขาด', 'x', 'X']
const ABSENT_SHOWN = 'ขาด'

/**
 * รับเฉพาะตัวเลข ทศนิยมไม่เกิน 2 ตำแหน่ง หรือคำว่าขาด · เลขไทยแปลงเป็นเลขอารบิกให้ (แป้นพิมพ์ไทยพิมพ์ ๑๒๓ ได้)
 * คืน null ถ้าพิมพ์อย่างอื่น
 */
function toScoreInput(text: string): string | null {
  if (ABSENT_WORDS.includes(text)) return text
  const ascii = text.replace(/[๐-๙]/g, (digit) => String(digit.charCodeAt(0) - 0x0e50))
  return /^\d*(\.\d{0,2})?$/.test(ascii) ? ascii : null
}

function ScoreCell({
  item,
  current,
  onSave,
}: {
  item: Item
  current: Cell
  onSave: (entry: Entry) => Promise<boolean>
}) {
  const hasRaw = item.rawMaxScore !== null
  // รายการที่มีคะแนนจริง ช่องแสดงคะแนนจริง (ที่ครูกรอกเอง) ส่วนคะแนนเก็บแสดงใต้ช่อง
  const shownNumber = hasRaw ? current.rawValue : current.value
  const shown = current.absent ? ABSENT_SHOWN : shownNumber === null ? '' : String(shownNumber)
  const limit = Number(hasRaw ? item.rawMaxScore : item.maxScore)
  const [draft, setDraft] = useState(shown)
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState('')
  const [focused, setFocused] = useState(false)
  // กันบันทึกซ้อน: กดปุ่มขาดสอบแล้ว blur ตามมาระหว่างรอ server
  const saving = useRef(false)
  const hideTimer = useRef<ReturnType<typeof setTimeout>>(undefined)

  // เตือนแล้วหายเอง ครูไม่ต้องกดปิด
  useEffect(() => {
    if (!notice) return
    const timer = setTimeout(() => setNotice(''), NOTICE_MS)
    return () => clearTimeout(timer)
  }, [notice])

  useEffect(() => () => clearTimeout(hideTimer.current), [])

  async function commit(text = draft) {
    if (saving.current) return
    const trimmed = text.trim()
    const entry: Entry = ABSENT_WORDS.includes(trimmed)
      ? { absent: true }
      : { absent: false, number: trimmed === '' || trimmed === '.' ? null : Number(trimmed) }

    // ไม่เปลี่ยนก็ไม่ต้องยิง จะได้ไม่เขียน audit ซ้ำโดยไม่จำเป็น
    const unchanged = entry.absent ? current.absent : !current.absent && entry.number === shownNumber
    if (unchanged) {
      setDraft(shown)
      return
    }

    const bad = entry.absent ? null : validate.score(entry.number, limit)
    if (bad) {
      // ค่าที่ผิดไม่ค้างในช่อง คืนคะแนนเดิมทันที แล้วบอกเหตุผลสั้น ๆ
      setDraft(shown)
      setNotice(bad)
      return
    }

    setNotice('')
    saving.current = true
    setBusy(true)
    const ok = await onSave(entry)
    saving.current = false
    setBusy(false)
    if (!ok) setDraft(shown)
  }

  // มือถือเปิดแป้นตัวเลข พิมพ์ ข ไม่ได้ จึงมีปุ่มให้กดแทนตอนกำลังแก้ช่องนี้
  function markAbsent() {
    setDraft(ABSENT_SHOWN)
    void commit(ABSENT_SHOWN)
  }

  function onKeyDown(e: KeyboardEvent<HTMLInputElement>) {
    if (e.key === 'Enter') e.currentTarget.blur()
    if (e.key === 'Escape') {
      setDraft(shown)
      setNotice('')
      e.currentTarget.blur()
    }
  }

  return (
    <>
      <input
        value={draft}
        onChange={(e) => {
          const next = toScoreInput(e.target.value)
          if (next !== null) setDraft(next)
        }}
        onFocus={(e) => {
          clearTimeout(hideTimer.current)
          setFocused(true)
          e.currentTarget.select()
        }}
        onBlur={() => {
          void commit()
          // ซ่อนปุ่มขาดสอบช้านิดหนึ่ง บนจอสัมผัสช่องจะ blur ก่อน click ของปุ่มมาถึง
          hideTimer.current = setTimeout(() => setFocused(false), 250)
        }}
        onKeyDown={onKeyDown}
        disabled={busy}
        inputMode="decimal"
        aria-label={hasRaw ? `คะแนนจริง เต็ม ${item.rawMaxScore} พิมพ์ ข ถ้าขาดสอบ` : `คะแนน เต็ม ${item.maxScore} พิมพ์ ข ถ้าขาดสอบ`}
        className={`w-16 rounded-md border border-input px-2 py-1 text-center tabular-nums outline-none focus:ring-2 focus:ring-ring ${
          busy ? 'opacity-50' : ''
        } ${current.absent ? 'bg-muted text-muted-foreground' : ''}`}
      />
      {focused && !current.absent && (
        <button
          type="button"
          // ไม่ให้ช่องหลุด focus ตอนกดด้วยเมาส์
          onMouseDown={(e) => e.preventDefault()}
          onClick={markAbsent}
          disabled={busy}
          className="mx-auto mt-1 block w-16 rounded-md border border-input bg-card px-1 py-0.5 text-xs text-muted-foreground hover:bg-muted"
        >
          ขาดสอบ
        </button>
      )}
      {/* คะแนนเก็บที่ระบบคิดจากคะแนนจริง · นับในรวม */}
      {hasRaw && !current.absent && current.value !== null && (
        <span className="mt-0.5 block text-xs text-muted-foreground tabular-nums">→ {current.value}</span>
      )}
      {notice && (
        <span role="status" className="mt-0.5 block text-xs text-destructive">
          {notice}
        </span>
      )}
    </>
  )
}
