import { useEffect, useState, type FormEvent, type ReactNode } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { ArrowRight, Boxes, CircleHelp, FileUp, GraduationCap, History, Layers3, Plus, Timer, Trash2, Users } from 'lucide-react'
import { date, localValue, money, num, type Assignment, type Course, type Lab, type Person, type Profile, type Template, type Usage, useAction, useApi, useSession } from './api'
import { Back, Badge, CardTitle, Empty, ErrorBox, Field, Heading, Modal, Pending, Submit, Table, Toast, type Column } from './components'
import { labColumns } from './dashboard'

export type Payload = Record<string, unknown>
export const value = (form: FormData, name: string) => String(form.get(name) ?? '')
export const iso = (form: FormData, name: string) => new Date(value(form, name)).toISOString()
export const future = (hours: number) => localValue(new Date(Date.now() + hours * 3600000))
export const staffRole = (role?: string) => role === 'Administrator' || role === 'Lecturer'

export function DataView<T>({ query, children }: {
  query: { data?: T; isPending: boolean; isError: boolean; error: unknown; refetch: () => unknown }; children: (data: T) => ReactNode
}) {
  if (query.isPending) return <Pending/>
  if (query.isError) return <ErrorBox error={query.error} retry={() => void query.refetch()}/>
  return query.data === undefined ? <Empty/> : children(query.data)
}

export function ActionForm({ path, method, submit, convert, children, onSuccess }: {
  path: string; method?: string; submit: string; convert?: (form: FormData) => unknown;
  children?: ReactNode; onSuccess?: (result: unknown) => void
}) {
  const action = useAction(path, method)
  const [inputError, setInputError] = useState<Error | null>(null)
  async function handle(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const data = new FormData(e.currentTarget)
    let body: unknown
    try {
      body = convert ? convert(data) : Object.fromEntries(data)
      setInputError(null)
    } catch {
      setInputError(new Error('Kiểm tra định dạng các trường trước khi gửi.'))
      return
    }
    try {
      const result = await action.mutateAsync(body)
      onSuccess?.(result)
    } catch { /* server error is presented below */ }
  }
  return <form className="form" onSubmit={handle}>{children}{inputError && <ErrorBox error={inputError}/>}
    {action.isError && <ErrorBox error={action.error}/>}
    <div className="form-actions"><Submit busy={action.isPending}>{submit}</Submit></div></form>
}

export function Edit({ title, trigger, path, method, submit = 'Lưu', convert, children, note, onSaved }: {
  title: string; trigger: ReactNode; path: string; method?: string; submit?: string;
  convert?: (form: FormData) => unknown; children?: ReactNode; note?: string; onSaved?: (result: unknown) => string | void
}) {
  const [open, setOpen] = useState(false)
  const [toast, setToast] = useState('')
  return <><Modal open={open} setOpen={setOpen} title={title} trigger={trigger} description={note}>
    <ActionForm path={path} method={method} submit={submit} convert={convert} onSuccess={result => {
      setOpen(false); setToast(onSaved?.(result) || 'Đã lưu thay đổi.')
    }}>{children}</ActionForm>
  </Modal>{toast && <Toast message={toast} close={() => setToast('')}/>}</>
}

function CourseFields({ course }: { course?: Partial<Course> }) {
  const admin = useSession()?.user.role === 'Administrator'
  const accounts = useApi<Person[]>('/accounts', undefined, admin)
  return <>
    <div className="form-grid"><Field label="Mã lớp"><input name="id" required defaultValue={course?.id} readOnly={!!course?.id} pattern="[a-z0-9][a-z0-9-]{0,22}[a-z0-9]" placeholder="cloud-class-04" /></Field>
      <Field label="Học kỳ"><input name="semester" required defaultValue={course?.semester ?? '2026–2027'} maxLength={40} /></Field></div>
    <Field label="Tên lớp"><input name="name" required defaultValue={course?.name} maxLength={120} /></Field>
    <Field label="Mô tả"><textarea name="description" defaultValue={course?.description} maxLength={1000}/></Field>
    {admin && <Field label="Giảng viên"><select name="lecturerId" defaultValue={course?.lecturerId ?? ''} required>
      <option value="">Chọn giảng viên</option>{accounts.data?.filter(u => u.role === 'Lecturer' && u.enabled).map(u => <option key={u.id} value={u.id}>{u.name}</option>)}
    </select></Field>}
  </>
}
const coursePayload = (form: FormData) => ({ ...Object.fromEntries(form), lecturerId: form.get('lecturerId') || null })

