import { useState } from 'react'
import { Activity, ArrowDownToLine, ExternalLink, GitPullRequest, Plus, Server } from 'lucide-react'
import { Link } from 'react-router-dom'
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { date, download, money, num, type Audit, type Course, type Lab, type Person, type Profile, type Usage, useApi, useSession } from './api'
import { Badge, CardTitle, Empty, ErrorBox, Field, Heading, roles, Table, Toast } from './components'
import { auditLabel } from './dashboard'
import { ActionForm, DataView, Edit, future, iso, PeopleTable, value } from './management'

function Exports({ url, label }: { url: string; label: string }) {
  const [error, setError] = useState<unknown>()
  async function save(format: string) {
    setError(undefined)
    const path = url + (url.includes('?') ? '&' : '?') + 'format=' + format
    try { await download(path, label + '.' + format) } catch (error) { setError(error) }
  }
  return <div className="export-actions"><div className="heading-actions">{['csv', 'xlsx'].map(format =>
    <button key={format} className="btn secondary" onClick={() => void save(format)}><ArrowDownToLine size={15}/>{format.toUpperCase()}</button>)}</div>
    {error != null && <ErrorBox error={error}/>}</div>
}

export function Resources() {
  const query = useApi<{ rows: Usage[]; updatedAt?: string; stale: boolean; source: string }>('/resources', 12000)
  const labs = useApi<Lab[]>('/environments')
  const admin = useSession()?.user.role === 'Administrator'
  const nodes = useApi<{ name: string; status: string }[]>('/nodes', 30000, admin)
  const names = new Map(labs.data?.map(lab => [lab.id, lab.namespace]))
  return <div className="page"><Heading title="Giám sát tài nguyên" subtitle="CPU, RAM, Pod và lưu trữ theo Namespace."/>
    {admin && <section className="surface section-space"><CardTitle title="Trạng thái cụm"><Server size={17}/></CardTitle>
      <DataView query={nodes}>{rows => <Table rows={rows} summary keyOf={n => n.name} columns={[
        { key: 'name', title: 'Node', render: n => n.name }, { key: 'status', title: 'Trạng thái', render: n => <Badge value={n.status}/> },
      ]}/>}</DataView></section>}
    <section className="surface"><DataView query={query}>{data => <>
      <CardTitle title="Mẫu sử dụng trong 24 giờ" detail={'Nguồn ' + data.source + ' · Cập nhật ' + date(data.updatedAt)}><Activity size={18}/></CardTitle>
      {data.stale && <p className="summary-note">Nguồn giám sát chưa có bản cập nhật gần đây.</p>}
      <Table rows={data.rows} keyOf={u => u.id} filter={u => names.get(u.labId) ?? u.labId} columns={[
        { key: 'namespace', title: 'Namespace', render: u => <Link className="text-link" to={'/app/environments/' + u.labId}>{names.get(u.labId) ?? u.labId}</Link> },
        { key: 'at', title: 'Thời điểm', sort: u => u.at, render: u => date(u.at) },
        { key: 'cpu', title: 'CPU mCPU', sort: u => u.cpuMilli ?? -1, render: u => [u.cpuMilli, u.cpuRequestMilli, u.cpuLimitMilli].map(num).join(' / ') },
        { key: 'mem', title: 'RAM MiB', sort: u => u.memoryMiB ?? -1, render: u => [u.memoryMiB, u.memoryRequestMiB, u.memoryLimitMiB].map(num).join(' / ') },
        { key: 'pod', title: 'Pod đang chạy', render: u => [num(u.pods), u.podStatus].filter(Boolean).join(' · ') },
        { key: 'storage', title: 'Lưu trữ MiB', render: u => num(u.storageMiB) },
      ]}/></>}</DataView></section>
  </div>
}

