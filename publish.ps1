# Dağıtım paketi üretir: .\publish.ps1
# Çıktı: publish\DeskWidgets.exe (tek dosya, .NET gerektirmez) ve publish\DeskWidgets-<sürüm>-win-x64.zip
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet publish src/DeskWidgets -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
if ($LASTEXITCODE -ne 0) { throw 'Yayın derlemesi başarısız.' }

$surum = ([xml](Get-Content src/DeskWidgets/DeskWidgets.csproj)).Project.PropertyGroup.Version
$zip = "publish\DeskWidgets-$surum-win-x64.zip"
Compress-Archive -Path publish\DeskWidgets.exe, dist\Kur.cmd, dist\Kaldir.cmd, dist\kur.ps1, dist\OKUBENI.txt, LICENSE -DestinationPath $zip -Force
Get-Item publish\DeskWidgets.exe, $zip | ForEach-Object { '{0}  {1:N1} MB' -f $_.FullName, ($_.Length / 1MB) }
