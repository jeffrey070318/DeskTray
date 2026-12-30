$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'

if (-not (Test-Path $csc)) {
    throw "未找到 C# 编译器: $csc"
}

$refs = @(
    (Join-Path $fw 'WPF\PresentationCore.dll'),
    (Join-Path $fw 'WPF\PresentationFramework.dll'),
    (Join-Path $fw 'WPF\WindowsBase.dll'),
    (Join-Path $fw 'System.Xaml.dll'),
    (Join-Path $fw 'System.Windows.Forms.dll'),
    (Join-Path $fw 'System.Drawing.dll'),
    (Join-Path $fw 'System.Runtime.Serialization.dll'),
    (Join-Path $fw 'Microsoft.VisualBasic.dll')
)

$sources = Get-ChildItem (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
if ($sources.Count -eq 0) {
    throw '未找到 src/*.cs 源文件'
}

$outExe = Join-Path $root 'JustFrame-DeskTray.exe'
$manifest = Join-Path $root 'src\app.manifest'
$argsList = @(
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/utf8output',
    '/nologo',
    "/win32manifest:$manifest",
    "/out:$outExe"
)
foreach ($r in $refs) {
    $argsList += "/reference:$r"
}
$argsList += $sources

& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码: $LASTEXITCODE"
}

$sizeKB = [Math]::Round((Get-Item $outExe).Length / 1024, 1)
Write-Output "编译成功: $outExe ($sizeKB KB)"
