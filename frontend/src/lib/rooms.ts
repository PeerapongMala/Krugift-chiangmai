/** เลขไทย ๐-๙ → 0-9 · แป้นพิมพ์ไทยพิมพ์เลขไทยได้ เด็กบางคนพิมพ์ ๑/๔ */
const toArabicDigits = (text: string) => text.replace(/[๐-๙]/g, (digit) => String(digit.charCodeAt(0) - 0x0e50))

/** เหลือแต่ตัวเลข (และ "/" ถ้าขอ) · "ม.1/4" → "14" หรือ "1/4" */
const digitsOf = (text: string, keepSlash = false) =>
  toArabicDigits(text).replace(keepSlash ? /[^\d/]/g : /\D/g, '')

/**
 * ห้องนี้ตรงกับที่พิมพ์ไหม · พิมพ์ "1/4", "14", "ม.1/4", "๑/๔" ต้องเจอ ม.1/4 ทุกแบบ
 * เทียบเฉพาะตัวเลข เพราะเด็กพิมพ์ "ม." กับ "/" ไม่เหมือนกันสักคน
 * พิมพ์ "/" มาด้วยค่อยเทียบแบบมีขีด กัน "1/4" ไปเจอ "ม.1/14"
 * ยังไม่พิมพ์ตัวเลข (ว่าง หรือพิมพ์แค่ "ม.") แสดงทุกห้อง
 */
export function roomMatches(roomName: string, query: string): boolean {
  if (digitsOf(query) === '') return true

  const withSlash = digitsOf(query, true)
  return withSlash.includes('/')
    ? digitsOf(roomName, true).includes(withSlash)
    : digitsOf(roomName).includes(digitsOf(query))
}
