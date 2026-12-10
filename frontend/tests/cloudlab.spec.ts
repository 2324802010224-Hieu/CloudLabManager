import { expect, test, type Page } from '@playwright/test'

const password = process.env.CLOUDLAB_DEMO_PASSWORD
test.beforeEach(() => test.skip(!password, 'Set the local Demo password for end-to-end checks.'))

async function login(page: Page, username: string) {
  await page.goto('/login')
  await page.getByLabel('Email').fill(username + '@cloudlab.test')
  await page.getByLabel('Mật khẩu', { exact: true }).fill(password!)
  await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Tổng quan', exact: true })).toBeVisible()
}

test('lecturer dashboard, class and assignment against the Demo API', async ({ page }) => {
  await page.setViewportSize({ width: 1400, height: 1000 })
  await login(page, 'lecturer')
  await expect(page.getByText('Sử dụng tài nguyên', { exact: true })).toBeVisible()
  await expect(page.getByText('Demo mode', { exact: true })).toBeVisible()
  if (process.env.CLOUDLAB_SCREENSHOT) await page.screenshot({ path: process.env.CLOUDLAB_SCREENSHOT, fullPage: true })
  await page.getByRole('link', { name: 'Lớp học', exact: true }).click()
  await page.getByRole('button', { name: 'Tạo lớp', exact: true }).click()
  const id = process.env.CLOUDLAB_E2E_CLASS ?? 'e2e-' + Date.now().toString(36)
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Mã lớp').fill(id)
  await dialog.getByLabel('Tên lớp').fill('Lớp kiểm thử hành trình')
  await dialog.getByRole('button', { name: 'Lưu', exact: true }).click()
  const table = page.getByRole('table')
  await table.getByRole('link', { name: new RegExp(id) }).click()
  await expect(page.getByRole('heading', { name: 'Lớp kiểm thử hành trình' })).toBeVisible()
  await page.getByRole('button', { name: 'Tạo bài', exact: true }).click()
  await dialog.getByLabel('Tên bài').fill('Triển khai test')
  await dialog.getByRole('button', { name: 'Lưu', exact: true }).click()
  await expect(page.getByRole('link', { name: 'Triển khai test' })).toBeVisible()
})

test('student mobile menu, permissions and dark theme', async ({ page }) => {
  await page.setViewportSize({ width: 393, height: 852 })
  await login(page, 'student01')
  await expect(page.getByRole('link', { name: 'Cấp phát môi trường', exact: true })).toHaveCount(0)
  await page.getByRole('button', { name: 'Mở điều hướng' }).click()
  await page.getByRole('link', { name: 'Môi trường', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Môi trường thực hành' })).toBeVisible()
  await page.getByRole('button', { name: 'Giao diện tối' }).click()
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark')
  await page.goto('/app/accounts')
  await expect(page.getByRole('heading', { name: 'Bạn không có quyền truy cập trang này.' })).toBeVisible()
})