export function Classes() {
  const query = useApi<Course[]>('/classes')
  const staff = staffRole(useSession()?.user.role)
  const columns: Column<Course>[] = [
    { key: 'name', title: 'Lớp học', sort: c => c.name, render: c => <Link className="namespace" to={'/app/classes/' + c.id}><span className="table-icon"><GraduationCap size={16}/></span><span><b>{c.name}</b><small>{c.id}</small></span></Link> },
    { key: 'semester', title: 'Học kỳ', sort: c => c.semester, render: c => c.semester },
    { key: 'students', title: 'Sinh viên', sort: c => c.students, render: c => c.students },
    { key: 'assignments', title: 'Bài thực hành', sort: c => c.assignments, render: c => c.assignments },
    { key: 'view', title: '', render: c => <Link className="icon-btn" aria-label={'Mở ' + c.name} to={'/app/classes/' + c.id}><ArrowRight size={16}/></Link> },
  ]
  return <div className="page"><Heading title="Lớp học" subtitle="Danh sách lớp và bài thực hành trong học kỳ.">
    {staff && <Edit title="Tạo lớp học" trigger={<button className="btn primary"><Plus size={17}/> Tạo lớp</button>} path="/classes" convert={coursePayload}><CourseFields/></Edit>}
    </Heading><section className="surface"><DataView query={query}>{rows =>
      <Table rows={rows} keyOf={c => c.id} columns={columns} filter={c => c.name + ' ' + c.id + ' ' + c.semester}/>}</DataView></section></div>
}

export function ClassDetail() {
  const { id } = useParams()
  const role = useSession()?.user.role
  const staff = staffRole(role)
  const query = useApi<{ class: Course; students: Person[]; assignments: Assignment[] }>('/classes/' + id)
  const users = useApi<Person[]>(role === 'Administrator' ? '/accounts' : '/students', undefined, staff)
  const [memberId, setMemberId] = useState('')
  return <div className="page"><Back to="/app/classes">Lớp học</Back><DataView query={query}>{detail => <>
    <Heading title={detail.class.name} subtitle={detail.class.id + ' · ' + detail.class.semester}>
      {staff && <Edit title="Cập nhật lớp học" trigger={<button className="btn secondary">Sửa lớp</button>} path={'/classes/' + id} method="PUT" convert={coursePayload}><CourseFields course={detail.class}/></Edit>}
      {staff && <Link className="btn primary" to={'/app/provision?classId=' + id}><Plus size={17}/> Cấp phát</Link>}
    </Heading>
    {detail.class.description && <p className="summary-note">{detail.class.description}</p>}
    <section className="surface section-space"><CardTitle title="Bài thực hành" detail={detail.assignments.length + ' bài'}>
      {staff && <AssignmentEdit classId={id!}/>}</CardTitle>
      <Table rows={detail.assignments} keyOf={a => a.id} columns={assignmentColumns} summary/>
    </section>
    {staff && <section className="surface"><CardTitle title="Sinh viên trong lớp" detail={detail.students.length + ' thành viên'}>
      <div className="heading-actions">
        <Edit title="Thêm sinh viên" path={'/classes/' + id + '/students'} trigger={<button className="btn secondary"><Users size={16}/> Thêm sinh viên</button>}
          note="Tìm theo mã sinh viên hoặc chọn tài khoản đã thấy trong danh sách quản lý." convert={form => ({ studentId: value(form, 'studentId') })} submit="Thêm vào lớp">
          <Field label="Tài khoản sinh viên"><select name="studentId" value={memberId} onChange={e => setMemberId(e.target.value)} required>
            <option value="">Chọn sinh viên</option>{users.data?.filter(u => u.role === 'Student' && !detail.students.some(s => s.id === u.id))
              .map(u => <option key={u.id} value={u.id}>{u.studentRef} · {u.name}</option>)}</select></Field>
        </Edit>
        <Edit title="Nhập danh sách sinh viên" trigger={<button className="btn secondary"><FileUp size={16}/> Nhập danh sách</button>}
          path={'/classes/' + id + '/students/import'} convert={form => form} submit="Nhập dữ liệu"
          note="Dùng CSV UTF-8 hoặc XLSX có ba cột email, name, studentRef. Quản trị viên kích hoạt tài khoản mới."
          onSaved={result => 'Đã thêm ' + (result as { added: number }).added + ' sinh viên.'}>
          <Field label="Tệp danh sách"><input type="file" accept=".csv,.xlsx" name="file" required/></Field></Edit>
      </div>
    </CardTitle><PeopleTable rows={detail.students}/></section>}
  </>}</DataView></div>
}

