#Requires -RunAsAdministrator
<#
.SYNOPSIS
Installs PostgreSQL 17 and creates the empty database for Fleet.

.DESCRIPTION
Run it once, on the computer that will hold the database, from an elevated PowerShell:

    powershell -ExecutionPolicy Bypass -File .\install-postgres.ps1

The script downloads and installs PostgreSQL 17 (no winget needed), creates the user and the database and prints the values for the Fleet
settings window (the password is also copied to the clipboard). It writes no password to a file.
By default the database accepts connections from this computer only. Use -AllowNetwork when the mechanic and the
administrator work on different computers.

.PARAMETER AdminPassword
The password of the "postgres" user. Needed only when PostgreSQL 17 is already installed.

.PARAMETER AllowNetwork
Lets the computers of the local network (private address ranges) connect to the database, opens port 5432 in the firewall
for the private and domain networks.

.PARAMETER Database
The name of the database to create. The default is fleet.

.PARAMETER User
The name of the user that owns the database. The default is fleet_app.

.PARAMETER Pause
Waits for a key at the end so that a window opened by the installer stays readable.
#>
[CmdletBinding()]
param(
    [string] $AdminPassword,
    [switch] $AllowNetwork,
    [string] $Database = 'fleet',
    [string] $User = 'fleet_app',
    [switch] $Pause
)

$ErrorActionPreference = 'Stop'

# When the installer starts the script its window closes at the end, so with -Pause it waits for a key, errors included.
trap {
    Write-Output "ERROR: $($_.Exception.Message)"
    if ($Pause) { Read-Host 'Press Enter to close this window' | Out-Null }
    exit 1
}

foreach ($name in @($Database, $User)) {
    if ($name -notmatch '^[a-z_][a-z0-9_]{0,62}$') {
        throw "'$name' is not a valid name. Use lower case letters, digits and underscores."
    }
}

function New-Secret {
    $bytes = New-Object byte[] 48
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    return ([Convert]::ToBase64String($bytes) -replace '[^A-Za-z0-9]', '').Substring(0, 24)
}

$serviceName = 'postgresql-x64-17'
$service = Get-Service -Name $serviceName -ErrorAction SilentlyContinue

if (-not $service) {
    if (-not $AdminPassword) { $AdminPassword = New-Secret }
    # The official installer of PostgreSQL 17 by EDB, downloaded directly (no winget needed) and checked against its published SHA-256 sum.
    $installerUrl = 'https://get.enterprisedb.com/postgresql/postgresql-17.4-1-windows-x64.exe'
    $installerHash = '1BBE7EB8D302D761ED1E651884CCDB161F7DDEA1296088BD051EC1F4FFB233ED'
    $installer = Join-Path $env:TEMP 'postgresql-17.4-1-windows-x64.exe'
    if (-not (Test-Path $installer) -or (Get-FileHash $installer -Algorithm SHA256).Hash -ne $installerHash) {
        Write-Output 'Downloading PostgreSQL 17 (about 340 MB). This takes a few minutes.'
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $installerUrl -OutFile $installer -UseBasicParsing
    }
    if ((Get-FileHash $installer -Algorithm SHA256).Hash -ne $installerHash) {
        Remove-Item $installer -ErrorAction SilentlyContinue
        throw 'The downloaded PostgreSQL installer does not match its published checksum and was deleted. Check the internet connection and run the script again.'
    }
    Write-Output 'Installing PostgreSQL 17. This takes a few minutes.'
    $process = Start-Process -FilePath $installer -ArgumentList '--mode', 'unattended', '--unattendedmodeui', 'none', '--superpassword', $AdminPassword, '--serverport', '5432' -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "The PostgreSQL installer failed (exit code $($process.ExitCode))." }
    $service = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
    if (-not $service) { throw 'PostgreSQL was installed but its service was not found.' }
}
elseif (-not $AdminPassword) {
    throw 'PostgreSQL 17 is already installed. Run the script again with -AdminPassword <the password of the postgres user>.'
}

if ($service.Status -ne 'Running') { Start-Service -Name $serviceName }
$service.WaitForStatus('Running', [TimeSpan]::FromSeconds(60))

$psql = Join-Path $env:ProgramFiles 'PostgreSQL\17\bin\psql.exe'
if (-not (Test-Path $psql)) { throw "psql was not found at $psql." }

function Invoke-Sql {
    param([string] $Sql)
    $env:PGPASSWORD = $AdminPassword
    try {
        $output = & $psql --host localhost --port 5432 --username postgres --dbname postgres --no-psqlrc --tuples-only --no-align --command $Sql 2>&1
        if ($LASTEXITCODE -ne 0) { throw "psql failed: $output" }
        return ($output | Out-String).Trim()
    }
    finally {
        Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    }
}

# The server may need a moment after the installer to accept connections.
$ready = $false
for ($i = 0; $i -lt 20 -and -not $ready; $i++) {
    try { Invoke-Sql 'SELECT 1' | Out-Null; $ready = $true } catch { Start-Sleep -Seconds 3 }
}
if (-not $ready) { throw 'PostgreSQL does not accept connections. Check the -AdminPassword value.' }

$userPassword = New-Secret
if ((Invoke-Sql "SELECT 1 FROM pg_roles WHERE rolname = '$User'") -eq '1') {
    Invoke-Sql "ALTER ROLE $User WITH LOGIN PASSWORD '$userPassword'" | Out-Null
}
else {
    Invoke-Sql "CREATE ROLE $User WITH LOGIN PASSWORD '$userPassword'" | Out-Null
}
if ((Invoke-Sql "SELECT 1 FROM pg_database WHERE datname = '$Database'") -ne '1') {
    Invoke-Sql "CREATE DATABASE $Database OWNER $User" | Out-Null
}

if ($AllowNetwork) {
    $hba = Invoke-Sql 'SHOW hba_file'
    $rules = @(
        "host    $Database    $User    10.0.0.0/8        scram-sha-256",
        "host    $Database    $User    172.16.0.0/12     scram-sha-256",
        "host    $Database    $User    192.168.0.0/16    scram-sha-256"
    )
    if (-not (Select-String -Path $hba -Pattern "^host\s+$Database\s+$User\s+192\.168\.0\.0/16" -Quiet)) {
        Add-Content -Path $hba -Value $rules
    }
    Invoke-Sql "ALTER SYSTEM SET listen_addresses = '*'" | Out-Null
    if (-not (Get-NetFirewallRule -DisplayName 'Fleet PostgreSQL' -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName 'Fleet PostgreSQL' -Direction Inbound -Protocol TCP -LocalPort 5432 -Action Allow -Profile Private, Domain | Out-Null
    }
    Restart-Service -Name $serviceName
    $service.WaitForStatus('Running', [TimeSpan]::FromSeconds(60))
}

$hostName = if ($AllowNetwork) { $env:COMPUTERNAME } else { 'localhost' }
Set-Clipboard -Value $userPassword

Write-Output ''
Write-Output 'Done. Enter these values in the Fleet settings window:'
Write-Output "  Host:     $hostName"
Write-Output '  Port:     5432'
Write-Output "  Database: $Database"
Write-Output "  User:     $User"
Write-Output "  Password: $userPassword   (copied to the clipboard; it is not saved anywhere else)"
if (-not $AllowNetwork) {
    Write-Output ''
    Write-Output 'Only this computer can connect. For other computers run the script again with -AllowNetwork.'
}
if ($Pause) { Read-Host 'Press Enter to close this window' | Out-Null }
