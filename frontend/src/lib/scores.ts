import { round2 } from '@/lib/utils'

type Scored = { maxScore: number; value: number | null; isRaw?: boolean }

/**
 * คะแนนรวม · นับเฉพาะรายการที่มีคะแนนแล้ว รายการที่ครูยังไม่ได้สอบจะได้ไม่ถูกนับเป็นคะแนนที่หายไป
 * ไม่นับคะแนนดิบ (isRaw = หาคู่ไม่เจอ · raw = บรรทัดรอง ไม่อยู่ใน value อยู่แล้ว) เพราะเป็นคะแนนสอบเดียวกับคู่ที่หารแล้ว
 * นับด้วยจะนับซ้ำ (4.3/5 + 34/40 ≠ 38.3/45)
 */
export function scoreTotals(items: Scored[]) {
  const graded = items.filter((i) => i.value !== null && !i.isRaw)
  return {
    graded: graded.length,
    total: round2(graded.reduce((sum, i) => sum + (i.value ?? 0), 0)),
    full: round2(graded.reduce((sum, i) => sum + Number(i.maxScore), 0)),
  }
}
