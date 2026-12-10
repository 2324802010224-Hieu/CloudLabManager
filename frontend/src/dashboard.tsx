import { Activity, ArrowDownRight, ArrowRight, BellRing, Boxes, CalendarDays, CircleCheck, Clock3, Cpu, Layers3, Plus, Radio, Users, Wallet } from 'lucide-react'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { AreaChart, Area, Bar, BarChart, CartesianGrid, Cell, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { date, hour, money, num, type DashboardData, type Lab, useApi, useSession } from './api'
import { Badge, CardTitle, Empty, ErrorBox, Heading, Pending, Table, type Column } from './components'

const dateLabel = () => new Intl.DateTimeFormat('vi-VN', { dateStyle: 'full', timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date())
export const labColumns: Column<Lab>[] = [
  { key: 'namespace', title: 'Namespace', sort: l => l.namespace, render: l => <Link className="namespace" to={'/app/environments/' + l.id}><span className="table-icon"><Boxes size={15}/></span><span><b>{l.namespace}</b><small>{l.templateId}</small></span></Link> },
  { key: 'class', title: 'Lớp học', sort: l => l.classId, render: l => l.classId },
  { key: 'student', title: 'Sinh viên', sort: l => l.studentRef, render: l => l.studentRef.toUpperCase() },
  { key: 'status', title: 'Trạng thái', sort: l => l.status, render: l => <Badge value={l.status} /> },
  { key: 'expiry', title: 'Hết hạn', sort: l => l.expiresAt, render: l => date(l.expiresAt) },
]
const usagePalette = { cpu: '#2864ea', ram: '#8164e9' }

const metrics = [
  { name: 'Lớp học', key: 'classes', Icon: Layers3, tone: 'blue', to: 'classes', detail: 'Trong phạm vi quản lý' },
  { name: 'Sinh viên', key: 'students', Icon: Users, tone: 'violet', to: 'students', detail: 'Đang tham gia lớp' },
  { name: 'Môi trường hoạt động', key: 'ready', Icon: Boxes, tone: 'green', to: 'environments?status=Ready', detail: 'Sẵn sàng sử dụng' },
  { name: 'Chi phí ước tính', key: 'cost', Icon: Wallet, tone: 'amber', to: 'costs', detail: 'Theo dữ liệu mới nhất hôm nay' },
] as const

export function Dashboard() {
  const session = useSession()!
  const student = session.user.role === 'Student'
  const query = useApi<DashboardData>('/dashboard', 10000)
  const [chart, setChart] = useState<'usage' | 'provision'>('usage')
  const data = query.data
  const byStatus = data ? [
    { label: 'Đang hoạt động', n: data.ready, fill: '#2864ea' },
    { label: 'Chờ / đang cấp phát', n: data.pending, fill: '#8e79ed' },
    ...(data.retiring ? [{ label: 'Đang thu hồi', n: data.retiring, fill: '#de9d54' }] : []),
    { label: 'Đã thu hồi', n: data.retired, fill: '#a8b7ce' },
    { label: 'Gặp lỗi', n: data.failed, fill: '#ef7675' },
  ] : []
  const total = byStatus.reduce((sum, item) => sum + item.n, 0)
  return <div className="page dashboard">
    <div className="overview-kicker"><CalendarDays size={15}/>{dateLabel()}</div>
    <Heading title="Tổng quan" subtitle={student ? 'Theo dõi bài thực hành và môi trường Kubernetes của bạn.' : 'Theo dõi hoạt động lớp học và tài nguyên Kubernetes.'}>
      {!student && <Link to="/app/provision" className="btn primary"><Plus size={17}/> Cấp phát môi trường</Link>}
    </Heading>
    {query.isPending ? <Pending /> : query.isError ? <ErrorBox error={query.error} retry={() => void query.refetch()} /> : data && <>
      <div className="metric-grid">{metrics.filter(metric => !student || metric.key !== 'students').map(({ name, key, Icon, tone, to, detail }) =>
        <Link className="metric surface" key={key} to={'/app/' + to}><div className="metric-top"><span className={'metric-icon ' + tone}><Icon size={20}/></span><ArrowDownRight className="metric-arrow" size={16}/></div>
          <span className="metric-label">{name}</span><strong>{key === 'cost' ? money(data[key]) : num(data[key])}</strong><small>{detail}</small>
        </Link>)}</div>
      <div className="dashboard-plots">
        <section className="surface chart-card">
          <CardTitle title={chart === 'usage' ? 'Sử dụng tài nguyên' : 'Thời gian cấp phát'} detail={chart === 'usage' ? 'Mức sử dụng CPU và RAM trong 24 giờ' : 'Thời gian từ yêu cầu tới khi sẵn sàng'}>
            <div className="segmented"><button className={chart === 'usage' ? 'selected' : ''} onClick={() => setChart('usage')}>Tài nguyên</button>
              <button className={chart === 'provision' ? 'selected' : ''} onClick={() => setChart('provision')}>Cấp phát</button></div>
          </CardTitle>
          <div className="chart-shell">{chart === 'usage' && data.hourly.length > 0 ? <ResponsiveContainer width="100%" height="100%">
            <AreaChart data={data.hourly} margin={{ left: -12, right: 18, top: 10, bottom: 3 }}>
              <defs><linearGradient id="cpu-fill" x1="0" x2="0" y1="0" y2="1"><stop offset="5%" stopColor={usagePalette.cpu} stopOpacity={0.21}/><stop offset="95%" stopColor={usagePalette.cpu} stopOpacity={0.035}/></linearGradient></defs>
              <CartesianGrid stroke="var(--line)" vertical={false} strokeDasharray="4 4" />
              <XAxis dataKey="at" tickFormatter={hour} tickLine={false} axisLine={false} minTickGap={30} tick={{ fill: 'var(--muted)', fontSize: 11 }}/>
              <YAxis axisLine={false} tickLine={false} tick={{ fill: 'var(--muted)', fontSize: 11 }}/>
              <Tooltip labelFormatter={value => date(String(value))} contentStyle={{ borderRadius: 12, borderColor: 'var(--line)', background: 'var(--surface)' }}/>
              <Area type="monotone" dataKey="cpu" name="CPU (mCPU)" stroke={usagePalette.cpu} strokeWidth={2.5} fill="url(#cpu-fill)" />
              <Area type="monotone" dataKey="ram" name="RAM (MiB)" stroke={usagePalette.ram} strokeWidth={2} fill="transparent"/>
            </AreaChart></ResponsiveContainer> : chart === 'provision' && data.recentProvision.length ? <ResponsiveContainer width="100%" height="100%">
              <BarChart data={data.recentProvision} margin={{ left: -12, right: 18, top: 8 }}>
                <CartesianGrid stroke="var(--line)" vertical={false} strokeDasharray="4 4"/>
                <XAxis dataKey="name" tick={{ fill: 'var(--muted)', fontSize: 10 }} axisLine={false} tickLine={false}/>
                <YAxis axisLine={false} tickLine={false} tick={{ fill: 'var(--muted)', fontSize: 11 }}/>
                <Tooltip contentStyle={{ background: 'var(--surface)', borderColor: 'var(--line)', borderRadius: 12 }}/>
                <Bar dataKey="seconds" name="Giây" fill={usagePalette.cpu} radius={[5,5,0,0]}/>
              </BarChart></ResponsiveContainer> : <Empty text={chart === 'usage' ? 'Chưa có mẫu CPU/RAM.' : 'Chưa có lần cấp phát đã xác minh.'}/>}</div>
          <div className="chart-footer">{chart === 'usage' ? <><span><i style={{ background: usagePalette.cpu }}/> CPU <b>{num(data.cpu)} mCPU</b></span><span><i style={{ background: usagePalette.ram }}/> RAM <b>{num(data.ram)} MiB</b></span></>
            : <span><CircleCheck size={16}/> Tỷ lệ cấp phát thành công <b>{data.successRate == null ? '—' : num(data.successRate) + '%'}</b></span>}</div>
        </section>
        <section className="surface status-card">
          <CardTitle title="Trạng thái môi trường" detail="Phân bố theo trạng thái hiện tại"><Activity size={18} className="muted"/></CardTitle>
          <div className="donut"><ResponsiveContainer width="100%" height="100%">
            <PieChart><Pie data={total ? byStatus : [{ label: 'Chưa có', n: 1, fill: '#c4cde0' }]} dataKey="n" nameKey="label" cx="50%" cy="50%" startAngle={90} endAngle={-270}
              innerRadius={56} outerRadius={73} paddingAngle={total ? 3 : 0} stroke="none" isAnimationActive={false}>
              {(total ? byStatus : [{ label: 'Chưa có', fill: '#c4cde0' }]).map(item => <Cell key={item.label} fill={item.fill}/>)}
            </Pie></PieChart></ResponsiveContainer><div className="donut-label"><strong>{total}</strong><small>môi trường</small></div></div>
          <div className="status-legend">{byStatus.map(({ label, n, fill }) => <div key={label}><i style={{ background: fill }}/><span>{label}</span><b>{n}</b></div>)}</div>
          <Link className="expiry-note" to="/app/environments?status=Ready&expiring=true"><Clock3 size={15}/><span>{data.expiring} môi trường sắp hết hạn</span><ArrowRight size={14}/></Link>
        </section>
      </div>
      <div className={'dashboard-bottom' + (student ? ' solo' : '')}>
        <section className="surface"><CardTitle title="Môi trường gần đây" detail="Theo dõi cấp phát và thời hạn">
          <Link className="text-link" to="/app/environments">Xem tất cả <ArrowRight size={15}/></Link></CardTitle>
          <Table rows={data.recent} keyOf={l => l.id} columns={labColumns.filter(c => c.key !== 'student')} summary/>
        </section>
        {!student && <section className="surface"><CardTitle title="Hoạt động gần đây"><BellRing size={17} className="muted"/></CardTitle>
          <div className="activity-list">{data.activity.length ? data.activity.map(item => <div className="activity-row" key={item.id}>
            <span className="activity-icon">{item.action === 'Retired' ? <Clock3 size={15}/> : <Radio size={15}/>}</span>
            <div><b>{auditLabel(item.action)}</b><small>{item.target || item.classId}</small></div><time>{hour(item.at)}</time></div>)
            : <Empty text="Chưa có hoạt động."/>}
          </div><Link to="/app/audit" className="activity-link text-link">Mở nhật ký <ArrowRight size={15}/></Link>
        </section>}
      </div>
      <footer className="dashboard-foot"><Cpu size={14}/> {data.updatedAt ? 'Cập nhật dữ liệu ' + date(data.updatedAt) : 'Đang chờ dữ liệu giám sát'}</footer>
    </>}
  </div>
}

export function auditLabel(action: string) {
  return ({
    Retired: 'Đã thu hồi môi trường', ProvisionRequested: 'Đã gửi yêu cầu cấp phát', ClassCreated: 'Đã tạo lớp học',
    ClassUpdated: 'Đã cập nhật lớp', StudentsImported: 'Đã nhập sinh viên', ExtensionRequested: 'Đã xin gia hạn',
    ExtensionApproved: 'Đã duyệt gia hạn', ExtensionRejected: 'Đã từ chối gia hạn', RetirementRequested: 'Đã yêu cầu thu hồi',
  } as Record<string, string>)[action] ?? action
}