export function PeopleTable({ rows, action }: { rows: Person[]; action?: (person: Person) => ReactNode }) {
  const columns: Column<Person>[] = [
    { key: 'name', title: 'Tên', sort: p => p.name, render: p => <span className="table-person"><span className="avatar">{p.name.slice(0, 1)}</span><span><b>{p.name}</b><small>{p.email}</small></span></span> },
    { key: 'reference', title: 'Mã định danh', sort: p => p.studentRef, render: p => <code>{p.studentRef}</code> },
    { key: 'active', title: 'Trạng thái', render: p => <Badge value={p.enabled ? 'Ready' : 'Pending'} label={p.enabled ? 'Đã kích hoạt' : 'Chờ kích hoạt'}/> },
  ]
  if (action) columns.push({ key: 'action', title: 'Thao tác', render: action })
  return <Table rows={rows} columns={columns} keyOf={p => p.id} filter={p => [p.name, p.email, p.studentRef].join(' ')} />
}

export function Students() {
  const query = useApi<Person[]>('/students')
  return <div className="page"><Heading title="Sinh viên" subtitle="Danh sách tài khoản và mã định danh sinh viên."/>
    <section className="surface"><DataView query={query}>{rows => <PeopleTable rows={rows}/>}</DataView></section></div>
}

const assignmentColumns: Column<Assignment>[] = [
  { key: 'name', title: 'Bài thực hành', sort: a => a.name, render: a => <Link className="text-link" to={'/app/templates?template=' + a.templateId}>{a.name}</Link> },
  { key: 'class', title: 'Lớp học', sort: a => a.classId, render: a => <Link to={'/app/classes/' + a.classId}>{a.classId}</Link> },
  { key: 'profile', title: 'Hạn mức', render: a => a.profileId },
  { key: 'start', title: 'Bắt đầu', sort: a => a.startsAt, render: a => date(a.startsAt) },
  { key: 'end', title: 'Kết thúc', sort: a => a.endsAt, render: a => date(a.endsAt) },
]

function AssignmentEdit({ classId }: { classId: string }) {
  const templates = useApi<Template[]>('/templates')
  const profiles = useApi<Profile[]>('/profiles')
  return <Edit path={'/classes/' + classId + '/assignments'} title="Tạo bài thực hành" trigger={<button className="btn primary"><Plus size={16}/> Tạo bài</button>}
    convert={form => ({ ...Object.fromEntries(form), startsAt: iso(form, 'startsAt'), endsAt: iso(form, 'endsAt') })}>
      <Field label="Tên bài"><input name="name" required maxLength={120}/></Field>
      <div className="form-grid"><Field label="Lab Template"><select name="templateId" required>
        {templates.data?.filter(t => t.enabled).map(t => <option key={t.id} value={t.id}>{t.name}</option>)}</select></Field>
        <Field label="Hồ sơ hạn mức"><select name="profileId" required>{profiles.data?.map(t =>
          <option key={t.id} value={t.id}>{t.name} · {t.cpu}m / {t.memory}Mi</option>)}</select></Field></div>
      <div className="form-grid"><Field label="Bắt đầu"><input type="datetime-local" name="startsAt" defaultValue={future(-0.05)} required/></Field>
        <Field label="Kết thúc"><input type="datetime-local" name="endsAt" defaultValue={future(2)} required/></Field></div>
      <Field label="Lưu giữ dữ liệu"><select name="retention"><option value="Delete">Xóa khi thu hồi</option><option value="Retain">Sao lưu và lưu giữ</option></select></Field>
  </Edit>
}

