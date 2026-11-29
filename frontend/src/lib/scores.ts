import { round2 } from '@/lib/utils'

type Scored = { maxScore: number; value: number | null }

/**
 * คะแนนรวม · นับเฉพาะรายการที่มีคะแนนแล้ว รายการที่ครูยังไม่ได้สอบจะได้ไม่ถูกนับเป็นคะแนนที่หายไป
 * ขาดสอบ value เป็น null อยู่แล้วจึงไม่ถูกนับ · คะแนนจริง (raw) เป็นบรรทัดรอง ไม่อยู่ใน value จึงไม่นับซ้ำ
 */
export function scoreTotals(items: Scored[]) {
  const graded = items.filter((i) => i.value !== null)
  return {
    graded: graded.length,
    total: round2(graded.reduce((sum, i) => sum + (i.value ?? 0), 0)),
    full: round2(graded.reduce((sum, i) => sum + Number(i.maxScore), 0)),
  }
}
