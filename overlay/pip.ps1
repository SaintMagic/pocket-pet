# Pip (Bolt): starts the floating desktop robot of the pocket-pet mod.
# The robot itself is Pip.cs (WPF, C# 5). This script compiles it once, keeps the
# result in <data>\cache\ keyed by the source's hash, and runs it.
# ASCII only on purpose: Windows PowerShell 5.1 reads BOM-less files as ANSI.
# PIP_DATA_DIR points Pip at another data folder (tests); PIP_DEBUG logs errors.

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Xaml, System.Web.Extensions, System.Windows.Forms, System.Drawing

$dataDir = if ($env:PIP_DATA_DIR) { $env:PIP_DATA_DIR } else { Join-Path $env:USERPROFILE '.claude\pocket-pet' }
if (-not (Test-Path -LiteralPath $dataDir)) { New-Item -ItemType Directory -Path $dataDir | Out-Null }
$logFile = Join-Path $dataDir 'pip-error.log'

# One Pip per data folder.
$mutexName = 'Local\PocketPetPip_' + ([BitConverter]::ToString([Security.Cryptography.SHA1]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($dataDir.ToLowerInvariant()))) -replace '-', '').Substring(0, 12)
$created = $false
$mutex = New-Object System.Threading.Mutex($true, $mutexName, [ref]$created)
if (-not $created) { exit 0 }

try {
  $source = Join-Path $PSScriptRoot 'Pip.cs'
  # .NET directly: Get-FileHash is missing when PowerShell 7 starts this script.
  $sha = [Security.Cryptography.SHA256]::Create()
  $hash = ([BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($source))) -replace '-', '').Substring(0, 16)
  $cacheDir = Join-Path $dataDir 'cache'
  if (-not (Test-Path -LiteralPath $cacheDir)) { New-Item -ItemType Directory -Path $cacheDir | Out-Null }
  $dll = Join-Path $cacheDir "pip-$hash.dll"

  if (-not (Test-Path -LiteralPath $dll)) {
    $names = 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Web.Extensions', 'System.Windows.Forms', 'System.Drawing', 'System.Xml'
    $refs = [AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $names -contains $_.GetName().Name } | ForEach-Object { $_.Location }
    $refs = @($refs) + @('System.dll', 'System.Core.dll')
    $tmp = Join-Path $cacheDir ("build-" + [Guid]::NewGuid().ToString('N') + ".dll")
    Add-Type -LiteralPath $source -OutputAssembly $tmp -OutputType Library -ReferencedAssemblies $refs -IgnoreWarnings
    Move-Item -LiteralPath $tmp -Destination $dll -Force
    # Older builds are no longer needed.
    Get-ChildItem -LiteralPath $cacheDir -Filter 'pip-*.dll' | Where-Object { $_.FullName -ne $dll } | ForEach-Object { try { Remove-Item -LiteralPath $_.FullName } catch { } }
  }

  Add-Type -LiteralPath $dll
  [PocketPet.Program]::Run($dataDir)
} catch {
  "$(Get-Date -Format o) $($_ | Out-String)" | Add-Content -LiteralPath $logFile
  if ($env:PIP_DEBUG) { throw }
} finally {
  $mutex.ReleaseMutex()
}