export function Assignments() {
  const query = useApi<Assignment[]>('/assignments')
  return <div className="page"><Heading title="Bài thực hành" subtitle="Xem lịch, mẫu bài và hồ sơ tài nguyên."><Link className="btn secondary" to="/app/classes">Mở lớp học <ArrowRight size={16}/></Link></Heading>
    <section className="surface"><DataView query={query}>{rows => <Table rows={rows} columns={assignmentColumns} keyOf={a => a.id} filter={a => a.name + ' ' + a.classId}/>}</DataView></section></div>
}

export function Templates() {
  const query = useApi<Template[]>('/templates')
  const admin = useSession()?.user.role === 'Administrator'
  const [params, setParams] = useSearchParams()
  const active = params.get('template')
  return <div className="page"><Heading title="Lab Template" subtitle="Mẫu bài, tài nguyên sử dụng và tiêu chí hoàn thành."/>
    <DataView query={query}>{rows => <div className="template-grid">{rows.map(t => <article className={'surface template-card' + (active === t.id ? ' highlighted' : '')} key={t.id}>
      <span className="metric-icon blue"><Layers3 size={20}/></span><h2>{t.name}</h2><p>{t.description}</p>
      {active === t.id ? <div className="instructions"><h3>Hướng dẫn</h3><p>{t.instructions}</p><h3>Tiêu chí hoàn thành</h3><p>{t.criteria}</p></div> : null}
      <div className="heading-actions"><button className="btn secondary" onClick={() => setParams(active === t.id ? {} : { template: t.id })}>{active === t.id ? 'Thu gọn' : 'Xem hướng dẫn'}</button>
        {admin && <Edit title="Cập nhật Lab Template" path={'/templates/' + t.id} method="PUT" trigger={<button className="btn secondary">Sửa mẫu</button>}
          convert={f => ({ ...Object.fromEntries(f), enabled: f.get('enabled') === 'on' })}>
          <Field label="Tên mẫu"><input name="name" defaultValue={t.name} required maxLength={120}/></Field>
          <Field label="Mô tả"><input name="description" defaultValue={t.description} required maxLength={300}/></Field>
          <Field label="Hướng dẫn"><textarea name="instructions" defaultValue={t.instructions} maxLength={3000}/></Field>
          <Field label="Tiêu chí hoàn thành"><textarea name="criteria" defaultValue={t.criteria} maxLength={2000}/></Field>
          <label className="check"><input name="enabled" type="checkbox" defaultChecked={t.enabled}/> Cho phép chọn mẫu</label>
        </Edit>}
      </div>
    </article>)}</div>}</DataView></div>
}

