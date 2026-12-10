import { useEffect, useState, type FormEvent } from 'react'
import { Activity, ArrowRight, Bell, Boxes, ChevronDown, ChevronLeft, ChevronRight, CircleHelp, ClipboardList, Cloud, FlaskConical,
  GitPullRequest, GraduationCap, Layers3, LayoutDashboard, LogOut, Menu, Moon, Network, Settings, ShieldCheck, Sun, Timer, Users, Wallet } from 'lucide-react'
import { Link, Navigate, NavLink, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { date, setSession, type Audit, type Role, type Session, useAction, useApi, useSession } from './api'
import { Brand, Empty, ErrorBox, Field, Heading, roles, Submit } from './components'
import { Dashboard, auditLabel } from './dashboard'
import { Classes, ClassDetail, Students, Assignments, Templates, Provision, Environments, EnvironmentDetail, Extensions } from './management'
import { Accounts, AuditPage, Costs, GitOps, Personal, Research, Resources, SystemSettings } from './reports'

const staff: Role[] = ['Administrator', 'Lecturer']
const administrator: Role[] = ['Administrator']
const groups = [
  { name: 'Không gian làm việc', items: [
    { title: 'Tổng quan', path: '', Icon: LayoutDashboard },
    { title: 'Lớp học', path: 'classes', Icon: GraduationCap },
    { title: 'Sinh viên', path: 'students', Icon: Users, roles: staff },
    { title: 'Bài thực hành', path: 'assignments', Icon: ClipboardList },
    { title: 'Lab Template', path: 'templates', Icon: Layers3 },
  ] },
  { name: 'Vận hành', items: [
    { title: 'Môi trường', path: 'environments', Icon: Boxes },
    { title: 'Cấp phát hàng loạt', path: 'provision', Icon: Network, roles: staff },
    { title: 'Yêu cầu gia hạn', path: 'extensions', Icon: Timer },
    { title: 'Giám sát tài nguyên', path: 'resources', Icon: Activity },
    { title: 'Chi phí', path: 'costs', Icon: Wallet },
    { title: 'GitOps Pipeline', path: 'gitops', Icon: GitPullRequest, roles: staff },
  ] },
  { name: 'Hệ thống', items: [
    { title: 'Nhật ký hoạt động', path: 'audit', Icon: ClipboardList, roles: staff },
    { title: 'Thống kê thực nghiệm', path: 'research', Icon: FlaskConical, roles: staff },
    { title: 'Tài khoản', path: 'accounts', Icon: ShieldCheck, roles: administrator },
    { title: 'Cấu hình', path: 'settings', Icon: Settings, roles: administrator },
  ] },
]
const allItems = groups.flatMap(group => group.items)

export default function App() {
  return <Routes>
    <Route path="/" element={<Landing />} /><Route path="/login" element={<Login />} />
    <Route path="/403" element={<Message code="403" text="Bạn không có quyền truy cập trang này." />} />
    <Route path="/app" element={<Shell />}>
      <Route index element={<Dashboard />} /><Route path="classes" element={<Classes />} /><Route path="classes/:id" element={<ClassDetail />} />
      <Route path="students" element={<Gate rolesAllowed={staff}><Students /></Gate>} />
      <Route path="assignments" element={<Assignments />} /><Route path="templates" element={<Templates />} />
      <Route path="environments" element={<Environments />} /><Route path="environments/:id" element={<EnvironmentDetail />} />
      <Route path="provision" element={<Gate rolesAllowed={staff}><Provision /></Gate>} />
      <Route path="extensions" element={<Extensions />} /><Route path="resources" element={<Resources />} /><Route path="costs" element={<Costs />} />
      <Route path="gitops" element={<Gate rolesAllowed={staff}><GitOps /></Gate>} />
      <Route path="audit" element={<Gate rolesAllowed={staff}><AuditPage /></Gate>} />
      <Route path="research" element={<Gate rolesAllowed={staff}><Research /></Gate>} />
      <Route path="accounts" element={<Gate rolesAllowed={administrator}><Accounts /></Gate>} />
      <Route path="settings" element={<Gate rolesAllowed={administrator}><SystemSettings /></Gate>} />
      <Route path="profile" element={<Personal />} />
      <Route path="*" element={<Message code="404" text="Không tìm thấy trang." />} />
    </Route><Route path="*" element={<Message code="404" text="Không tìm thấy trang." />} />
  </Routes>
}

function Gate({ rolesAllowed, children }: { rolesAllowed: Role[]; children: React.ReactNode }) {
  const session = useSession()
  return session && rolesAllowed.includes(session.user.role) ? children : <Navigate to="/403" replace />
}

function Shell() {
  const session = useSession()
  const [collapsed, setCollapsed] = useState(() => localStorage.getItem('cloudlab-sidebar') === 'collapsed')
  const [mobile, setMobile] = useState(false)
  const [theme, setTheme] = useState(() => localStorage.getItem('cloudlab-theme') ?? 'light')
  const [popover, setPopover] = useState<'account' | 'alerts' | null>(null)
  const location = useLocation()
  const navigate = useNavigate()
  const notifications = useApi<Audit[]>('/audit', 30000, !!session && session.user.role !== 'Student' && popover === 'alerts')
  const studentAlerts = useApi<{ expiring: number }>('/dashboard', 30000, session?.user.role === 'Student' && popover === 'alerts')
  useEffect(() => { document.documentElement.dataset.theme = theme; localStorage.setItem('cloudlab-theme', theme) }, [theme])
  if (!session) return <Navigate to="/login" replace state={{ next: location.pathname }} />
  const initials = session.user.name.split(' ').filter(Boolean).slice(-2).map(s => s[0]).join('')
  const segment = location.pathname.split('/')[2] ?? ''
  const pageTitle = segment === 'profile' ? 'Hồ sơ cá nhân' : allItems.find(item => item.path === segment)?.title ?? 'Tổng quan'
  const role = session.user.role
  function signOut() { setSession(null); navigate('/login') }
  function closeNavigation() { setMobile(false); setPopover(null) }
  return <div className={'shell' + (collapsed ? ' collapsed' : '')}>
    {mobile && <button className="nav-scrim" aria-label="Đóng điều hướng" onClick={() => setMobile(false)}/>}
    <aside className={'sidebar' + (mobile ? ' mobile-open' : '')}>
      <Link to="/app" className="sidebar-brand" onClick={closeNavigation}><Brand /></Link>
      <div className="workspace-label"><span className="workspace-icon"><Cloud size={17}/></span><div><strong>CloudLab Workspace</strong><small>Viện Công nghệ số</small></div></div>
      <nav aria-label="Điều hướng chính">{groups.map(group => {
        const items = group.items.filter(item => !item.roles || item.roles.includes(role))
        return items.length ? <div className="nav-group" key={group.name}><p>{group.name}</p>{items.map(({ Icon, title, path }) =>
          <NavLink key={path} to={'/app' + (path ? '/' + path : '')} end={!path} title={title} onClick={closeNavigation}>
            <Icon size={18} strokeWidth={1.8}/><span>{title}</span>
          </NavLink>)}</div> : null
      })}</nav>
      <div className="sidebar-foot"><Link to="/" title="Giới thiệu"><CircleHelp size={17}/><span>Giới thiệu</span></Link>
        <button title={collapsed ? 'Mở sidebar' : 'Thu gọn sidebar'} onClick={() => {
          localStorage.setItem('cloudlab-sidebar', collapsed ? 'expanded' : 'collapsed'); setCollapsed(!collapsed)
        }}>{collapsed ? <ChevronRight size={18}/> : <ChevronLeft size={18}/>}</button></div>
    </aside>
    <div className="workspace">
      <header className="topbar">
        <div className="breadcrumbs"><button className="icon-btn mobile-menu" aria-label="Mở điều hướng" onClick={() => setMobile(true)}><Menu size={21}/></button>
          <Link to="/app">Không gian làm việc</Link><ChevronRight size={14}/><strong>{pageTitle}</strong></div>
        <div className="header-actions">
          <span className={'mode-pill ' + (session.mode === 'Demo' ? 'demo' : '')}><i/>{session.mode === 'Demo' ? 'Demo mode' : session.mode === 'Aws' ? 'AWS mode' : 'Local mode'}</span>
          <button className="icon-btn" title={theme === 'dark' ? 'Giao diện sáng' : 'Giao diện tối'} aria-label={theme === 'dark' ? 'Giao diện sáng' : 'Giao diện tối'}
            onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')}>{theme === 'dark' ? <Sun size={19}/> : <Moon size={18}/>}</button>
          <div className="popover-parent"><button className="icon-btn notification-btn" aria-label="Thông báo" aria-expanded={popover === 'alerts'} onClick={() => setPopover(popover === 'alerts' ? null : 'alerts')}><Bell size={19}/></button>
            {popover === 'alerts' && <div className="popover"><h3>Thông báo</h3>{role === 'Student'
              ? <Link to="/app/environments" onClick={closeNavigation}>{studentAlerts.data?.expiring ?? 0} môi trường sắp hết hạn</Link>
              : notifications.isError ? <ErrorBox error={notifications.error}/> : notifications.data?.length
                ? notifications.data.slice(0, 4).map(a => <Link to="/app/audit" onClick={closeNavigation} key={a.id}>{auditLabel(a.action)}<small>{date(a.at)}</small></Link>)
                : <Empty text={notifications.isPending ? 'Đang tải…' : 'Chưa có thông báo.'}/>}</div>}
          </div>
          <div className="popover-parent account-control"><button className="account" onClick={() => setPopover(popover === 'account' ? null : 'account')} aria-expanded={popover === 'account'}>
            <span className="avatar">{initials}</span><span className="account-text"><strong>{session.user.name}</strong><small>{roles[role]}</small></span><ChevronDown size={15}/></button>
            {popover === 'account' && <div className="popover"><Link to="/app/profile" onClick={closeNavigation}>Hồ sơ cá nhân</Link><button onClick={signOut}><LogOut size={16}/> Đăng xuất</button></div>}
          </div>
        </div>
      </header>
      <main><Outlet /></main>
    </div>
  </div>
}

function Landing() {
  const session = useSession()
  return <div className="landing"><header><Link to="/"><Brand /></Link><Link className="btn secondary" to={session ? '/app' : '/login'}>{session ? 'Vào bảng điều khiển' : 'Đăng nhập'} <ArrowRight size={16}/></Link></header>
    <main className="landing-hero"><div className="landing-heading"><p className="landing-meta">ĐẠI HỌC THỦ DẦU MỘT · NHÓM 18</p>
      <h1>Quản lý môi trường thực hành đám mây</h1><p>Cấp phát và thu hồi môi trường Kubernetes cho lớp học bằng Terraform và GitOps.</p>
      <Link className="btn primary" to={session ? '/app' : '/login'}>Mở CloudLab Manager <ArrowRight size={18}/></Link></div>
      <div className="landing-visual" aria-hidden="true"><div className="visual-grid"/><div className="visual-node main-node"><Cloud size={53}/></div>
        <div className="visual-node v-top"><GitPullRequest size={23}/></div><div className="visual-node v-left"><Boxes size={23}/></div><div className="visual-node v-right"><Activity size={23}/></div><div className="visual-node v-bottom"><ShieldCheck size={23}/></div></div>
    </main>
    <div className="landing-features"><article><GraduationCap/><h2>Điều phối lớp học</h2><p>Quản lý bài thực hành, danh sách sinh viên và cấp phát theo lô.</p></article>
      <article><Network/><h2>Vòng đời GitOps</h2><p>Theo dõi Pull Request, hạn sử dụng, thu quyền và kiểm kê tài nguyên.</p></article>
      <article><FlaskConical/><h2>Thực nghiệm</h2><p>Xuất dữ liệu vận hành, giám sát tài nguyên và phân tích chi phí.</p></article></div>
  </div>
}

function Login() {
  const session = useSession()
  const config = useApi<{ mode: Session['mode'] }>('/config')
  const action = useAction<Session>('/auth/login')
  const navigate = useNavigate()
  const location = useLocation()
  const [email, setEmail] = useState('')
  if (session) return <Navigate to="/app" replace />
  async function login(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    try {
      const result = await action.mutateAsync({ email, password: form.get('password') })
      setSession(result)
      const next = location.state?.next
      navigate(typeof next === 'string' && next.startsWith('/app') ? next : '/app', { replace: true })
    } catch { /* mutation error is displayed in the form */ }
  }
  return <div className="login-screen"><div className="login-panel"><Link to="/"><Brand /></Link>
    <Heading title="Đăng nhập" subtitle="Sử dụng tài khoản CloudLab Manager của bạn." />
    <form className="form" onSubmit={login}><Field label="Email"><input type="email" name="email" placeholder="name@example.edu.vn" value={email} onChange={e => setEmail(e.target.value)} required autoComplete="username" /></Field>
      <Field label="Mật khẩu"><input type="password" name="password" required autoComplete="current-password" maxLength={128} placeholder="Nhập mật khẩu" /></Field>
      {action.isError && <ErrorBox error={action.error}/>}<Submit busy={action.isPending}>Đăng nhập <ArrowRight size={17}/></Submit></form>
    {config.data?.mode === 'Demo' && <div className="demo-access"><b>Tài khoản Demo</b><p>Chọn vai trò để điền email. Dùng mật khẩu Demo đã cấu hình.</p><div>
      {[['Giảng viên','lecturer'], ['Sinh viên','student01'], ['Quản trị','admin']].map(([label, name]) =>
        <button className="btn secondary" key={name} onClick={() => setEmail(name + '@cloudlab.test')}>{label}</button>)}
      </div></div>}
    <Link className="text-link" to="/">Về trang giới thiệu</Link></div><div className="login-art"><div className="visual-grid"/>
      <Cloud size={80}/><h2>CloudLab Manager</h2><p>Điều phối môi trường Kubernetes cho lớp học.</p></div></div>
}

function Message({ code, text }: { code: string; text: string }) {
  return <div className="message-page"><b>{code}</b><h1>{text}</h1><Link className="btn primary" to="/app">Về tổng quan</Link></div>
}
