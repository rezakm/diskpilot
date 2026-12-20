# Builds everything:  dist\DiskPilot.exe  (portable app)  and  dist\DiskPilot-Setup.exe  (installer that contains it).
$root = Resolve-Path "$PSScriptRoot\.."
$ErrorActionPreference = 'Stop'

dotnet build "$root\DiskPilot.csproj" -c Release -nologo -v q -o "$root\dist"
if ($LASTEXITCODE -ne 0) { throw "application build failed" }

# the installer embeds the exe that was just built, so it must come second
dotnet build "$root\setup\Setup.csproj" -c Release -nologo -v q -o "$root\setup\out"
if ($LASTEXITCODE -ne 0) { throw "installer build failed" }
Copy-Item "$root\setup\out\DiskPilot-Setup.exe" "$root\dist\DiskPilot-Setup.exe" -Force

Get-ChildItem "$root\dist\*.exe" | ForEach-Object { "{0,-22} {1,6:N0} KB" -f $_.Name, ($_.Length / 1KB) }