export function Provision() {
  const classes = useApi<Course[]>('/classes')
  const [params] = useSearchParams()
  const [classId, setClass] = useState(params.get('classId') ?? '')
  const detail = useApi<{ class: Course; students: Person[]; assignments: Assignment[] }>('/classes/' + classId, undefined, !!classId)
  const actual = useApi<Lab[]>('/environments?classId=' + encodeURIComponent(classId), 8000, !!classId)
  const [all, setAll] = useState(true)
  const [assignmentId, setAssignment] = useState('')
  const [selected, setSelected] = useState<string[]>([])
  const [toast, setToast] = useState('')
  const [requestKey, setRequestKey] = useState(() => crypto.randomUUID())
  const already = new Set(actual.data?.filter(l => l.lifecycle !== 'Retired').map(l => l.studentId))
  const eligible = detail.data?.students.filter(s => s.enabled && !already.has(s.id)) ?? []
  function changeClass(id: string) { setClass(id); setAssignment(''); setSelected([]); setRequestKey(crypto.randomUUID()) }
  return <div className="page"><Heading title="Cấp phát môi trường" subtitle="Tạo Namespace theo lớp và bài thực hành đã cấu hình."/>
    <div className="two-columns"><section className="surface padded"><CardTitle title="Phạm vi cấp phát" detail="Từ 1 đến 50 sinh viên đã kích hoạt."/>
      <div className="form"><Field label="Lớp học"><select value={classId} onChange={e => changeClass(e.target.value)}>
        <option value="">Chọn lớp</option>{classes.data?.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select></Field>
        <Field label="Bài thực hành"><select disabled={!classId} value={assignmentId} onChange={e => { setAssignment(e.target.value); setRequestKey(crypto.randomUUID()) }}>
          <option value="">Chọn bài</option>{detail.data?.assignments.filter(a => Date.parse(a.startsAt) <= Date.now() && Date.parse(a.endsAt) > Date.now())
            .map(a => <option key={a.id} value={a.id}>{a.name}</option>)}</select></Field>
        <label className="check"><input type="checkbox" checked={all} onChange={e => { setAll(e.target.checked); setRequestKey(crypto.randomUUID()) }}/> Cấp phát cho cả lớp</label>
        {!all && <fieldset className="selection"><legend>Sinh viên còn trống môi trường</legend>
          {eligible.map(s => <label className="check" key={s.id}><input type="checkbox" checked={selected.includes(s.id)} onChange={() => {
            setSelected(before => before.includes(s.id) ? before.filter(id => id !== s.id) : [...before, s.id]); setRequestKey(crypto.randomUUID())
          }}/>{s.studentRef} · {s.name}</label>)}
          {classId && eligible.length === 0 && <Empty text="Không có sinh viên phù hợp."/>}
        </fieldset>}
        {detail.isError && classId && <ErrorBox error={detail.error}/>}
      </div>
    </section><section className="surface padded"><CardTitle title="Xác nhận yêu cầu"/><dl className="fact-list">
      <div><dt>Lớp</dt><dd>{detail.data?.class.name ?? '—'}</dd></div>
      <div><dt>Bài thực hành</dt><dd>{detail.data?.assignments.find(a => a.id === assignmentId)?.name ?? '—'}</dd></div>
      <div><dt>Môi trường dự kiến</dt><dd>{all ? eligible.length : selected.length}</dd></div>
      <div><dt>Kiểm tra trùng</dt><dd>{already.size} sinh viên có môi trường</dd></div>
    </dl>{classId && assignmentId && (all ? eligible.length : selected.length) > 0 &&
      <Edit path={'/classes/' + classId + '/provision'} title="Xác nhận cấp phát" note="Hệ thống kiểm tra lại thành viên và ghi yêu cầu trước khi bắt đầu." submit="Gửi yêu cầu"
        trigger={<button className="btn primary"><Boxes size={17}/> Cấp phát</button>}
        convert={() => ({ assignmentId, wholeClass: all, studentIds: all ? [] : selected, idempotencyKey: requestKey })}
        onSaved={() => { setToast('Đã đưa yêu cầu cấp phát vào hàng đợi.'); setSelected([]); setRequestKey(crypto.randomUUID()); return 'Đã gửi yêu cầu.' }}/>}
      {toast && <Link className="text-link block-link" to="/app/environments">{toast} <ArrowRight size={16}/></Link>}
    </section></div>
  </div>
}

export function Environments() {
  const [params, setParams] = useSearchParams()
  const query = useApi<Lab[]>('/environments' + (params.size ? '?' + params.toString() : ''), 8000)
  const staff = staffRole(useSession()?.user.role)
  return <div className="page"><Heading title="Môi trường thực hành" subtitle={params.has('expiring') ? 'Môi trường sắp hết hạn trong 24 giờ tới.' : 'Namespace, tiến độ và thời hạn truy cập Kubernetes.'}>
    {staff && <Link className="btn primary" to="/app/provision"><Plus size={16}/> Cấp phát môi trường</Link>}</Heading>
    <section className="surface"><DataView query={query}>{rows => <Table rows={rows} columns={labColumns} keyOf={l => l.id}
      filter={l => [l.namespace, l.studentRef, l.classId, l.status].join(' ')}
      actions={<select aria-label="Trạng thái" value={params.get('status') ?? ''} onChange={e => setParams(e.target.value ? { status: e.target.value } : {})}>
        <option value="">Tất cả trạng thái</option><option value="Ready">Đang hoạt động</option><option value="Provisioning">Đang cấp phát</option>
        <option value="Pending">Chờ cấp phát</option><option value="Expired">Đang thu hồi</option><option value="Retired">Đã thu hồi</option><option value="Failed">Gặp lỗi</option>
      </select>}/>}</DataView></section></div>
}

export function EnvironmentDetail() {
  const { id } = useParams()
  const query = useApi<{ lab: Lab; template: Template; usage: Usage[]; events: { id: number; at: string; step: string; detail?: string }[]; accessGuide?: string }>('/environments/' + id, 8000)
  const role = useSession()?.user.role
  const staff = staffRole(role)
  return <div className="page"><Back to="/app/environments">Môi trường thực hành</Back><DataView query={query}>{({ lab, template, usage, events, accessGuide }) => <>
    <Heading title={lab.namespace} subtitle={template.name + ' · ' + lab.classId}>
      <Badge value={lab.status}/>
      {lab.status === 'Ready' && <Edit title={staff ? 'Gia hạn môi trường' : 'Yêu cầu gia hạn'} path={'/environments/' + id + (staff ? '/extend' : '/extensions')} submit="Gửi yêu cầu"
        trigger={<button className="btn primary"><Timer size={16}/> {staff ? 'Gia hạn' : 'Xin gia hạn'}</button>} convert={f => ({ newExpiry: iso(f, 'newExpiry'), reason: value(f, 'reason') })}>
        <Field label="Thời điểm đề nghị"><input name="newExpiry" type="datetime-local" required defaultValue={localValue(new Date(Date.parse(lab.expiresAt) + 3600000))}/></Field>
        <Field label="Lý do"><textarea name="reason" minLength={4} maxLength={600} required/></Field>
      </Edit>}
      {staff && lab.status === 'Ready' && <Edit title="Thu hồi môi trường" note="Yêu cầu sẽ bắt đầu thu quyền. Hệ thống kiểm kê trước khi xóa."
        path={'/environments/' + id + '/retire'} submit="Xác nhận thu hồi" convert={() => undefined}
        trigger={<button className="btn danger"><Trash2 size={16}/> Thu hồi</button>}/>}
      {role === 'Administrator' && ((lab.lifecycle === 'Retiring' && lab.retention === 'Retain') ||
        (lab.lifecycle === 'Purging' && lab.mode === 'Aws')) &&
        <Edit title="Ghi bằng chứng kiểm kê" path={'/environments/' + id + '/evidence/' + (lab.lifecycle === 'Retiring' ? 'retention' : 'cloud')}
          trigger={<button className="btn secondary">Ghi bằng chứng</button>}><Field label="Tham chiếu biên bản"><textarea name="reference" minLength={10} maxLength={1500} required/></Field></Edit>}
    </Heading>
    {lab.lastError && <ErrorBox error={new Error(lab.lastError)}/>}
    <div className="two-columns">
      <section className="surface padded"><CardTitle title="Thông tin môi trường" /><dl className="fact-list">
        <div><dt>LabId</dt><dd><code>{lab.id}</code></dd></div><div><dt>Sinh viên</dt><dd>{lab.studentRef}</dd></div>
        <div><dt>Vòng đời</dt><dd><Badge value={lab.lifecycle}/></dd></div><div><dt>Đồng bộ</dt><dd>{lab.syncStatus ?? '—'} / {lab.healthStatus ?? '—'}</dd></div>
        <div><dt>Hết hạn</dt><dd>{date(lab.expiresAt)}</dd></div>
        {lab.status === 'Ready' && <div><dt>Thời gian còn lại</dt><dd><Remaining expiresAt={lab.expiresAt}/></dd></div>}
        <div><dt>Sẵn sàng</dt><dd>{date(lab.provisionedAt)}</dd></div>
        <div><dt>Thu hồi</dt><dd>{date(lab.retiredAt)}</dd></div><div><dt>Chi phí ước tính</dt><dd>{money(lab.estimatedCost)}</dd></div>
      </dl></section>
      <section className="surface padded"><CardTitle title="Tài nguyên và hướng dẫn"/><dl className="fact-list">
        <div><dt>CPU / RAM hiện tại</dt><dd>{num(usage.at(-1)?.cpuMilli)} mCPU / {num(usage.at(-1)?.memoryMiB)} MiB</dd></div>
        <div><dt>Hạn mức CPU / RAM</dt><dd>{lab.cpu} mCPU / {lab.memory} MiB</dd></div>
        <div><dt>Lưu trữ / Pod</dt><dd>{lab.storage} MiB / {lab.pods} Pod</dd></div><div><dt>Chính sách dữ liệu</dt><dd>{lab.retention}</dd></div>
      </dl><p>{template.instructions}</p><p className="muted">{template.criteria}</p>
      {accessGuide && <div className="summary-note"><CircleHelp size={16}/><span>{accessGuide} <code>{lab.identityRef}</code></span></div>}
      {lab.inventory && <details className="inventory"><summary>Kiểm kê tài nguyên</summary><pre>{lab.inventory}</pre></details>}</section>
    </div>
    <section className="surface section-space"><CardTitle title="Lịch sử vòng đời"><History size={18}/></CardTitle>
      <Table rows={events} keyOf={e => e.id} columns={[
        { key: 'at', title: 'Thời điểm', sort: e => e.at, render: e => date(e.at) },
        { key: 'step', title: 'Mốc xử lý', render: e => e.step },
        { key: 'detail', title: 'Chi tiết', render: e => <span className="truncate-cell">{e.detail ?? '—'}</span> },
      ]}/></section>
  </>}</DataView></div>
}

function Remaining({ expiresAt }: { expiresAt: string }) {
  const [now, setNow] = useState(Date.now)
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000)
    return () => window.clearInterval(timer)
  }, [])
  const seconds = Math.max(0, Math.ceil((Date.parse(expiresAt) - now) / 1000))
  if (!seconds) return <>Đã đến hạn</>
  const days = Math.floor(seconds / 86400)
  const hours = Math.floor(seconds / 3600) % 24
  const minutes = Math.floor(seconds / 60) % 60
  return <>{days > 0 ? days + ' ngày ' : ''}{hours > 0 ? hours + ' giờ ' : ''}{minutes} phút {seconds % 60} giây</>
}

