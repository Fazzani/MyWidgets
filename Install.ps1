$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$tools = Join-Path $PSScriptRoot '.tools'
New-Item -ItemType Directory -Force $tools | Out-Null
$bundle = Join-Path $tools WidgetCanvas.msixbundle
if (!(Test-Path $bundle)) {
    Invoke-WebRequest 'https://github.com/shanselman/WidgetCanvas/releases/download/v0.8.0/WidgetCanvas-v0.8.0.msixbundle' -OutFile $bundle
}
if ((Get-FileHash $bundle).Hash -ne 'b70c317fb04e25eb48b1dbfc3c42ba77643339dcd093788f07ba29cf73c65442' -or
    (Get-AuthenticodeSignature $bundle).Status -ne 'Valid') { throw 'Invalid Widget Canvas bundle' }
if (!(Get-AppxPackage WindowsWidgetsWithAI.WidgetHost)) { Add-AppxPackage -Path $bundle }
tar -xf $bundle -C $tools WidgetCanvas-x64.msix
if ($LASTEXITCODE) { throw 'Bundle extraction failed' }
tar -xf "$tools/WidgetCanvas-x64.msix" -C $tools WidgetCore.dll
if ($LASTEXITCODE) { throw 'WidgetCore extraction failed' }
$client = Join-Path $tools cloudflared.exe
if (!(Test-Path $client)) {
    Invoke-WebRequest 'https://github.com/cloudflare/cloudflared/releases/download/2026.12.2/cloudflared-windows-amd64.exe' -OutFile $client
}
if ((Get-FileHash $client).Hash -ne '6957105acaf646bd45a85f651057bde93738a7124dc41d6324f8abfe530a7264' -or
    (Get-AuthenticodeSignature $client).Status -ne 'Valid') { throw 'Invalid cloudflared binary' }

$folder = Join-Path $PSScriptRoot 'bin/Release/net11.0-windows'
Get-Process MyWidgets -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq "$folder\MyWidgets.exe" } | Stop-Process
dotnet build -c Release
if ($LASTEXITCODE) { throw 'Build failed' }

Copy-Item $client "$folder/cloudflared.exe" -Force
dotnet "$folder/MyWidgets.dll" --test
if ($LASTEXITCODE) { throw 'Checks failed' }
dotnet "$folder/MyWidgets.dll" --install
if ($LASTEXITCODE) { throw 'Widget registration failed' }
$startup = [Environment]::GetFolderPath('Startup')
$link = (New-Object -ComObject WScript.Shell).CreateShortcut("$startup/MyWidgets.lnk")
$link.TargetPath = "$folder\MyWidgets.exe"
$link.WorkingDirectory = $PSScriptRoot
$link.Arguments = '--desktop'
$link.Save()
Start-Process "$startup/MyWidgets.lnk"
