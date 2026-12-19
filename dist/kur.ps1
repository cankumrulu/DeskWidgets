# DeskWidgets'i bu kullanıcıya kurar (yönetici izni istemez, hiçbir şey indirmez).
# Kaldırmak için: Kaldir.cmd. Ayarlar (%AppData%\DeskWidgets) her iki durumda da korunur.
param([switch]$Kaldir)
$ErrorActionPreference = 'Stop'
$hedef = Join-Path $env:LOCALAPPDATA 'Programs\DeskWidgets'
$exe = Join-Path $hedef 'DeskWidgets.exe'
$kisayol = Join-Path ([Environment]::GetFolderPath('Programs')) 'DeskWidgets.lnk'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

# Çalışan kopyayı kapat. Görev çubuğu bekçisine dokunulmaz: asıl uygulama kapanınca çubuğu geri getirip kendi çıkar.
Get-CimInstance Win32_Process -Filter "Name='DeskWidgets.exe'" |
    Where-Object { $_.CommandLine -notmatch 'watch' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
for ($i = 0; $i -lt 20 -and (Get-Process DeskWidgets -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 250 }

if ($Kaldir) {
    if (Test-Path $kisayol) { Remove-Item $kisayol }
    if (Get-ItemProperty $run -Name DeskWidgets -ErrorAction SilentlyContinue) { Remove-ItemProperty $run -Name DeskWidgets }
    if (Test-Path $exe) { Remove-Item $exe }
    Write-Host 'DeskWidgets kaldırıldı. Ayarların %AppData%\DeskWidgets klasöründe duruyor.'
    return
}

$kaynak = Join-Path $PSScriptRoot 'DeskWidgets.exe'
if (-not (Test-Path $kaynak)) { Write-Host 'DeskWidgets.exe bulunamadı. Zip dosyasını önce bir klasöre çıkar, sonra Kur.cmd dosyasını çalıştır.'; exit 1 }
New-Item -ItemType Directory -Force $hedef | Out-Null
Copy-Item $kaynak $exe -Force
Unblock-File $exe

$link = (New-Object -ComObject WScript.Shell).CreateShortcut($kisayol)
$link.TargetPath = $exe
$link.WorkingDirectory = $hedef
$link.Save()

# "Windows ile başlat" açıksa yeni konumu göstersin.
if (Get-ItemProperty $run -Name DeskWidgets -ErrorAction SilentlyContinue) { Set-ItemProperty $run -Name DeskWidgets -Value "`"$exe`"" }

Start-Process $exe
Write-Host 'DeskWidgets kuruldu ve açıldı. Başlat menüsünde "DeskWidgets" adıyla bulabilirsin.'
