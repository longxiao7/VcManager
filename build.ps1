param([switch]$Clean)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Definition
$src = Join-Path $root 'src'
$out = Join-Path $root 'bin'
$tmp = Join-Path $root 'obj\cs-with-bom'

if (Test-Path $out) {
    if ($Clean) { Remove-Item -Recurse -Force $out }
}
New-Item -ItemType Directory -Force -Path $out | Out-Null
if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
New-Item -ItemType Directory -Force -Path $tmp | Out-Null

$sourceFiles = @(Get-ChildItem -Path $src -Recurse -Filter *.cs)
$compiledFiles = @()
foreach ($file in $sourceFiles) {
    $relative = $file.FullName.Substring($src.Length).TrimStart('\', '/')
    $target = Join-Path $tmp $relative
    $targetDir = Split-Path -Parent $target
    New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
    $bytes = [System.IO.File]::ReadAllBytes($file.FullName)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        [System.IO.File]::WriteAllBytes($target, $bytes)
    } else {
        $bom = [byte[]]@(0xEF, 0xBB, 0xBF)
        $all = New-Object byte[] ($bom.Length + $bytes.Length)
        [Array]::Copy($bom, 0, $all, 0, $bom.Length)
        [Array]::Copy($bytes, 0, $all, $bom.Length, $bytes.Length)
        [System.IO.File]::WriteAllBytes($target, $all)
    }
    $compiledFiles += $target
}

$refs = @(
    'System.dll',
    'System.Core.dll',
    'System.Drawing.dll',
    'System.Windows.Forms.dll',
    'System.IO.Compression.dll',
    'System.IO.Compression.FileSystem.dll',
    'System.Web.Extensions.dll',
    'System.Runtime.Serialization.dll'
)

$exe = Join-Path $out 'VcManager.exe'
Add-Type -Path $compiledFiles -ReferencedAssemblies $refs -OutputAssembly $exe -OutputType WindowsApplication -IgnoreWarnings

$config = @'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <startup>
    <supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" />
  </startup>
  <runtime>
    <AppContextSwitchOverrides value="Switch.System.IO.UseLegacyPathHandling=false;Switch.System.IO.BlockLongPaths=false" />
  </runtime>
</configuration>
'@
[System.IO.File]::WriteAllText((Join-Path $out 'VcManager.exe.config'), $config, (New-Object System.Text.UTF8Encoding($false)))

Write-Host ("已生成: " + $exe)
