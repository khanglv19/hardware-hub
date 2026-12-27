#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Mở web quản trị ra ngoài qua Cloudflare (gói miễn phí) và gửi bản sao báo cáo lên cloud.
.DESCRIPTION
  Cần: máy chủ đã cài bằng install-api.ps1, tài khoản Cloudflare đã bật Zero Trust, và một tunnel tạo sẵn trên trang Cloudflare.
  Các bước bấm trên trang Cloudflare nằm ở docs/truy-cap-tu-xa.md. Chạy lại bao nhiêu lần cũng được, bước đã xong thì dùng lại.
  Script không mở cổng nào trên máy hay router: cloudflared tự nối ra ngoài.
.EXAMPLE
  .\deploy\setup-cloud.ps1 -OwnerEmails 'chu@gmail.com'
  .\deploy\setup-cloud.ps1 -Uninstall     # ngắt máy này khỏi Cloudflare
#>
param(
    [string]$OwnerEmails = '',
    [string]$TunnelToken = '',
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$service = 'HardwareHubApi'
$serviceKey = "HKLM:\SYSTEM\CurrentControlSet\Services\$service"
$cloud = Resolve-Path (Join-Path $PSScriptRoot '..\cloud')
$web = Resolve-Path (Join-Path $PSScriptRoot '..\web')
$database = 'hardwarehub-reports'
$guid = '[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}'
# Các mã không bí mật, nhớ lại cho lần chạy sau. Khóa bí mật chỉ nằm trong dịch vụ Windows và trên Cloudflare.
$statePath = Join-Path $cloud 'setup.local.json'
$state = @{ D1Id = ''; TunnelId = ''; ShopServiceId = ''; TeamDomain = ''; AccessAud = '' }

# Node cài bằng nvm có khi chỉ có npm.exe. Không gọi "npm" trơn vì có thể trúng npm.ps1, bị chính sách chạy script chặn.
function Find-Tool([string]$Name) {
    $tool = Get-Command "$Name.cmd", "$Name.exe" -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $tool) { throw "Không tìm thấy $Name. Cài Node.js 22.18 trở lên rồi mở lại PowerShell." }
    $tool.Source
}

function Save-State { $state | ConvertTo-Json | Set-Content $statePath -Encoding UTF8 }

function Invoke-Npm([string]$Folder, [string[]]$Arguments) {
    Push-Location $Folder
    try {
        & (Find-Tool 'npm') @Arguments | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "npm $($Arguments -join ' ') thất bại." }
    }
    finally { Pop-Location }
}

# Trả về phần chữ in ra, và vẫn hiện trên màn hình
function Invoke-Wrangler([string[]]$Arguments) {
    Push-Location $cloud
    try {
        & (Find-Tool 'npx') wrangler @Arguments | Tee-Object -Variable output | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "wrangler $($Arguments[0..1] -join ' ') thất bại. Xem thông báo ở trên." }
        return ($output -join "`n")
    }
    finally { Pop-Location }
}

function Get-ServiceSettings { @((Get-ItemProperty $serviceKey -Name Environment -ErrorAction SilentlyContinue).Environment | Where-Object { $_ }) }

function Set-ServiceSettings([hashtable]$Values) {
    $kept = @(Get-ServiceSettings | Where-Object { $_.Split('=')[0] -notlike 'ReportCopy__*' })
    $added = @($Values.Keys | ForEach-Object { "$_=$($Values[$_])" })
    Set-ItemProperty $serviceKey -Name Environment -Type MultiString -Value ([string[]]($kept + $added))
    Restart-Service $service
}

