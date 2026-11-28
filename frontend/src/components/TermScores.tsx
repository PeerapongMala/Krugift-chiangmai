import { ChevronRight } from 'lucide-react'
import type { ReactNode } from 'react'
import { ScoreList, type ScoreRow } from '@/components/ScoreList'
import { scoreTotals } from '@/lib/scores'
import { cn } from '@/lib/utils'

/**
 * คะแนนหนึ่งวิชา (ภาคเรียนในระบบ) แบบยุบ/กางได้ ใช้ <details> ของเบราว์เซอร์
 * กดง่ายบนมือถือ ใช้คีย์บอร์ดและ screen reader ได้เอง ไม่ต้องมี state หรือ modal
 * วิชาใหม่สุดเปิดไว้ วิชาเก่ายุบเหลือบรรทัดเดียวพร้อมคะแนนรวม หน้าจึงไม่ยาวขึ้นเรื่อย ๆ ตามจำนวนเทอม
 * ใช้ทั้งหน้าดูคะแนนด่วนและหน้าคะแนนของฉัน
 */
export function TermScores({
  term,
  items,
  defaultOpen,
  meta,
  action,
  className,
}: {
  term: string
  items: ScoreRow[]
  defaultOpen: boolean
  /** ข้อมูลรองใต้ชื่อวิชา เช่น ห้อง เลขที่ · แต่ละอย่างเป็น span ของตัวเอง */
  meta?: ReactNode
  action?: (item: ScoreRow) => ReactNode
  className?: string
}) {
  const { graded, total, full } = scoreTotals(items)

  return (
    <details open={defaultOpen} className={cn('group', className)}>
      <summary
        className={
          'flex min-h-11 cursor-pointer list-none items-center gap-2 rounded-md outline-none ' +
          'focus-visible:ring-2 focus-visible:ring-ring [&::-webkit-details-marker]:hidden'
        }
      >
        <ChevronRight
          aria-hidden="true"
          className="size-4 shrink-0 text-muted-foreground group-open:rotate-90 motion-safe:transition-transform motion-safe:duration-200"
        />
        <span className="min-w-0 flex-1">
          <span className="block text-sm font-semibold text-balance">{term}</span>
          {meta && <span className="flex flex-wrap gap-x-3 text-xs text-muted-foreground">{meta}</span>}
        </span>
        {/* ตอนยุบไว้ บอกคะแนนรวมในบรรทัดเดียว · กางแล้วซ่อน เพราะแถวรวมด้านล่างบอกอยู่แล้ว */}
        <span className="shrink-0 text-sm tabular-nums text-muted-foreground group-open:hidden">
          {graded > 0 ? `${total} / ${full}` : 'ยังไม่มีคะแนน'}
        </span>
      </summary>

      <div className="mt-2">
        <ScoreList items={items} action={action} />
      </div>
    </details>
  )
}
