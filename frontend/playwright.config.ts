import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: './tests',
  timeout: 50_000,
  use: {
    baseURL: process.env.CLOUDLAB_UI_URL ?? 'http://127.0.0.1:5173',
    channel: process.env.CLOUDLAB_BROWSER_CHANNEL || undefined,
    screenshot: 'only-on-failure',
  },
})
