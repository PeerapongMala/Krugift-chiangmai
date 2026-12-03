import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { useConfirm } from '@/components/ConfirmDialog'
import { Field } from '@/components/Field'
import { ClassroomTabs } from '@/components/ClassroomTabs'
import { ExportButton } from '@/components/ExportButton'
import { FormError } from '@/components/FormError'
import { Modal } from '@/components/Modal'
import { Meta } from '@/components/Meta'
import { PageHeader } from '@/components/PageHeader'
import { QueryState } from '@/components/QueryState'
import { Rows, Row, RowActions } from '@/components/Rows'
import { TabToolbar } from '@/components/TabToolbar'
import { Button } from '@/components/ui/button'
import { api } from '@/lib/api'
import { qk, routes } from '@/lib/keys'
import { useSubmit } from '@/lib/useSubmit'
import { firstError, validate } from '@/lib/validate'

type Student = {
  studentId: number
  no: number
  studentCode: string
  title: string
  firstName: string
  lastName: string
  nickname: string
  hasGoogle: boolean
  googleEmail: string | null
  lastLoginAt: string | null
  /** ยกเลิกการเชื่อมครั้งล่าสุดที่ยังกู้คืนได้ · มีเฉพาะตอนนี้ไม่ได้เชื่อมอยู่ */
  unlinked?: { email: string | null; at: string } | null
}

// แบบเดียวกับเวลาในหน้าสอบถามคะแนน เช่น "3 ธ.ค. 2569 20:35"
function thaiTime(at: string) {
  return new Date(at).toLocaleString('th-TH', { dateStyle: 'medium', timeStyle: 'short' })
}

function lastLogin(at: string) {
  return `ล็อกอินล่าสุด ${thaiTime(at)}`
}

// คนที่เชื่อมก่อนระบบเริ่มเก็บอีเมล (ธ.ค. 2569) จะยังไม่มีอีเมล จนกว่าจะเข้าระบบรอบถัดไป
function googleStatus(s: Student) {
  if (!s.hasGoogle && s.unlinked)
    return `ยกเลิกการเชื่อมแล้ว ${thaiTime(s.unlinked.at)}${s.unlinked.email ? ` (เดิม ${s.unlinked.email})` : ''}`
  if (!s.hasGoogle) return 'ยังไม่เคยเข้าสู่ระบบ'
  return s.googleEmail ? `เชื่อมกับ ${s.googleEmail}` : 'เชื่อม Google แล้ว (อีเมลจะขึ้นเมื่อเข้าระบบครั้งถัดไป)'
}

