[CmdletBinding()]
param(
    [string]$DatabaseName = 'UniAssets_Local',
    [switch]$Demo,
    [string]$DotnetPath,
    [string]$NodePath
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$runRoot = Join-Path $projectRoot '.local/local-run'
New-Item -ItemType Directory -Force -Path $runRoot | Out-Null
function Resolve-Tool([string]$Explicit, [string[]]$Candidates, [string]$Name) {
    if ($Explicit) { if (!(Test-Path -LiteralPath $Explicit)) { throw "Khong tim thay $Name tai $Explicit" }; return (Resolve-Path -LiteralPath $Explicit).Path }
    foreach ($candidate in $Candidates) { if ($candidate -and (Test-Path -LiteralPath $candidate)) { return (Resolve-Path -LiteralPath $candidate).Path } }
    throw "Can cai $Name. Xem huong dan trong README.md."
}
$globalDotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
$globalNode = (Get-Command node -ErrorAction SilentlyContinue).Source
$privateSdk = Join-Path (Split-Path -Parent $projectRoot) '.local/central-equipment/dotnet/dotnet.exe'
$dotnet = Resolve-Tool $DotnetPath @((Join-Path $projectRoot '.local/dotnet/dotnet.exe'), $privateSdk, $globalDotnet) '.NET SDK 10'
$node = Resolve-Tool $NodePath @((Join-Path $projectRoot '.local/node/node.exe'), $globalNode) 'Node.js 24.15 - 24.x'
$npmCommand = Get-Command npm.cmd -ErrorAction SilentlyContinue
if (!$npmCommand) { throw 'Can cai npm 11 (kem bo cai Node.js 24).' }
$npmCli = Join-Path (Split-Path -Parent $npmCommand.Source) 'node_modules/npm/bin/npm-cli.js'
if (!(Test-Path -LiteralPath $npmCli)) { throw 'Khong tim thay npm-cli.js. Hay cai lai Node.js 24 kem npm.' }
$env:DOTNET_ROOT = Split-Path -Parent $dotnet
$env:DOTNET_CLI_HOME = Join-Path $projectRoot '.local/dotnet-home'
$env:PATH = (Split-Path -Parent $dotnet) + ';' + (Split-Path -Parent $node) + ';' + $env:PATH
$nodeVersion = [version]((& $node --version).Trim().TrimStart('v'))
if ($nodeVersion.Major -ne 24 -or $nodeVersion -lt [version]'24.15.0') { throw 'Du an can Node.js >=24.15 va <25. Hay cai Node.js 24 ban moi hoac truyen -NodePath.' }
if ($DatabaseName -notmatch '^[A-Za-z0-9_]+$') { throw 'Ten database chi gom chu, so va dau gach duoi.' }
function Ready([string]$Url) { try { return (Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200 } catch { return $false } }
function Wait-Ready([string]$Url, [int]$Seconds) {
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    do { if (Ready $Url) { return }; Start-Sleep -Milliseconds 500 } while ([DateTime]::UtcNow -lt $deadline)
    throw "Chua khoi dong duoc $Url. Xem cac tep log tai $runRoot"
}
function Check-Port([int]$Port) {
    foreach ($listener in @(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue)) {
        $process = Get-CimInstance Win32_Process -Filter "ProcessId=$($listener.OwningProcess)"
        if (([string]$process.CommandLine).IndexOf($projectRoot, [StringComparison]::OrdinalIgnoreCase) -lt 0) { throw "Cong $Port dang duoc ung dung khac su dung." }
    }
}
Check-Port 5180
Check-Port 4200
$apiReady = Ready 'http://127.0.0.1:5180/health/ready'
$webReady = Ready 'http://127.0.0.1:4200/'
if ($apiReady -and $webReady) { Write-Output 'Du an da chay: http://127.0.0.1:4200/ (giu nguyen database cua phien dang chay).'; return }
$apiRoot = Join-Path $projectRoot 'src/UniAssets.Api'
$webRoot = Join-Path $projectRoot 'web'
$started = @()
Push-Location $projectRoot
try {
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ConnectionStrings__Main = "Server=(localdb)\MSSQLLocalDB;Database=$DatabaseName;Integrated Security=true;TrustServerCertificate=true"
    $env:Auth__Issuer = 'http://127.0.0.1:5180/'
    $env:Auth__WebOrigin = 'http://127.0.0.1:4200'
    $env:Auth__AllowDevelopmentHttp = 'true'
    if (!$apiReady) {
        & $dotnet restore UniAssets.sln
        if ($LASTEXITCODE -ne 0) { throw 'Khong khoi phuc duoc thu vien .NET.' }
        & $dotnet build UniAssets.sln --no-restore --configuration Debug --verbosity quiet
        if ($LASTEXITCODE -ne 0) { throw 'Backend build that bai.' }
        $apiDll = Join-Path $apiRoot 'bin/Debug/net10.0/UniAssets.Api.dll'
        $initialize = '--migrate'
        if ($Demo) { $initialize = '--seed-demo' }
        Push-Location $apiRoot
        try { & $dotnet $apiDll $initialize; if ($LASTEXITCODE -ne 0) { throw 'Khong khoi tao duoc SQL Server. Hay cai SQL Server Express LocalDB.' } }
        finally { Pop-Location }
        $apiProcess = Start-Process -FilePath $dotnet -ArgumentList @(('"' + $apiDll + '"'), '--urls', 'http://127.0.0.1:5180') -WorkingDirectory $apiRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runRoot 'api.stdout.log') -RedirectStandardError (Join-Path $runRoot 'api.stderr.log')
        $started += $apiProcess
        $apiProcess.Id | Set-Content -LiteralPath (Join-Path $runRoot 'api.pid')
        Wait-Ready 'http://127.0.0.1:5180/health/ready' 60
    }
    if (!$webReady) {
        if (!(Test-Path -LiteralPath (Join-Path $webRoot 'node_modules/@angular/cli/bin/ng.js'))) {
            Push-Location $webRoot
            try { & $node $npmCli ci; if ($LASTEXITCODE -ne 0) { throw 'Khong cai duoc thu vien giao dien.' } }
            finally { Pop-Location }
        }
        $cli = Join-Path $webRoot 'node_modules/@angular/cli/bin/ng.js'
        $webProcess = Start-Process -FilePath $node -ArgumentList @(('"' + $cli + '"'), 'serve', '--host', '127.0.0.1', '--port', '4200', '--proxy-config', 'proxy.conf.json') -WorkingDirectory $webRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runRoot 'web.stdout.log') -RedirectStandardError (Join-Path $runRoot 'web.stderr.log')
        $started += $webProcess
        $webProcess.Id | Set-Content -LiteralPath (Join-Path $runRoot 'web.pid')
        Wait-Ready 'http://127.0.0.1:4200/' 90
    }
    Write-Output 'Da san sang: http://127.0.0.1:4200/'
    if (!$apiReady) { Write-Output "Database: $DatabaseName" }
    if ($Demo -and !$apiReady) { Write-Output 'Tai khoan demo: quanly.demo@uniassets.local | Mat khau: UniAssets@2026' }
} catch {
    foreach ($process in $started) { if (!$process.HasExited) { & "$env:SystemRoot/System32/taskkill.exe" /PID $process.Id /T /F | Out-Null } }
    throw
} finally { Pop-Location }