# Điền mã thật vào bản mẫu rồi đưa lên Cloudflare; khóa bí mật đi bằng tệp tạm, xong là xóa. Trả về địa chỉ web.
function Publish-Worker([string]$Name, [hashtable]$Secrets) {
    $config = Get-Content (Join-Path $cloud "wrangler.$Name.jsonc") -Raw -Encoding UTF8
    $config = $config.Replace('__D1_ID__', $state.D1Id).Replace('__SHOP_SERVICE_ID__', $state.ShopServiceId).Replace('__TEAM_DOMAIN__', $state.TeamDomain).Replace('__ACCESS_AUD__', $state.AccessAud)
    $utf8 = New-Object System.Text.UTF8Encoding $false
    [IO.File]::WriteAllText((Join-Path $cloud "wrangler.$Name.deploy.jsonc"), $config, $utf8)
    $secretsPath = [IO.Path]::GetTempFileName()
    try {
        [IO.File]::WriteAllText($secretsPath, ($Secrets | ConvertTo-Json), $utf8)
        $output = Invoke-Wrangler @('deploy', '-c', "wrangler.$Name.deploy.jsonc", '--secrets-file', $secretsPath)
    }
    finally { Remove-Item $secretsPath -Force }
    $address = [regex]::Match($output, 'https://[a-z0-9.-]+\.workers\.dev').Value
    if (-not $address) { throw 'Không thấy địa chỉ workers.dev. Mở trang Workers & Pages trên Cloudflare một lần để đăng ký tên miền con, rồi chạy lại.' }
    return $address
}

if (-not (Get-Service $service -ErrorAction SilentlyContinue)) { throw 'Chưa cài máy chủ. Hãy chạy .\deploy\install-api.ps1 trước.' }

if ($Uninstall) {
    if (Get-Service cloudflared -ErrorAction SilentlyContinue) { & cloudflared.exe service uninstall }
    Set-ServiceSettings @{}
    Write-Host 'Đã ngắt máy này khỏi Cloudflare. Muốn xóa hẳn bản sao báo cáo thì xóa D1, hai Worker và tunnel trên trang Cloudflare.'
    return
}

if (Test-Path $statePath) {
    $saved = Get-Content $statePath -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($name in @($state.Keys)) { if ($saved.$name) { $state[$name] = $saved.$name } }
}

Write-Host 'Web sắp mở được từ ngoài cửa hàng. Mật khẩu quản trị đang ghi trong tài liệu dự án thì phải đổi trước.' -ForegroundColor Yellow
if ((Read-Host 'Đã đổi mật khẩu mọi tài khoản quản trị chưa? (gõ "roi" để tiếp tục)') -ne 'roi') { return }
if (-not $OwnerEmails) { $OwnerEmails = Read-Host 'Email được xem bản sao báo cáo (nhiều email thì cách nhau bằng dấu phẩy)' }
if ($OwnerEmails -notmatch '@') { throw 'Cần ít nhất một email.' }

Write-Host '1/6 Chuẩn bị web và công cụ...'
Invoke-Npm $web @('ci')
Invoke-Npm $web @('run', 'build')
Invoke-Npm $cloud @('ci')

Write-Host '2/6 Đăng nhập Cloudflare...'
Push-Location $cloud
& (Find-Tool 'npx') wrangler whoami --json | Out-Null
$signedIn = $LASTEXITCODE -eq 0
Pop-Location
if (-not $signedIn) { Invoke-Wrangler @('login') | Out-Null }