type Cost = { id: number; labId?: string; scope: string; source: string; from: string; to: string; total: number; cpuCost: number; memoryCost: number; storageCost: number; providerCost?: number; matchKey?: string }
export function Costs() {
  const [range, setRange] = useState({ from: '', to: '', classId: '' })
  const [importText, setImportText] = useState('')
  const session = useSession()
  const classes = useApi<Course[]>('/classes')
  const params = new URLSearchParams(Object.entries(range).filter(([, text]) => text).map(([key, text]) =>
    [key, key === 'classId' ? text : new Date(text).toISOString()]))
  const query = useApi<Cost[]>('/costs?' + params, 30000)
  return <div className="page"><Heading title="Chi phí" subtitle="Chi phí ước tính theo Namespace, cửa sổ UTC và nguồn dữ liệu.">
    {session?.mode === 'Aws' && session.user.role === 'Administrator' && <Edit title="Nhập CUR 2.0 đã chuẩn hóa" path="/costs/cur" submit="Nhập dữ liệu"
      trigger={<button className="btn primary"><Plus size={15}/> Nhập CUR</button>} convert={() => JSON.parse(importText)}>
      <Field label="Mảng JSON với scope, from, to, amount, matchKey"><textarea required rows={7} value={importText} onChange={e => setImportText(e.target.value)}/></Field>
    </Edit>}
    <Exports url={'/costs/export?' + params} label="cloudlab-costs"/>
  </Heading><section className="surface"><CardTitle title="Bản ghi phân bổ" detail={session?.mode === 'Demo' ? 'Dữ liệu mô phỏng · USD' : 'USD · OpenCost ước tính và AWS CUR khi có dữ liệu'}/>
    <div className="range-fields"><Field label="Từ thời điểm"><input type="datetime-local" value={range.from} onChange={e => setRange({ ...range, from: e.target.value })}/></Field>
      <Field label="Đến thời điểm"><input type="datetime-local" value={range.to} onChange={e => setRange({ ...range, to: e.target.value })}/></Field>
      <Field label="Lớp học"><select value={range.classId} onChange={e => setRange({ ...range, classId: e.target.value })}><option value="">Tất cả lớp</option>
        {classes.data?.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select></Field></div>
    <DataView query={query}>{rows => <Table rows={rows} keyOf={c => c.id} filter={c => c.scope + ' ' + c.source} columns={[
      { key: 'scope', title: 'Phạm vi', sort: c => c.scope, render: c => c.labId ? <Link className="text-link" to={'/app/environments/' + c.labId}>{c.scope}</Link> : c.scope },
      { key: 'from', title: 'Cửa sổ', sort: c => c.from, render: c => <span>{date(c.from)}<small className="subcell">đến {date(c.to)}</small></span> },
      { key: 'source', title: 'Nguồn', render: c => ({ SIMULATED: 'Mô phỏng', OPENCOST_ESTIMATE: 'OpenCost ước tính', AWS_CUR_2_0: 'AWS CUR 2.0' })[c.source] ?? c.source },
      { key: 'parts', title: 'CPU / RAM / lưu trữ', render: c => c.source === 'AWS_CUR_2_0' ? '—' : [c.cpuCost, c.memoryCost, c.storageCost].map(money).join(' / ') },
      { key: 'total', title: 'Tổng USD', sort: c => c.total, render: c => <b>{money(c.total)}</b> },
    ]}/>}</DataView></section></div>
}

export function AuditPage() {
  const query = useApi<Audit[]>('/audit', 10000)
  return <div className="page"><Heading title="Nhật ký hoạt động" subtitle="Các thao tác thay đổi lớp học, quyền truy cập và môi trường."/>
    <section className="surface"><DataView query={query}>{rows => <Table rows={rows} keyOf={a => a.id} filter={a => a.action + ' ' + a.target + ' ' + (a.classId ?? '')} columns={[
      { key: 'at', title: 'Thời điểm', sort: a => a.at, render: a => date(a.at) },
      { key: 'action', title: 'Hoạt động', sort: a => a.action, render: a => auditLabel(a.action) },
      { key: 'class', title: 'Lớp', render: a => a.classId ?? '—' },
      { key: 'target', title: 'Đối tượng', render: a => <code>{a.target}</code> },
    ]}/>}</DataView></section></div>
}

type Operation = { id: string; classId: string; labIds: string[]; kind: string; status: string; createdAt: string; finishedAt?: string; commitSha?: string; pullRequestUrl?: string; pullRequestNumber?: number; workflowUrl?: string; workflowStatus?: string; lastError?: string; retries: number }
export function GitOps() {
  const query = useApi<Operation[]>('/gitops', 6000)
  const admin = useSession()?.user.role === 'Administrator'
  const settings = useApi<{ argo?: string }>('/settings', undefined, admin)
  const labs = useApi<Lab[]>('/environments', 6000)
  const status = new Map(labs.data?.map(l => [l.id, [l.syncStatus, l.healthStatus].filter(Boolean).join(' / ')]))
  return <div className="page"><Heading title="GitOps Pipeline" subtitle="Đối soát Pull Request, Git SHA, kiểm tra CI và đồng bộ."/>
    <section className="surface"><DataView query={query}>{rows => <Table rows={rows} keyOf={o => o.id} filter={o => [o.classId,o.status,o.kind,o.commitSha].join(' ')} columns={[
      { key: 'op', title: 'Tác vụ', sort: o => o.kind, render: o => <span><b>{o.kind}</b><small className="subcell">{o.classId} · {o.labIds.length} lab</small></span> },
      { key: 'pr', title: 'GitHub', render: o => o.pullRequestUrl ? <a className="text-link" href={o.pullRequestUrl} target="_blank" rel="noreferrer"><GitPullRequest size={15}/> #{o.pullRequestNumber}<ExternalLink size={12}/></a> : '—' },
      { key: 'sha', title: 'Commit SHA', render: o => <code title={o.commitSha}>{o.commitSha?.slice(0, 10) ?? '—'}</code> },
      { key: 'ci', title: 'Workflow / Sync', render: o => <span>{o.workflowUrl ? <a href={o.workflowUrl} className="text-link" target="_blank" rel="noreferrer">{o.workflowStatus}<ExternalLink size={12}/></a> : o.workflowStatus ?? '—'}
        <small className="subcell">{[...new Set(o.labIds.map(id => status.get(id)).filter(Boolean))].join(' · ') || '—'}</small>
        {settings.data?.argo && <a className="text-link" href={settings.data.argo.replace(/\/$/, '') + '/applications/cloudlab-' + o.classId} target="_blank" rel="noreferrer">Argo CD <ExternalLink size={12}/></a>}</span> },
      { key: 'created', title: 'Thời gian', sort: o => o.createdAt, render: o => <span>{date(o.createdAt)}<small className="subcell">{o.finishedAt ? num((Date.parse(o.finishedAt) - Date.parse(o.createdAt)) / 1000) + ' giây' : '—'}</small></span> },
      { key: 'status', title: 'Trạng thái', sort: o => o.status, render: o => <div><Badge value={o.status}/>{o.lastError && <small className="subcell truncate-cell" title={o.lastError}>{o.lastError}</small>}</div> },
      { key: 'retry', title: 'Thao tác', render: o => o.status === 'Failed' ? <Edit title="Thử lại tác vụ" path={'/gitops/' + o.id + '/retry'} submit="Thử lại"
        note={'Đã thử ' + o.retries + ' lần. Tiếp tục từ trạng thái hiện tại.'} convert={() => undefined}
        trigger={<button className="btn secondary">Thử lại</button>}/> : '—' },
    ]}/>}</DataView></section></div>
}

type Run = { id: string; classId: string; batchSize: number; method: string; source: string; repetition: number; configRef: string; startedAt: string }
type Metric = { id: number; labId?: string; key: string; unit: string; value: number }
export function Research() {
  const query = useApi<Run[]>('/research/runs', 15000)
  const classes = useApi<Course[]>('/classes')
  const [selection, setSelection] = useState('')
  const metrics = useApi<Metric[]>('/research/runs/' + selection + '/metrics', 10000, !!selection)
  const [rq, setRq] = useState('RQ1')
  const descriptions: Record<string, string> = { RQ1: 'Thời gian và công sức cấp phát', RQ2: 'Quy mô 10, 30, 50 sinh viên',
    RQ3: 'Thu quyền, kiểm kê và tồn dư', RQ4: 'Hạn mức và cách ly', RQ5: 'Bao phủ và đối chiếu chi phí' }
  const data = metrics.data?.filter(m => m.key.toUpperCase().startsWith(rq)) ?? []
  const dimension = data[0]?.unit
  const chart = data.filter(m => m.unit === dimension).slice(0, 20)
  const staff = useSession()?.user.role !== 'Student'
  return <div className="page"><Heading title="Thống kê thực nghiệm" subtitle="Quan sát RQ1–RQ5 theo quy mô, phương pháp và lượt chạy.">
    {staff && <Edit title="Ghi nhận lượt chạy" path="/research/runs" trigger={<button className="btn primary"><Plus size={16}/> Lượt thực nghiệm</button>}
      convert={f => ({ ...Object.fromEntries(f), batchSize: Number(f.get('batchSize')), repetition: Number(f.get('repetition')), startedAt: iso(f, 'startedAt') })}>
        <Field label="Lớp học"><select name="classId" required><option value="">Chọn lớp</option>{classes.data?.map(c => <option value={c.id} key={c.id}>{c.name}</option>)}</select></Field>
        <div className="form-grid"><Field label="Quy mô"><select name="batchSize">{[10,30,50].map(n => <option key={n}>{n}</option>)}</select></Field>
          <Field label="Lần lặp"><input name="repetition" type="number" min={1} max={3} defaultValue={1} required/></Field></div>
        <Field label="Phương pháp"><select name="method"><option value="Manual">Thủ công</option><option value="Automatic">Tự động</option></select></Field>
        <Field label="Tham chiếu cấu hình"><input name="configRef" minLength={3} maxLength={160} required/></Field>
        <Field label="Bắt đầu"><input name="startedAt" type="datetime-local" defaultValue={future(-0.03)} required/></Field>
    </Edit>}
  </Heading><section className="surface section-space"><DataView query={query}>{rows => <Table rows={rows} keyOf={r => r.id} filter={r => [r.classId, r.method, r.batchSize, r.source].join(' ')} columns={[
    { key: 'class', title: 'Lớp', sort: r => r.classId, render: r => r.classId },
    { key: 'batch', title: 'Quy mô', sort: r => r.batchSize, render: r => r.batchSize },
    { key: 'method', title: 'Phương pháp', render: r => r.method === 'Manual' ? 'Thủ công' : 'Tự động' },
    { key: 'rep', title: 'Lặp', render: r => r.repetition },
    { key: 'source', title: 'Nguồn', render: r => r.source === 'Demo' ? <Badge value="Simulated"/> : r.source },
    { key: 'time', title: 'Thời điểm', sort: r => r.startedAt, render: r => date(r.startedAt) },
    { key: 'view', title: '', render: r => <button className="btn secondary" onClick={() => setSelection(r.id)}>{selection === r.id ? 'Đang xem' : 'Xem số đo'}</button> },
  ]}/>}</DataView></section>
    {selection && <section className="surface chart-card"><CardTitle title={rq + ' · ' + descriptions[rq]} detail={query.data?.find(r => r.id === selection)?.configRef}>
      <div className="heading-actions"><Edit title="Ghi số đo thực tế" path={'/research/runs/' + selection + '/metrics'}
        trigger={<button className="btn secondary"><Plus size={15}/> Số đo</button>}
        convert={f => ({ key: value(f, 'key'), value: Number(f.get('value')), unit: value(f, 'unit'), labId: f.get('labId') || null })}>
        <Field label="Tên chỉ số"><input name="key" defaultValue={rq + '_'} pattern="[A-Za-z0-9_-]{2,64}" required/></Field>
        <Field label="LabId (nếu có)"><input name="labId"/></Field>
        <div className="form-grid"><Field label="Giá trị"><input type="number" step="any" name="value" required/></Field><Field label="Đơn vị"><input name="unit" maxLength={24} required/></Field></div>
      </Edit><Exports url={'/research/runs/' + selection + '/export'} label="cloudlab-experiment"/></div>
    </CardTitle><div className="segmented research-tabs">{Object.keys(descriptions).map(key => <button className={rq === key ? 'selected' : ''} key={key} onClick={() => setRq(key)}>{key}</button>)}</div>
    <DataView query={metrics}>{() => chart.length ? <><div className="chart-shell"><ResponsiveContainer width="100%" height="100%">
      <BarChart data={chart} margin={{ top: 15, left: -10, right: 20 }}><CartesianGrid vertical={false} stroke="var(--line)" strokeDasharray="4 4"/>
        <XAxis dataKey="key" tick={{ fontSize: 10 }} interval="preserveStartEnd"/><YAxis/><Tooltip/><Bar name={dimension} dataKey="value" fill="#2864ea" radius={[5,5,0,0]}/>
      </BarChart></ResponsiveContainer></div><Table rows={data} keyOf={m => m.id} columns={[
        { key: 'metric', title: 'Chỉ số', sort: m => m.key, render: m => m.key },
        { key: 'value', title: 'Giá trị', sort: m => m.value, render: m => num(m.value) + ' ' + m.unit },
        { key: 'lab', title: 'LabId', render: m => m.labId ?? 'Cả lô' },
      ]}/></> : <Empty text="Chưa ghi nhận số đo cho câu hỏi này."/>}</DataView></section>}
  </div>
}

function RoleField({ defaultValue = 'Student' }: { defaultValue?: string }) {
  return <Field label="Vai trò"><select name="role" defaultValue={defaultValue}>{Object.entries(roles).map(([key, role]) => <option key={key} value={key}>{role}</option>)}</select></Field>
}
export function Accounts() {
  const query = useApi<Person[]>('/accounts')
  return <div className="page"><Heading title="Tài khoản" subtitle="Quản lý quyền và kích hoạt tài khoản đã nhập từ danh sách.">
    <Edit title="Tạo tài khoản" path="/accounts" trigger={<button className="btn primary"><Plus size={16}/> Tạo tài khoản</button>}
      convert={f => ({ ...Object.fromEntries(f), identity: f.get('identity') || null })}>
      <Field label="Tên hiển thị"><input name="name" required maxLength={120}/></Field>
      <Field label="Email"><input name="email" type="email" required maxLength={254}/></Field>
      <div className="form-grid"><Field label="Mã tham chiếu"><input name="reference" required maxLength={56}/></Field>
        <Field label="Danh tính Kubernetes"><input name="identity" placeholder="student-sv-001" maxLength={64}/></Field></div>
      <RoleField/><Field label="Mật khẩu (ít nhất 14 ký tự)"><input name="password" type="password" minLength={14} maxLength={128} required/></Field>
    </Edit>
  </Heading><section className="surface"><DataView query={query}>{rows => <PeopleTable rows={rows} action={person =>
    <Edit title={person.name} path={'/accounts/' + person.id} method="PUT" trigger={<button className="btn secondary">Chỉnh sửa</button>}
      convert={f => ({ ...Object.fromEntries(f), enabled: f.get('enabled') === 'on', password: f.get('password') || null })}>
      <Field label="Tên hiển thị"><input name="name" defaultValue={person.name} required/></Field><RoleField defaultValue={person.role}/>
      <Field label="Đặt mật khẩu mới"><input name="password" type="password" minLength={14} maxLength={128}/></Field>
      <label className="check"><input type="checkbox" name="enabled" defaultChecked={person.enabled}/> Kích hoạt</label>
    </Edit>}/>}</DataView></section></div>
}

export function SystemSettings() {
  const query = useApi<Record<string, string | number | null>>('/settings')
  const profiles = useApi<Profile[]>('/profiles')
  return <div className="page"><Heading title="Cấu hình hệ thống" subtitle="Kết nối triển khai, hạn mức và chính sách lưu dữ liệu."/>
    <section className="surface padded section-space"><DataView query={query}>{data => <><CardTitle title="Tích hợp" detail="Cấu hình kết nối được cung cấp khi triển khai.">
      <Edit title="Chính sách lưu mẫu giám sát" path="/settings/retention" method="PUT" trigger={<button className="btn secondary">Sửa thời hạn lưu</button>}
        convert={f => ({ days: Number(f.get('days')) })}><Field label="Số ngày"><input name="days" type="number" defaultValue={String(data.retentionDays ?? 90)} min={1} max={3650} required/></Field></Edit>
    </CardTitle><dl className="fact-list">{Object.entries(data).map(([key, val]) => <div key={key}><dt>{key}</dt><dd>{val ?? 'Chưa cấu hình'}</dd></div>)}</dl></>}</DataView></section>
    <section className="surface"><CardTitle title="Hồ sơ hạn mức"><Edit title="Tạo hồ sơ hạn mức" path="/profiles"
      trigger={<button className="btn primary"><Plus size={16}/> Hồ sơ</button>}
      convert={f => ({ id: value(f, 'id'), name: value(f, 'name'), cpu: Number(f.get('cpu')), memory: Number(f.get('memory')), storage: Number(f.get('storage')), pods: Number(f.get('pods')) })}>
      <Field label="Mã hồ sơ"><input name="id" required maxLength={40}/></Field><Field label="Tên hồ sơ"><input name="name" required maxLength={120}/></Field>
      <div className="form-grid">{([['cpu', 'CPU mCPU', 100, 8000], ['memory', 'RAM MiB', 128, 16384], ['storage', 'Lưu trữ MiB', 1024, 51200], ['pods', 'Số Pod', 1, 20]] as const).map(([key, label, min, max]) =>
        <Field key={key} label={label}><input name={key} type="number" min={min} max={max} defaultValue={min} required/></Field>)}</div>
    </Edit></CardTitle><DataView query={profiles}>{rows => <Table rows={rows} keyOf={p => p.id} columns={[
      { key: 'name', title: 'Hồ sơ', render: p => p.name }, { key: 'cpu', title: 'CPU', render: p => p.cpu + ' mCPU' },
      { key: 'ram', title: 'RAM', render: p => p.memory + ' MiB' }, { key: 'pvc', title: 'Lưu trữ', render: p => p.storage + ' MiB' },
      { key: 'pods', title: 'Số Pod', render: p => p.pods },
    ]}/>}</DataView></section></div>
}

export function Personal() {
  const query = useApi<Person>('/me')
  const [show, setShow] = useState(false)
  return <div className="page"><Heading title="Hồ sơ cá nhân"/>
    <div className="two-columns"><section className="surface padded"><DataView query={query}>{person => <>
      <CardTitle title={person.name} detail={roles[person.role]}/><dl className="fact-list">
        <div><dt>Email</dt><dd>{person.email}</dd></div><div><dt>Mã định danh</dt><dd>{person.studentRef}</dd></div><div><dt>Danh tính Kubernetes</dt><dd>{person.identityRef}</dd></div>
      </dl></>}</DataView></section><section className="surface padded"><CardTitle title="Đổi mật khẩu"/>
      <ActionForm path="/me/password" submit="Cập nhật mật khẩu" onSuccess={() => setShow(true)}>
        <Field label="Mật khẩu hiện tại"><input name="oldPassword" type="password" autoComplete="current-password" required/></Field>
        <Field label="Mật khẩu mới"><input name="newPassword" type="password" autoComplete="new-password" minLength={14} maxLength={128} required/></Field>
      </ActionForm>
    </section></div>{show && <Toast message="Đã cập nhật mật khẩu." close={() => setShow(false)}/>}</div>
}
