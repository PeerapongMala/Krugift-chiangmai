import { Combobox } from '@/components/Combobox'
import { Label } from '@/components/ui/label'
import { numberMatcher, roomMatcher } from '@/lib/matchers'

/** ห้องชื่อเดียวกันของทุกภาคเรียนถูกรวมเป็นตัวเลือกเดียวจาก server แล้ว · ไม่มีชื่อนักเรียน */
export type RoomOption = { name: string; nos: number[] }

/** เลือกเสร็จแล้วเลื่อนไปช่องถัดไปให้เลย จะได้ไม่ต้องเล็งกดเองอีกทีบนมือถือ */
function focusNext(id: string) {
  requestAnimationFrame(() => document.getElementById(id)?.focus())
}

/**
 * ช่องห้อง + เลขที่ (combobox พิมพ์หาหรือกดเลือก) · ใช้ทั้งหน้าดูคะแนนด่วนและหน้าเชื่อมบัญชีครั้งแรก
 * เลือกเลขที่แล้วโฟกัสไปช่อง nextId (ช่องรหัสนักเรียน)
 */
export function RoomNoFields({
  rooms,
  isPending,
  roomName,
  onRoomChange,
  no,
  onNoChange,
  nextId,
  emptyRoomsText,
}: {
  rooms: RoomOption[] | undefined
  isPending: boolean
  roomName: string
  onRoomChange: (name: string) => void
  no: string
  onNoChange: (no: string) => void
  nextId: string
  emptyRoomsText: string
}) {
  const roomNames = rooms?.map((r) => r.name) ?? []
  const room = rooms?.find((r) => r.name === roomName)
  const nos = room?.nos.map(String) ?? []

  return (
    <>
      <div className="grid gap-2">
        <Label htmlFor="room">ห้อง</Label>
        <Combobox
          id="room"
          items={roomNames}
          value={roomName}
          onChange={(next) => {
            // เปลี่ยนห้องแล้วล้างเลขที่ เลขที่ของห้องเก่าจะได้ไม่ค้าง
            if (next !== roomName) onNoChange('')
            onRoomChange(next)
            if (next) focusNext('no')
          }}
          matcher={roomMatcher}
          placeholder={isPending ? 'กำลังโหลด...' : roomNames.length === 0 ? emptyRoomsText : 'พิมพ์หรือเลือกห้อง เช่น 1/4'}
          emptyText="ไม่พบห้องนี้ · ลองพิมพ์แค่ตัวเลข เช่น 14"
          disabled={isPending || roomNames.length === 0}
        />
      </div>

      <div className="grid gap-2">
        <Label htmlFor="no">เลขที่</Label>
        {/* key: เปลี่ยนห้องแล้วล้างข้อความที่พิมพ์ค้างในช่องเลขที่ด้วย */}
        <Combobox
          key={roomName}
          id="no"
          items={nos}
          value={no}
          onChange={(next) => {
            onNoChange(next)
            if (next) focusNext(nextId)
          }}
          matcher={numberMatcher}
          placeholder={room ? 'พิมพ์หรือเลือกเลขที่' : 'เลือกห้องก่อน'}
          emptyText="ไม่มีเลขที่นี้ในห้องนี้"
          disabled={!room}
          inputMode="numeric"
        />
      </div>
    </>
  )
}
