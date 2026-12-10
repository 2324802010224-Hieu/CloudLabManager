import { useEffect, useMemo, useState, type ReactNode } from 'react'
import * as Dialog from '@radix-ui/react-dialog'
import { AlertCircle, ArrowDown, ArrowLeft, ArrowRight, ArrowUpDown, Check, Cloud, Inbox, LoaderCircle, Search, X } from 'lucide-react'
import { Link } from 'react-router-dom'

export const statuses: Record<string, [string, string]> = {
  Ready: ['Đang hoạt động', 'green'], Pending: ['Chờ cấp phát', 'slate'],
  Provisioning: ['Đang cấp phát', 'blue'], Expired: ['Đang thu hồi', 'amber'], Retired: ['Đã thu hồi', 'slate'],
  Failed: ['Gặp lỗi', 'red'], Active: ['Active', 'green'], Retiring: ['Retiring', 'amber'], Purging: ['Purging', 'amber'],
  Approved: ['Đã duyệt', 'blue'], Applied: ['Đã gia hạn', 'green'], Rejected: ['Từ chối', 'red'],
  Queued: ['Trong hàng đợi', 'slate'], AwaitingApproval: ['Chờ duyệt PR', 'amber'], Synchronizing: ['Đang đồng bộ', 'blue'],
  Completed: ['Hoàn tất', 'green'], Healthy: ['Healthy', 'green'], Simulated: ['Mô phỏng', 'amber'],
}
export const roles: Record<string, string> = { Administrator: 'Quản trị viên', Lecturer: 'Giảng viên', Student: 'Sinh viên' }

export function Brand() {
  return <span className="brand"><span className="brand-mark"><Cloud size={21} strokeWidth={2.4} /></span>
    <span><strong>CloudLab</strong><small>MANAGER</small></span></span>
}
export function Badge({ value, label }: { value: string; label?: string }) {
  const [text, tone] = statuses[value] ?? [value, 'slate']
  return <span className={'status ' + tone}><i />{label ?? text}</span>
}
export function Heading({ title, children, subtitle }: { title: string; subtitle?: string; children?: ReactNode }) {
  return <div className="page-heading"><div><h1>{title}</h1>{subtitle && <p>{subtitle}</p>}</div>{children && <div className="heading-actions">{children}</div>}</div>
}
export function CardTitle({ title, detail, children }: { title: string; detail?: string; children?: ReactNode }) {
  return <div className="card-title"><div><h2>{title}</h2>{detail && <p>{detail}</p>}</div>{children}</div>
}
export function Empty({ text = 'Chưa có dữ liệu phù hợp.' }: { text?: string }) {
  return <div className="empty"><span><Inbox size={22} /></span><p>{text}</p></div>
}
export function ErrorBox({ error, retry }: { error: unknown; retry?: () => void }) {
  return <div className="error-box" role="alert"><AlertCircle size={18} />
    <span>{error instanceof Error ? error.message : 'Có lỗi khi tải dữ liệu.'}</span>
    {retry && <button type="button" className="btn secondary" onClick={retry}>Thử lại</button>}</div>
}
export function Pending() { return <div className="skeleton" aria-label="Đang tải dữ liệu"><i /><i /><i /><i /></div> }
export function Back({ to, children }: { to: string; children: ReactNode }) {
  return <Link className="back" to={to}><ArrowLeft size={16} />{children}</Link>
}
export function Toast({ message, close }: { message: string; close: () => void }) {
  useEffect(() => { const id = setTimeout(close, 4200); return () => clearTimeout(id) }, [message, close])
  return <div className="toast" role="status"><Check size={16} />{message}<button className="icon-btn" onClick={close} aria-label="Đóng thông báo"><X size={16} /></button></div>
}
export function Field({ label, children }: { label: string; children: ReactNode }) {
  return <label className="field"><span>{label}</span>{children}</label>
}
export function Submit({ busy, children }: { busy: boolean; children: ReactNode }) {
  return <button type="submit" className="btn primary" disabled={busy}>{busy && <LoaderCircle className="spin" size={16} />}{children}</button>
}
export function Modal({ title, description, trigger, children, open, setOpen }: {
  title: string; description?: string; trigger: ReactNode; children: ReactNode; open: boolean; setOpen: (open: boolean) => void
}) {
  return <Dialog.Root open={open} onOpenChange={setOpen}><Dialog.Trigger asChild>{trigger}</Dialog.Trigger>
    <Dialog.Portal><Dialog.Overlay className="modal-overlay" /><Dialog.Content className="modal">
      <div className="modal-heading"><Dialog.Title>{title}</Dialog.Title><Dialog.Close className="icon-btn" aria-label="Đóng"><X size={19} /></Dialog.Close></div>
      <Dialog.Description className={description ? 'modal-description' : 'sr-only'}>{description ?? title}</Dialog.Description>
      {children}</Dialog.Content></Dialog.Portal></Dialog.Root>
}

export type Column<T> = { key: string; title: string; render: (row: T) => ReactNode; sort?: (row: T) => string | number }
export function Table<T>({ rows, columns, keyOf, filter, actions, summary }: {
  rows: T[]; columns: Column<T>[]; keyOf: (item: T) => string | number; filter?: (row: T) => string;
  actions?: ReactNode; summary?: boolean;
}) {
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(0)
  const [sort, setSort] = useState<{ key: string; descending: boolean }>()
  const size = summary ? 6 : 10
  const result = useMemo(() => {
    const list = rows.filter(row => !filter || filter(row).toLocaleLowerCase('vi').includes(search.toLocaleLowerCase('vi').trim()))
    const get = columns.find(column => sort?.key === column.key)?.sort
    if (get) list.sort((a, b) => {
      const x = get(a), y = get(b)
      const comparison = typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y), 'vi')
      return (sort?.descending ? -1 : 1) * comparison
    })
    return list
  }, [rows, columns, filter, search, sort])
  const last = Math.max(0, Math.ceil(result.length / size) - 1)
  const currentPage = Math.min(page, last)
  return <>
    {(filter || actions) && <div className="table-tools">
      {filter && <label className="search"><Search size={17} /><input value={search} onChange={e => { setSearch(e.target.value); setPage(0) }} aria-label="Tìm kiếm" placeholder="Tìm kiếm…" /></label>}{actions}
    </div>}
    {result.length === 0 ? <Empty /> : <div className="table-scroll"><table><thead><tr>{columns.map(column =>
      <th key={column.key}>{column.sort ? <button className="sort" type="button" onClick={() => {
        setSort({ key: column.key, descending: sort?.key === column.key && !sort.descending }); setPage(0)
      }}>{column.title}{sort?.key === column.key ? <ArrowDown size={13} className={sort.descending ? '' : 'rotate'} /> : <ArrowUpDown size={12} />}</button> : column.title}</th>)}</tr></thead>
      <tbody>{result.slice(currentPage * size, (currentPage + 1) * size).map(row =>
        <tr key={keyOf(row)}>{columns.map(column => <td key={column.key}>{column.render(row)}</td>)}</tr>)}</tbody></table></div>}
    {!summary && <div className="pagination"><span>{result.length ? currentPage * size + 1 : 0}–{Math.min(result.length, (currentPage + 1) * size)} / {result.length} mục</span>
      <button className="icon-btn" aria-label="Trang trước" disabled={currentPage === 0} onClick={() => setPage(currentPage - 1)}><ArrowLeft size={16} /></button>
      <button className="icon-btn" aria-label="Trang sau" disabled={currentPage === last} onClick={() => setPage(currentPage + 1)}><ArrowRight size={16} /></button>
    </div>}
  </>
}
