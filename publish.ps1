# Dağıtım dosyalarını üretir: .\publish.ps1
# GitHub sürümüne üçü de eklenir: DeskWidgets-Setup.exe, DeskWidgets-win-x64.zip, SHA256SUMS.txt
# Kurucu adları sabit bekler; .NET 8 eksikse kendisi indirir.
param([string]$OutputDirectory = 'publish')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$app = Join-Path $OutputDirectory 'uygulama'
if (Test-Path $app) { Remove-Item -LiteralPath $app -Recurse -Force }
dotnet publish src/DeskWidgets -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -o $app
if ($LASTEXITCODE -ne 0) { throw 'Yayın derlemesi başarısız.' }
Remove-Item (Join-Path $app '*.xml')
dotnet build installer/DeskWidgets.Setup.csproj -c Release -o (Join-Path $OutputDirectory 'kurucu')
if ($LASTEXITCODE -ne 0) { throw 'Kurucu derlenemedi.' }

$setup = Join-Path $OutputDirectory 'DeskWidgets-Setup.exe'
$zip = Join-Path $OutputDirectory 'DeskWidgets-win-x64.zip'
Copy-Item (Join-Path $OutputDirectory 'kurucu\DeskWidgets-Setup.exe') $setup -Force
Copy-Item -LiteralPath src\ThirdParty\GuideLine\LICENSE -Destination (Join-Path $app 'GuideLine.LICENSE.txt') -Force
Copy-Item LICENSE $app -Force
Compress-Archive -Path (Join-Path $app '*') -DestinationPath $zip -Force
$sums = foreach ($file in $setup, $zip) { '{0}  {1}' -f (Get-FileHash $file -Algorithm SHA256).Hash.ToLower(), (Split-Path $file -Leaf) }
Set-Content (Join-Path $OutputDirectory 'SHA256SUMS.txt') $sums -Encoding ascii
Get-Item $setup, $zip | ForEach-Object { '{0}  {1:N2} MB' -f $_.FullName, ($_.Length / 1MB) }
