#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Cài (hoặc cập nhật) máy chủ HardwareHub thành dịch vụ Windows tự chạy khi mở máy.
.DESCRIPTION
  Dịch vụ chạy bằng tài khoản ảo riêng NT SERVICE\HardwareHubApi, chỉ có quyền trên CSDL HardwareHub và thư mục sao lưu.
  API chỉ nghe ở http://127.0.0.1:5180, không mở cổng ra mạng.
.EXAMPLE
  .\deploy\install-api.ps1
  .\deploy\install-api.ps1 -LogHubApiKey <khóa>     # gửi log sang LogHub
  .\deploy\install-api.ps1 -Uninstall                # gỡ dịch vụ, giữ nguyên dữ liệu
#>
param(
    [string]$SqlServer = '.',
    [string]$Database = 'HardwareHub',
    [string]$InstallDir = (Join-Path $env:ProgramFiles 'HardwareHub\Api'),
    [string]$BackupDir = 'C:\HardwareHub\Backup',
    [string]$LogHubApiKey = '',
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$service = 'HardwareHubApi'
$account = "NT SERVICE\$service"
$url = 'http://127.0.0.1:5180'

# Node cài bằng nvm có khi chỉ có npm.exe. Không gọi "npm" trơn vì có thể trúng npm.ps1, bị chính sách chạy script chặn.
function Find-Tool([string]$Name) {
    $tool = Get-Command "$Name.cmd", "$Name.exe" -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $tool) { throw "Không tìm thấy $Name. Cài Node.js 22.18 trở lên rồi mở lại PowerShell." }
    $tool.Source
}
if (-not $Uninstall) { $npm = Find-Tool 'npm' } # thiếu Node thì dừng ở đây, khi dịch vụ cũ còn đang chạy

$existing = Get-Service $service -ErrorAction SilentlyContinue
if ($existing -and $existing.Status -ne 'Stopped') {
    Stop-Service $service
    $existing.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(40))
}
if ($Uninstall) {
    if ($existing) { & sc.exe delete $service | Out-Null }
    Write-Host "Đã gỡ dịch vụ $service. Dữ liệu và bản sao lưu vẫn còn."
    return
}

Write-Host 'Đóng gói web quản trị...'
Push-Location (Join-Path $PSScriptRoot '..\web')
try {
    & $npm ci
    if ($LASTEXITCODE -ne 0) { throw 'Không tải được thư viện cho web. Máy cần Node.js 22.18 trở lên và có mạng.' }
    & $npm run build
    if ($LASTEXITCODE -ne 0) { throw 'Đóng gói web thất bại.' }
}
finally { Pop-Location }

Write-Host 'Đóng gói máy chủ...'
$project = Join-Path $PSScriptRoot '..\src\HardwareHub.Api\HardwareHub.Api.csproj'
& dotnet publish $project -c Release -r win-x64 --self-contained -o $InstallDir
if ($LASTEXITCODE -ne 0) { throw 'Đóng gói thất bại.' }

if (-not $existing) {
    & sc.exe create $service binPath= "`"$InstallDir\HardwareHub.Api.exe`"" start= delayed-auto obj= $account DisplayName= 'HardwareHub API' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Không tạo được dịch vụ.' }
    # Lỗi thì tự chạy lại sau 5 giây
    & sc.exe failure $service reset= 86400 actions= restart/5000/restart/5000/restart/60000 | Out-Null
}

# Đường dẫn có dấu cách phải nằm trong ngoặc kép; đặt cả khi cài lại vì -InstallDir có thể đã đổi
$changed = Get-CimInstance Win32_Service -Filter "Name='$service'" |
    Invoke-CimMethod -MethodName Change -Arguments @{ PathName = "`"$InstallDir\HardwareHub.Api.exe`"" }
if ($changed.ReturnValue -ne 0) { throw "Không đặt được đường dẫn dịch vụ (mã $($changed.ReturnValue))." }

# Cấu hình riêng của máy này nằm trong biến môi trường của dịch vụ, không ghi vào repo
$settings = @("ConnectionStrings__HardwareHub=Server=$SqlServer;Database=$Database;Trusted_Connection=True;TrustServerCertificate=True", "Backup__Folder=$BackupDir")
if ($LogHubApiKey) { $settings += "LogHub__ApiKey=$LogHubApiKey" }
# Cài lại thì giữ các mục đã đặt trước đó (khóa LogHub, bản sao báo cáo do setup-cloud.ps1 đặt)
$serviceKey = "HKLM:\SYSTEM\CurrentControlSet\Services\$service"
$names = $settings | ForEach-Object { $_.Split('=')[0] }
$previous = @((Get-ItemProperty $serviceKey -Name Environment -ErrorAction SilentlyContinue).Environment | Where-Object { $_ -and $_.Split('=')[0] -notin $names })
Set-ItemProperty $serviceKey -Name Environment -Type MultiString -Value ([string[]]($settings + $previous))

Write-Host 'Cấp quyền SQL Server và thư mục sao lưu...'
$connection = New-Object System.Data.SqlClient.SqlConnection "Server=$SqlServer;Database=master;Trusted_Connection=True;TrustServerCertificate=True"
$connection.Open()
try {
    $command = $connection.CreateCommand()
    $command.CommandText = @"
DECLARE @sql nvarchar(max);
IF SUSER_ID(@account) IS NULL
BEGIN SET @sql = N'CREATE LOGIN ' + QUOTENAME(@account) + N' FROM WINDOWS'; EXEC(@sql); END
IF DB_ID(@database) IS NULL
BEGIN SET @sql = N'CREATE DATABASE ' + QUOTENAME(@database); EXEC(@sql); END
SET @sql = N'USE ' + QUOTENAME(@database) + N';
IF USER_ID(' + QUOTENAME(@account, '''') + N') IS NULL CREATE USER ' + QUOTENAME(@account) + N';
ALTER ROLE db_owner ADD MEMBER ' + QUOTENAME(@account) + N';';
EXEC(@sql);
"@
    [void]$command.Parameters.AddWithValue('@account', $account)
    [void]$command.Parameters.AddWithValue('@database', $Database)
    [void]$command.ExecuteNonQuery()
}
finally { $connection.Dispose() }

New-Item -ItemType Directory -Force $BackupDir | Out-Null
& icacls.exe $BackupDir /grant "${account}:(OI)(CI)M" | Out-Null

Start-Service $service
Write-Host 'Đợi máy chủ sẵn sàng...'
for ($i = 0; $i -lt 60; $i++) {
    try {
        Invoke-RestMethod "$url/health" -TimeoutSec 2 | Out-Null
        Write-Host "Xong. Máy chủ đang chạy ở $url" -ForegroundColor Green
        return
    }
    catch { Start-Sleep -Seconds 1 }
}
throw "Dịch vụ đã cài nhưng chưa sẵn sàng. Xem log ở $env:ProgramData\HardwareHub\logs."
