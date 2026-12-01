# Publishes Argeus BTC Lab and refreshes the desktop shortcut.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dotnet = Join-Path $root '.tools\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'

$target = Join-Path $env:LOCALAPPDATA 'Programs\Argeus BTC Lab Sensors'
Get-Process ArgeusBTCLab -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$target*" } | ForEach-Object { Stop-Process -Id $_.Id }

& $dotnet publish (Join-Path $root 'src\ArgeusBTC.Desktop') -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=false -o $target -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

$exe = Join-Path $target 'ArgeusBTCLab.exe'
$lnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Argeus BTC Lab.lnk'
$shell = New-Object -ComObject WScript.Shell
$s = $shell.CreateShortcut($lnk)
$s.TargetPath = $exe
$s.WorkingDirectory = $target
$s.IconLocation = "$exe,0"
$s.Description = 'Argeus BTC Lab — vista previa de interfaz (no mina)'
$s.Save()
"Publicado en: $target"
"Acceso directo: $lnk"