export function Extensions() {
  const staff = staffRole(useSession()?.user.role)
  const request = useApi<{ id: string; labId: string; requestedAt: string; newExpiry: string; status: string; reason: string }[]>('/extensions', 10000)
  return <div className="page"><Heading title="Yêu cầu gia hạn" subtitle="Theo dõi đề nghị và trạng thái xử lý."/>
    <section className="surface"><DataView query={request}>{rows => <Table rows={rows} keyOf={r => r.id} filter={r => r.reason + ' ' + r.status} columns={[
      { key: 'lab', title: 'Môi trường', render: r => <Link className="text-link" to={'/app/environments/' + r.labId}>{r.labId.slice(0, 8)}</Link> },
      { key: 'reason', title: 'Lý do', render: r => r.reason },
      { key: 'asked', title: 'Đề nghị lúc', sort: r => r.requestedAt, render: r => date(r.requestedAt) },
      { key: 'expiry', title: 'Thời hạn mới', sort: r => r.newExpiry, render: r => date(r.newExpiry) },
      { key: 'status', title: 'Trạng thái', render: r => <Badge value={r.status} label={r.status === 'Pending' ? 'Chờ duyệt' : undefined}/> },
      { key: 'review', title: 'Xử lý', render: r => staff && r.status === 'Pending' ? <Edit title="Xử lý gia hạn" path={'/extensions/' + r.id + '/review'}
        submit="Xác nhận" trigger={<button className="btn secondary">Xem xét</button>} convert={f => ({ approve: f.get('approve') === 'yes' })}>
        <Field label="Quyết định"><select name="approve"><option value="yes">Phê duyệt</option><option value="no">Từ chối</option></select></Field>
      </Edit> : '—' },
    ]}/>}</DataView></section></div>
}
