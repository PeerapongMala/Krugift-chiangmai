import type { ReactNode } from 'react'
import { scoreTotals } from '@/lib/scores'

/**
 * หนึ่งแถว = การสอบหนึ่งครั้ง
 * raw = คะแนนจริงก่อนคิดเป็น (เช่น 34 / 40) ที่ครูเปิดให้เห็น · แสดงเป็นบรรทัดรอง ไม่นับในรวม
 * absent = ขาดสอบ · ไม่นับในรวม
 */
export type ScoreRow = {
  id?: number
  name: string
  maxScore: number
  value: number | null
  absent?: boolean
  raw?: { maxScore: number; value: number | null } | null
}

/**
 * รายการคะแนนของนักเรียนหนึ่งคนในห้องหนึ่ง · ได้/เต็ม ทีละรายการ + รวม
 * ใช้ทั้งหน้าดูคะแนนด่วน (ไม่ล็อกอิน) และหน้าคะแนนของฉัน (ล็อกอินแล้ว)
 */
export function ScoreList({
  items,
  action,
}: {
  items: ScoreRow[]
  /** ปุ่มต่อท้ายแต่ละรายการ เช่น "สอบถาม" บนหน้าคะแนนของฉัน */
  action?: (item: ScoreRow) => ReactNode
}) {
  if (items.length === 0) {
    return <p className="text-center text-sm text-muted-foreground">ครูยังไม่ได้เพิ่มรายการคะแนน</p>
  }

  const { total, full } = scoreTotals(items)

  return (
    <ul className="grid gap-2">
      {items.map((item, index) => (
        <li key={`${index}-${item.name}`} className="flex items-center justify-between gap-3 rounded-lg border px-3 py-2">
          <span className="min-w-0 text-sm">
            <span className="block truncate">{item.name}</span>
            {/* อยู่ในแถวเดียวกับคะแนนที่หารแล้ว ตาเห็นว่าเป็นที่มาของคะแนนนี้ ไม่ใช่คะแนนอีกชิ้นที่ต้องเอาไปบวก */}
            {item.raw && !item.absent && (
              <span className="block text-xs text-muted-foreground tabular-nums">
                คะแนนจริง {item.raw.value ?? '—'} / {item.raw.maxScore}
              </span>
            )}
          </span>
          {item.absent ? (
            // เป็นคำ ไม่ใช้สีอย่างเดียว · บอกว่าไม่นับในรวม เด็กจะได้ไม่งงว่าคะแนนรวมหายไปไหน
            <span className="shrink-0 text-right text-sm">
              <span className="rounded-full bg-muted px-2 py-0.5 font-medium">ขาดสอบ</span>
              <span className="block text-xs text-muted-foreground">ไม่นับในรวม</span>
            </span>
          ) : (
            <span className="shrink-0 text-sm tabular-nums">
              {/* ยังไม่กรอก แสดงขีด ไม่ใช่ 0 เด็กจะได้ไม่ตกใจว่าได้ศูนย์ */}
              <b>{item.value ?? '—'}</b>
              <span className="text-muted-foreground"> / {item.maxScore}</span>
            </span>
          )}
          {action?.(item)}
        </li>
      ))}
      <li className="flex items-center justify-between gap-3 rounded-lg bg-accent px-3 py-2 font-medium">
        <span>รวม</span>
        <span className="tabular-nums">
          {total} / {full}
        </span>
      </li>
    </ul>
  )
}