export default function Students() {
  const classroomId = Number(useParams().classroomId)
  const queryClient = useQueryClient()
  const students = useQuery({
    queryKey: qk.students(classroomId),
    queryFn: () => api<Student[]>(`/classrooms/${classroomId}/students`),
    enabled: Number.isInteger(classroomId),
  })
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<Student | null>(null)
  const form = useSubmit()
  const rowAction = useSubmit()
  const { confirm, dialog } = useConfirm()

  const refresh = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: qk.students(classroomId) }),
      // จำนวนนักเรียนบนหน้ารายการห้องต้องอัปเดตตาม
      queryClient.invalidateQueries({ queryKey: qk.terms }),
    ])

  function read(f: FormData) {
    return {
      studentCode: String(f.get('studentCode') ?? ''),
      title: String(f.get('title') ?? ''),
      firstName: String(f.get('firstName') ?? ''),
      lastName: String(f.get('lastName') ?? ''),
      nickname: String(f.get('nickname') ?? ''),
      no: Number(f.get('no')),
    }
  }

  async function create(f: FormData) {
    const v = read(f)
    const bad = firstError(
      validate.studentCode(v.studentCode),
      validate.name(v.firstName, 'ชื่อนักเรียน'),
      validate.name(v.lastName, 'นามสกุลนักเรียน'),
    )
    if (!form.check(bad)) return

    const ok = await form.run(async () => {
      await api(`/classrooms/${classroomId}/students`, { method: 'POST', json: v })
      await refresh()
    })
    if (ok) setAdding(false)
  }

  async function save(f: FormData) {
    if (!editing) return
    const v = read(f)
    const bad = firstError(validate.name(v.firstName, 'ชื่อนักเรียน'), validate.name(v.lastName, 'นามสกุลนักเรียน'))
    if (!form.check(bad)) return

    const ok = await form.run(async () => {
      await api(`/classrooms/${classroomId}/students/${editing.studentId}`, {
        method: 'PATCH',
        json: { title: v.title, firstName: v.firstName, lastName: v.lastName, nickname: v.nickname, no: v.no },
      })
      await refresh()
    })
    if (ok) setEditing(null)
  }

  async function takeOut(s: Student) {
    const ok = await confirm({
      title: 'ย้ายนักเรียนออกจากห้องนี้?',
      description: `${s.firstName} ${s.lastName} (${s.studentCode})`,
      confirmLabel: 'ย้ายออก',
      destructive: true,
    })
    if (!ok) return

    await rowAction.run(async () => {
      await api(`/classrooms/${classroomId}/students/${s.studentId}`, { method: 'DELETE' })
      await refresh()
    })
  }

  async function unlink(s: Student) {
    const ok = await confirm({
      title: 'ยกเลิกการเชื่อมบัญชี Google?',
      description: `${s.firstName} ${s.lastName}${s.googleEmail ? ` · ${s.googleEmail}` : ''}`,
      confirmLabel: 'ยกเลิกการเชื่อม',
      destructive: true,
    })
    if (!ok) return

    await rowAction.run(async () => {
      await api(`/students/${s.studentId}/unlink`, { method: 'POST' })
      await refresh()
    })
  }

  async function relink(s: Student) {
    const ok = await confirm({
      title: 'กู้คืนการเชื่อมบัญชี Google?',
      description: `${s.firstName} ${s.lastName}${s.unlinked?.email ? ` · ${s.unlinked.email}` : ''} · นักเรียนจะเข้าระบบด้วยบัญชีเดิมได้อีกครั้ง`,
      confirmLabel: 'กู้คืน',
    })
    if (!ok) return

    await rowAction.run(async () => {
      await api(`/students/${s.studentId}/relink`, { method: 'POST' })
      await refresh()
    })
  }

  return (
    <>
      <Link to={routes.teacher} className="mb-3 inline-block text-sm text-muted-foreground hover:text-foreground">
        ← ภาคเรียน
      </Link>

      <PageHeader title="นักเรียนในห้อง" />

      <ClassroomTabs classroomId={classroomId} active="students" />

      <TabToolbar>
        <ExportButton classroomId={classroomId} />
        <Button onClick={() => setAdding(true)}>เพิ่มนักเรียน</Button>
      </TabToolbar>

      <FormError message={rowAction.error} />

      <QueryState query={students} empty="ยังไม่มีนักเรียนในห้องนี้">
        {(list) => (
          <Rows>
            {list.map((s) => (
              <Row key={s.studentId}>
                <span className="w-8 shrink-0 text-center text-sm text-muted-foreground">{s.no}</span>

                {/* basis-48: จอแคบให้ปุ่มตกไปบรรทัดใหม่ ไม่บีบชื่อกับอีเมลจนเหลือคำละบรรทัด */}
                <div className="min-w-0 flex-1 basis-48">
                  {/* ไม่ใส่คำนำหน้าในรายการ ชื่อไทยยาวอยู่แล้ว จอ 400px จะโดนตัดจนอ่านนามสกุลไม่ออก */}
                  <p className="truncate font-medium">
                    {s.firstName} {s.lastName}
                    {s.nickname && <span className="font-normal text-muted-foreground"> ({s.nickname})</span>}
                  </p>
                  <Meta>
                    <span>{s.studentCode}</span>
                    <span className="[overflow-wrap:anywhere]">{googleStatus(s)}</span>
                    {s.hasGoogle && s.lastLoginAt && <span>{lastLogin(s.lastLoginAt)}</span>}
                  </Meta>
                </div>

                <RowActions>
                  <Button variant="outline" size="sm" disabled={rowAction.busy} onClick={() => setEditing(s)}>
                    แก้ไข
                  </Button>
                  {s.hasGoogle && (
                    <Button variant="outline" size="sm" disabled={rowAction.busy} onClick={() => unlink(s)}>
                      ยกเลิกการเชื่อม
                    </Button>
                  )}
                  {!s.hasGoogle && s.unlinked && (
                    <Button variant="outline" size="sm" disabled={rowAction.busy} onClick={() => relink(s)}>
                      กู้คืนการเชื่อม
                    </Button>
                  )}
                  <Button variant="destructive" size="sm" disabled={rowAction.busy} onClick={() => takeOut(s)}>
                    ย้ายออก
                  </Button>
                </RowActions>
              </Row>
            ))}
          </Rows>
        )}
      </QueryState>

      <Modal
        open={adding}
        onOpenChange={setAdding}
        title="เพิ่มนักเรียน"
        onSubmit={create}
        submitLabel="เพิ่ม"
        busy={form.busy}
        error={form.error}
      >
        <Field label="รหัสนักเรียน" name="studentCode" inputMode="numeric" autoComplete="off" required />
        <Field label="คำนำหน้า" name="title" placeholder="เด็กหญิง" autoComplete="off" />
        <Field label="ชื่อ" name="firstName" required />
        <Field label="นามสกุล" name="lastName" required />
        <Field label="ชื่อเล่น" name="nickname" autoComplete="off" />
        <Field label="เลขที่ในห้อง" name="no" type="number" min={1} max={999} defaultValue={1} required />
      </Modal>

      {/* key ทำให้ modal สร้างใหม่ทุกครั้งที่เปลี่ยนคน defaultValue จะได้อัปเดตตาม */}
      <Modal
        key={editing?.studentId}
        open={editing !== null}
        onOpenChange={(open) => !open && setEditing(null)}
        title="แก้ไขนักเรียน"
        description={editing ? `รหัสนักเรียน ${editing.studentCode}` : undefined}
        onSubmit={save}
        busy={form.busy}
        error={form.error}
      >
        <Field label="คำนำหน้า" name="title" defaultValue={editing?.title} autoComplete="off" />
        <Field label="ชื่อ" name="firstName" defaultValue={editing?.firstName} required />
        <Field label="นามสกุล" name="lastName" defaultValue={editing?.lastName} required />
        <Field label="ชื่อเล่น" name="nickname" defaultValue={editing?.nickname} autoComplete="off" />
        <Field label="เลขที่ในห้อง" name="no" type="number" min={1} max={999} defaultValue={editing?.no} required />
      </Modal>

      {dialog}
    </>
  )
}
