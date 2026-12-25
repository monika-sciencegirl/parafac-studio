<#
  Builds and installs PARAFAC Studio on this computer.
    .\setup.ps1                          build, test, install, start the app
    .\setup.ps1 -Data "D:\MyEEMs"        also run the analysis on a real data folder
    .\setup.ps1 -MakeInstaller           also make PARAFAC_Studio_Setup.exe to share with others
#>
param([string]$Data = "", [switch]$MakeInstaller, [switch]$NoStart)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Update-Path { $env:Path = [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User") }
function Has-Sdk { if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { return $false }; return [bool](dotnet --list-sdks | Where-Object { $_ -match '^(\d+)\.' -and [int]$Matches[1] -ge 10 }) }

Step "1 of 5  Microsoft .NET SDK 10 or newer"
if (-not (Has-Sdk)) {
    if (Get-Command winget -ErrorAction SilentlyContinue) {
        Write-Host "Installing it now. Click Yes if Windows asks for permission."
        winget install --id Microsoft.DotNet.SDK.10 --exact --source winget --accept-source-agreements --accept-package-agreements
        Update-Path
    }
    if (-not (Has-Sdk)) {
        Start-Process "https://dotnet.microsoft.com/download/dotnet/10.0"
        Write-Host "The download page is open. Install the .NET 10 SDK, open a new PowerShell window, and run this script again." -ForegroundColor Yellow
        exit 1
    }
}
Write-Host "Found."

Step "2 of 5  Building"
$rid = if ($env:PROCESSOR_ARCHITECTURE -eq "ARM64") { "win-arm64" } else { "win-x64" }
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
dotnet publish src\ParafacStudio.Cli -c Release -r $rid --self-contained true -o dist\cli
if ($LASTEXITCODE -ne 0) { throw "The terminal tool could not be built. Read the first error above." }
dotnet publish src\ParafacStudio.App -c Release -r $rid --self-contained true -o dist\app
if ($LASTEXITCODE -ne 0) { throw "The Windows app could not be built. Read the first error above." }

Step "3 of 5  Testing with simulated data that has a known answer"
& dist\cli\parafac.exe selftest
if ($LASTEXITCODE -ne 0) { throw "The self-test failed, so nothing was installed." }

Step "4 of 5  Installing for this user"
$target = Join-Path $env:LOCALAPPDATA "Programs\ParafacStudio"
if (Get-Process ParafacStudio -ErrorAction SilentlyContinue) { throw "PARAFAC Studio is open. Close it and run this script again." }
foreach ($part in "app", "cli") { if (Test-Path "$target\$part") { Remove-Item "$target\$part" -Recurse -Force } }   # keep the uninstaller of the Setup file
New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item dist\app, dist\cli $target -Recurse
$shell = New-Object -ComObject WScript.Shell
foreach ($place in "Desktop", "Programs") {
    $link = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath($place)) "PARAFAC Studio.lnk"))
    $link.TargetPath = Join-Path $target "app\ParafacStudio.exe"; $link.Save()
}
$cli = Join-Path $target "cli"; $userPath = [string][Environment]::GetEnvironmentVariable("Path", "User")
if (($userPath -split ";") -notcontains $cli) { [Environment]::SetEnvironmentVariable("Path", ($userPath.TrimEnd(";") + ";" + $cli).TrimStart(";"), "User") }
Write-Host "Installed in $target"

Step "5 of 5  Extras"
if ($MakeInstaller) {
    function Find-Inno { Get-ChildItem "${env:ProgramFiles(x86)}\Inno Setup *\ISCC.exe", "$env:ProgramFiles\Inno Setup *\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup *\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1 }
    if (-not (Find-Inno) -and (Get-Command winget -ErrorAction SilentlyContinue)) { winget install --id JRSoftware.InnoSetup --exact --source winget --accept-source-agreements --accept-package-agreements }
    $iscc = Find-Inno
    if ($iscc) { & $iscc.FullName installer.iss; if ($LASTEXITCODE -eq 0) { Write-Host "Setup file: $PSScriptRoot\dist\PARAFAC_Studio_Setup.exe" } else { Write-Warning "The Setup file could not be made. The app itself is installed." } }
    else { Write-Warning "Inno Setup was not found, so no Setup file was made. The app itself is installed. Get it from https://jrsoftware.org/isdl.php" }
}
if ($Data) { & "$cli\parafac.exe" scan $Data; & "$cli\parafac.exe" run $Data }
Write-Host "`nReady. Start PARAFAC Studio from the desktop, or type parafac in a new terminal window." -ForegroundColor Green
if (-not $NoStart) { if ($Data) { Start-Process "$target\app\ParafacStudio.exe" -ArgumentList "`"$($Data.TrimEnd('\'))`"" } else { Start-Process "$target\app\ParafacStudio.exe" } }
