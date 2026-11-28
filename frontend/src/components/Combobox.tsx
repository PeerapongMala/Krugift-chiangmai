import { Combobox as BaseCombobox } from '@base-ui/react/combobox'
import { Check, ChevronDown } from 'lucide-react'
import { useState, type HTMLAttributes } from 'react'
import type { Matcher } from '@/lib/matchers'

/**
 * ช่องเลือกแบบพิมพ์กรองได้ ใช้แทน <select> ทั้งเว็บ · กดลูกศรเลือกจากรายการเหมือน dropdown ก็ได้ พิมพ์หาก็ได้
 * ใช้ Combobox ของ Base UI ที่มีอยู่แล้ว ได้ ARIA กับปุ่มลูกศร / Enter / Esc ครบ ไม่ต้องเขียนเอง
 * autoHighlight: ตัวแรกที่ตรงถูกไฮไลต์ไว้ กด Enter เลือกได้เลย
 * วิธีกรอง (matcher) ส่งเข้ามาตามชนิดข้อมูล เช่น ห้อง กับ เลขที่ กรองไม่เหมือนกัน
 */
export function Combobox({
  id,
  items,
  value,
  onChange,
  matcher,
  placeholder,
  emptyText,
  disabled,
  inputMode,
}: {
  id: string
  items: string[]
  value: string
  onChange: (next: string) => void
  matcher: Matcher
  placeholder: string
  /** ข้อความตอนพิมพ์แล้วไม่ตรงตัวเลือกไหนเลย บอกด้วยว่าควรพิมพ์แบบไหน */
  emptyText: string
  disabled?: boolean
  /** ชนิดแป้นพิมพ์บนมือถือ เช่น numeric สำหรับเลขที่ */
  inputMode?: HTMLAttributes<HTMLInputElement>['inputMode']
}) {
  const [text, setText] = useState(value)

  /**
   * ออกจากช่องแล้ว ข้อความในช่องต้องตรงกับค่าที่เลือกจริงเสมอ ไม่งั้นจอโชว์ "77" แต่ส่ง ม.2/3 ไป
   * พิมพ์ครบแล้วกด Tab ออกเลยไม่ได้กดเลือก: ตรงพอดีตัวเดียว หรือเหลือตัวเดียวที่ตรง เลือกให้เลย
   * ไม่ตรงอะไร หรือตรงหลายตัว: คืนเป็นค่าที่เลือกไว้ก่อนหน้า (หรือว่าง)
   */
  function settle() {
    if (text === value || text.trim() === '') return
    const exact = items.filter((item) => matcher.exact(item, text))
    const partial = items.filter((item) => matcher.matches(item, text))
    const pick = exact.length === 1 ? exact[0] : partial.length === 1 ? partial[0] : null
    if (pick === null) {
      setText(value)
      return
    }
    setText(pick)
    onChange(pick)
  }

  return (
    <BaseCombobox.Root
      items={items}
      value={value || null}
      onValueChange={(next) => onChange(next ?? '')}
      inputValue={text}
      onInputValueChange={setText}
      filter={(item, query) => matcher.matches(item, query)}
      autoHighlight
      openOnInputClick
      disabled={disabled}
    >
      <div className="relative">
        <BaseCombobox.Input
          id={id}
          placeholder={placeholder}
          autoComplete="off"
          inputMode={inputMode}
          onBlur={settle}
          // text-base บนมือถือ: ตัวอักษรต่ำกว่า 16px iPhone จะซูมหน้าจอตอนแตะช่อง
          className={
            'h-10 w-full rounded-md border border-input bg-card pr-10 pl-3 text-base outline-none sm:text-sm ' +
            'placeholder:text-muted-foreground focus-visible:ring-2 focus-visible:ring-ring ' +
            'disabled:cursor-not-allowed disabled:border-dashed disabled:bg-muted disabled:text-muted-foreground'
          }
        />
        <BaseCombobox.Trigger
          aria-label="แสดงตัวเลือกทั้งหมด"
          className="absolute inset-y-0 right-0 flex w-10 items-center justify-center rounded-r-md text-muted-foreground outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:cursor-not-allowed"
        >
          <ChevronDown className="size-4" aria-hidden />
        </BaseCombobox.Trigger>
      </div>

      <BaseCombobox.Portal>
        {/* z-30: เหนือแถบเมนูติดขอบ (z-20) แต่ต่ำกว่า dialog (z-50) */}
        <BaseCombobox.Positioner sideOffset={4} className="z-30 outline-none">
          <BaseCombobox.Popup
            className={
              'max-h-[min(var(--available-height),18rem)] w-(--anchor-width) origin-(--transform-origin) overflow-y-auto overscroll-contain ' +
              'rounded-lg border bg-popover p-1 text-popover-foreground shadow-md outline-none ' +
              'transition-[opacity,scale] duration-150 ease-out data-ending-style:scale-95 data-ending-style:opacity-0 ' +
              'data-starting-style:scale-95 data-starting-style:opacity-0 motion-reduce:transition-none'
            }
          >
            <BaseCombobox.Empty className="px-3 py-2 text-sm text-muted-foreground empty:p-0">{emptyText}</BaseCombobox.Empty>
            <BaseCombobox.List>
              {(item: string) => (
                <BaseCombobox.Item
                  key={item}
                  value={item}
                  // สูง 40px นิ้วกดโดนง่ายบนมือถือ
                  className="flex h-10 cursor-default items-center justify-between gap-2 rounded-md px-3 text-sm outline-none select-none data-highlighted:bg-accent data-highlighted:text-accent-foreground"
                >
                  {item}
                  <BaseCombobox.ItemIndicator>
                    <Check className="size-4" aria-hidden />
                  </BaseCombobox.ItemIndicator>
                </BaseCombobox.Item>
              )}
            </BaseCombobox.List>
          </BaseCombobox.Popup>
        </BaseCombobox.Positioner>
      </BaseCombobox.Portal>
    </BaseCombobox.Root>
  )
}
