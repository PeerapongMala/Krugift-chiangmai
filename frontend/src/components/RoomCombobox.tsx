import { Combobox } from '@base-ui/react/combobox'
import { Check, ChevronDown } from 'lucide-react'
import { useState } from 'react'
import { roomMatches } from '@/lib/rooms'

/**
 * ช่องเลือกห้องแบบพิมพ์กรองได้ (combobox) · กดเลือกจากรายการเหมือน dropdown ก็ได้ พิมพ์ "14" ก็เจอ ม.1/4
 * ใช้ Combobox ของ Base UI ที่มีอยู่แล้ว ได้ ARIA กับปุ่มลูกศร / Enter / Esc ครบ ไม่ต้องเขียนเอง
 * autoHighlight: พิมพ์จนเหลือห้องเดียว กด Enter เลือกได้เลย
 */
export function RoomCombobox({
  id,
  rooms,
  value,
  onChange,
  placeholder,
  disabled,
}: {
  id: string
  rooms: string[]
  value: string
  onChange: (room: string) => void
  placeholder: string
  disabled?: boolean
}) {
  const [text, setText] = useState(value)

  /**
   * ออกจากช่องแล้ว ข้อความในช่องต้องตรงกับห้องที่เลือกจริงเสมอ ไม่งั้นจอโชว์ "77" แต่ส่ง ม.2/3 ไป
   * พิมพ์ "1/4" แล้วกด Tab ออกเลยไม่ได้กดเลือก: เหลือห้องเดียวที่ตรง เลือกให้เลย
   * ไม่ตรงห้องไหน หรือตรงหลายห้อง: คืนเป็นห้องที่เลือกไว้ก่อนหน้า (หรือว่าง)
   */
  function settle() {
    if (text === value || text.trim() === '') return
    const matches = rooms.filter((room) => roomMatches(room, text))
    if (matches.length === 1) {
      setText(matches[0])
      onChange(matches[0])
    } else {
      setText(value)
    }
  }

  return (
    <Combobox.Root
      items={rooms}
      value={value || null}
      onValueChange={(next) => onChange(next ?? '')}
      inputValue={text}
      onInputValueChange={setText}
      filter={(room, query) => roomMatches(room, query)}
      autoHighlight
      openOnInputClick
      disabled={disabled}
    >
      <div className="relative">
        <Combobox.Input
          id={id}
          placeholder={placeholder}
          autoComplete="off"
          onBlur={settle}
          // text-base บนมือถือ: ตัวอักษรต่ำกว่า 16px iPhone จะซูมหน้าจอตอนแตะช่อง
          className={
            'h-10 w-full rounded-md border border-input bg-card pr-10 pl-3 text-base outline-none sm:text-sm ' +
            'placeholder:text-muted-foreground focus-visible:ring-2 focus-visible:ring-ring ' +
            'disabled:cursor-not-allowed disabled:border-dashed disabled:bg-muted disabled:text-muted-foreground'
          }
        />
        <Combobox.Trigger
          aria-label="แสดงรายการห้องทั้งหมด"
          className="absolute inset-y-0 right-0 flex w-10 items-center justify-center rounded-r-md text-muted-foreground outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:cursor-not-allowed"
        >
          <ChevronDown className="size-4" aria-hidden />
        </Combobox.Trigger>
      </div>

      <Combobox.Portal>
        {/* z-30: เหนือแถบเมนูติดขอบ (z-20) แต่ต่ำกว่า dialog (z-50) */}
        <Combobox.Positioner sideOffset={4} className="z-30 outline-none">
          <Combobox.Popup
            className={
              'max-h-[min(var(--available-height),18rem)] w-(--anchor-width) origin-(--transform-origin) overflow-y-auto overscroll-contain ' +
              'rounded-lg border bg-popover p-1 text-popover-foreground shadow-md outline-none ' +
              'transition-[opacity,scale] duration-150 ease-out data-ending-style:scale-95 data-ending-style:opacity-0 ' +
              'data-starting-style:scale-95 data-starting-style:opacity-0 motion-reduce:transition-none'
            }
          >
            <Combobox.Empty className="px-3 py-2 text-sm text-muted-foreground empty:p-0">
              ไม่พบห้องนี้ · ลองพิมพ์แค่ตัวเลข เช่น 14
            </Combobox.Empty>
            <Combobox.List>
              {(room: string) => (
                <Combobox.Item
                  key={room}
                  value={room}
                  // สูง 40px นิ้วกดโดนง่ายบนมือถือ
                  className="flex h-10 cursor-default items-center justify-between gap-2 rounded-md px-3 text-sm outline-none select-none data-highlighted:bg-accent data-highlighted:text-accent-foreground"
                >
                  {room}
                  <Combobox.ItemIndicator>
                    <Check className="size-4" aria-hidden />
                  </Combobox.ItemIndicator>
                </Combobox.Item>
              )}
            </Combobox.List>
          </Combobox.Popup>
        </Combobox.Positioner>
      </Combobox.Portal>
    </Combobox.Root>
  )
}
