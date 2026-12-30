# Build AsusFanMode.exe with the .NET Framework C# compiler that ships with Windows.
# No .NET SDK required.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw "Cannot find csc.exe (.NET Framework 4.x)." }

$out = Join-Path $root 'AsusFanMode.exe'
$ico = Join-Path $root 'icon.ico'
$src = Join-Path $root 'Program.cs'

$args = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/codepage:65001', '/optimize+',
    "/out:$out",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll'
)
if (Test-Path $ico) { $args += "/win32icon:$ico" }
$args += $src

& $csc @args
if ($LASTEXITCODE -ne 0) { throw "Build failed (csc exit $LASTEXITCODE)." }
Write-Host "Built: $out"
