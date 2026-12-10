$ErrorActionPreference = 'Stop'
$envPath = Join-Path (Resolve-Path "$PSScriptRoot/../..") '.env'
if (Test-Path -LiteralPath $envPath) {
  Write-Output 'Đã có .env. Dùng các giá trị hiện tại để tiếp tục.'
  return
}
function New-CloudLabValue {
  $bytes = New-Object byte[] 36
  $generator = [Security.Cryptography.RandomNumberGenerator]::Create()
  try { $generator.GetBytes($bytes) } finally { $generator.Dispose() }
  return [Convert]::ToBase64String($bytes).Replace('+','A').Replace('/','Z')
}
$lines = @(
  "POSTGRES_PASSWORD=$(New-CloudLabValue)"
  "JWT_KEY=$(New-CloudLabValue)"
  "DEMO_PASSWORD=$(New-CloudLabValue)"
)
[IO.File]::WriteAllLines($envPath, [string[]]$lines)
Write-Output 'Đã tạo .env cho chế độ Demo.'
