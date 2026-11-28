/** วิธีจับคู่ข้อความที่พิมพ์กับตัวเลือกของ Combobox · matches = แสดงในรายการไหม · exact = พิมพ์ครบแล้วออกจากช่องให้เลือกตัวนี้เลย */
export type Matcher = {
  matches: (item: string, query: string) => boolean
  exact: (item: string, query: string) => boolean
}

/** เลขไทย ๐-๙ → 0-9 · แป้นพิมพ์ไทยพิมพ์เลขไทยได้ เด็กบางคนพิมพ์ ๑/๔ */
const toArabicDigits = (text: string) => text.replace(/[๐-๙]/g, (digit) => String(digit.charCodeAt(0) - 0x0e50))

/** เหลือแต่ตัวเลข (และ "/" ถ้าขอ) · "ม.1/4" → "14" หรือ "1/4" */
const digitsOf = (text: string, keepSlash = false) =>
  toArabicDigits(text).replace(keepSlash ? /[^\d/]/g : /\D/g, '')

/**
 * ห้อง · พิมพ์ "1/4", "14", "ม.1/4", "๑/๔" ต้องเจอ ม.1/4 ทุกแบบ
 * เทียบเฉพาะตัวเลข เพราะเด็กพิมพ์ "ม." กับ "/" ไม่เหมือนกันสักคน
 * พิมพ์ "/" มาด้วยค่อยเทียบแบบมีขีด กัน "1/4" ไปเจอ "ม.1/14"
 * ยังไม่พิมพ์ตัวเลข (ว่าง หรือพิมพ์แค่ "ม.") แสดงทุกห้อง
 */
export const roomMatcher: Matcher = {
  matches(room, query) {
    if (digitsOf(query) === '') return true
    const withSlash = digitsOf(query, true)
    return withSlash.includes('/')
      ? digitsOf(room, true).includes(withSlash)
      : digitsOf(room).includes(digitsOf(query))
  },
  // "14" ตรงกับ ม.1/4 พอดี (ไม่ใช่ ม.1/14) · พิมพ์ "/" มาก็ต้องตรงทั้งขีด
  exact(room, query) {
    const withSlash = digitsOf(query, true)
    return withSlash.includes('/')
      ? digitsOf(room, true) === withSlash
      : digitsOf(room) !== '' && digitsOf(room) === digitsOf(query)
  },
}

/**
 * เลขที่ · พิมพ์ "1" เห็น 1, 10-19 (ขึ้นต้นด้วย) ไม่ใช่ 21, 31 ที่แค่มีเลข 1 อยู่ข้างใน
 * พิมพ์ "4" แล้วออกจากช่อง ได้เลขที่ 4 พอดี ไม่ค้างเพราะ 40-44 ก็ขึ้นต้นด้วย 4
 */
export const numberMatcher: Matcher = {
  matches: (no, query) => no.startsWith(digitsOf(query)),
  exact: (no, query) => digitsOf(query) !== '' && Number(no) === Number(digitsOf(query)),
}