Write-Host '3/6 Tạo nơi chứa bản sao báo cáo...'
if (-not $state.D1Id) {
    $output = Invoke-Wrangler @('d1', 'list', '--json')
    $existing = $output.Substring($output.IndexOf('[')) | ConvertFrom-Json | Where-Object { $_.name -eq $database }
    if (-not $existing) {
        Invoke-Wrangler @('d1', 'create', $database) | Out-Null
        $output = Invoke-Wrangler @('d1', 'list', '--json')
        $existing = $output.Substring($output.IndexOf('[')) | ConvertFrom-Json | Where-Object { $_.name -eq $database }
    }
    $state.D1Id = $existing.uuid
    Save-State
}
$settings = Get-ServiceSettings
$key = ($settings | Where-Object { $_ -like 'ReportCopy__Key=*' }) -replace '^ReportCopy__Key=', ''
if (-not $key) {
    $bytes = New-Object byte[] 32
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $random.GetBytes($bytes)
    $key = [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
}
$ingest = Publish-Worker 'ingest' @{ INGEST_KEY = "$key" }
Invoke-Wrangler @('d1', 'migrations', 'apply', 'COPY', '--remote', '-c', 'wrangler.ingest.deploy.jsonc') | Out-Null

Write-Host '4/6 Nối máy này với Cloudflare...'
if (-not (Get-Service cloudflared -ErrorAction SilentlyContinue)) {
    if (-not $TunnelToken) { $TunnelToken = Read-Host 'Dán token của tunnel (docs/truy-cap-tu-xa.md, bước 3)' }
    # Token là JSON mã hóa base64, trường t là mã tunnel
    $token = [regex]::Match($TunnelToken, 'eyJ[A-Za-z0-9+/=_-]+').Value
    if (-not $token) { throw 'Token không đúng dạng, phải bắt đầu bằng eyJ.' }
    $json = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($token.PadRight([Math]::Ceiling($token.Length / 4) * 4, '=')))
    $tunnelId = ($json | ConvertFrom-Json).t
    if ($state.TunnelId -ne $tunnelId) { $state.TunnelId = $tunnelId; $state.ShopServiceId = '' }
    Save-State
    if (-not (Get-Command cloudflared.exe -ErrorAction SilentlyContinue)) {
        & winget.exe install --id Cloudflare.cloudflared --exact --accept-source-agreements --accept-package-agreements | Out-Host
        $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
    }
    & cloudflared.exe service install $token
    if ($LASTEXITCODE -ne 0) { throw 'Không cài được dịch vụ cloudflared.' }
}
if (-not $state.TunnelId) { throw 'Máy này đã có dịch vụ cloudflared của việc khác. Gỡ bằng "cloudflared service uninstall" rồi chạy lại.' }
if (-not $state.ShopServiceId) {
    # Chỉ mở đúng cổng API trên chính máy này, không mở phần còn lại của mạng cửa hàng
    $output = Invoke-Wrangler @('vpc', 'service', 'create', 'hardwarehub-shop', '--type', 'http', '--http-port', '5180', '--ipv4', '127.0.0.1', '--tunnel-id', $state.TunnelId)
    $state.ShopServiceId = [regex]::Match($output, "service: ($guid)").Groups[1].Value
    if (-not $state.ShopServiceId) { throw 'Không đọc được mã dịch vụ VPC.' }
    Save-State
}

Write-Host '5/6 Đưa web lên Cloudflare...'
$secrets = @{ OWNER_EMAILS = $OwnerEmails }
if (-not $state.AccessAud) {
    # Chưa có thông tin Access thì cổng từ chối mọi yêu cầu, nên đưa lên trước vẫn an toàn
    $address = Publish-Worker 'gateway' $secrets
    Write-Host "Web đã lên $address nhưng chưa mở. Bật lớp chặn email theo docs/truy-cap-tu-xa.md, bước 5, rồi điền:" -ForegroundColor Yellow
    $team = (Read-Host 'Team domain (dạng ten.cloudflareaccess.com)').Trim().TrimEnd('/') -replace '^https://', ''
    $aud = (Read-Host 'Application Audience (AUD) Tag').Trim()
    if ($team -notlike '*.cloudflareaccess.com' -or $aud -notmatch '^[0-9a-f]{64}$') { throw 'Team domain hoặc AUD không đúng dạng. Chạy lại script để điền lại.' }
    $state.TeamDomain = "https://$team"
    $state.AccessAud = $aud
    Save-State
}
$address = Publish-Worker 'gateway' $secrets

Write-Host '6/6 Bật gửi bản sao báo cáo và kiểm tra...'
Set-ServiceSettings @{ ReportCopy__Url = $ingest; ReportCopy__Key = "$key" }
# Người lạ không được nhận dữ liệu: phải bị chuyển sang trang xác nhận email hoặc bị từ chối
$request = [Net.HttpWebRequest]::Create("$address/api/v1/setup")
$request.AllowAutoRedirect = $false
try { $status = [int]$request.GetResponse().StatusCode } catch [Net.WebException] { $status = [int]$_.Exception.Response.StatusCode }
if ($status -eq 200) { throw "Cổng đang mở cho người lạ. Tắt ngay Worker 'hardwarehub' trên trang Cloudflare rồi xem lại bước 5." }
Write-Host "Xong. Mở $address bằng email được phép." -ForegroundColor Green
Write-Host 'Tắt chế độ Sleep của máy này để web không mất kết nối.'
