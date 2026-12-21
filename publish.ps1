# Dağıtım paketi üretir: .\publish.ps1
# Çıktı: publish\DeskWidgets.exe (tek dosya, .NET gerektirmez) ve publish\DeskWidgets-<sürüm>-win-x64.zip
param([string]$OutputDirectory = 'publish')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet publish src/DeskWidgets -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -o $OutputDirectory
if ($LASTEXITCODE -ne 0) { throw 'Yayın derlemesi başarısız.' }

$surum = ([xml](Get-Content src/DeskWidgets/DeskWidgets.csproj)).Project.PropertyGroup.Version
$zip = Join-Path $OutputDirectory "DeskWidgets-$surum-win-x64.zip"
$exe = Join-Path $OutputDirectory 'DeskWidgets.exe'
$guideLineLicense = Join-Path $OutputDirectory 'GuideLine.LICENSE.txt'
Copy-Item -LiteralPath src\ThirdParty\GuideLine\LICENSE -Destination $guideLineLicense -Force
Compress-Archive -Path $exe, dist\Kur.cmd, dist\Kaldir.cmd, dist\kur.ps1, dist\OKUBENI.txt, LICENSE, $guideLineLicense -DestinationPath $zip -Force
Get-Item $exe, $zip | ForEach-Object { '{0}  {1:N1} MB' -f $_.FullName, ($_.Length / 1MB) }
