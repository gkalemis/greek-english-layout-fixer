param(
    [string]$Output = (Join-Path $PSScriptRoot 'LayoutFix.exe'),
    [switch]$Console
)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$target = if ($Console) { 'exe' } else { 'winexe' }
$references = @(
    'System.Windows.Forms.dll',
    'System.Drawing.dll',
    'Accessibility.dll',
    'Microsoft.VisualBasic.dll',
    'WPF\UIAutomationClient.dll',
    'WPF\UIAutomationTypes.dll',
    'WPF\WindowsBase.dll'
) | ForEach-Object { "/reference:$(Join-Path $framework $_)" }
$resources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.txt' | ForEach-Object {
    "/resource:$($_.FullName),$($_.Name)"
}
$sources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object FullName
& $compiler /nologo /warn:4 /optimize+ /platform:x64 "/target:$target" "/out:$Output" "/win32icon:$(Join-Path $PSScriptRoot 'LayoutFix.ico')" $references $resources $sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)." }
