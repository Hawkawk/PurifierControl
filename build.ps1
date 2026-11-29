param(
    [string] $OutputDirectory = (Join-Path $PSScriptRoot 'dist')
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'Install .NET Framework 4.8 before building.'
}

$sourceNames = @(
    'Program.cs',
    'MainWindow.cs',
    'Settings.cs',
    'Purifier.cs',
    'MiAccount.cs',
    'DeviceProfile.cs',
    'ConnectionWindow.cs',
    'SetupWindow.cs',
    'PresetList.cs',
    'SettingsScrollView.cs',
    'ShutdownRequest.cs',
    'Fluent.cs',
    'EmojiIcon.cs'
)
$sources = $sourceNames | ForEach-Object { Join-Path $PSScriptRoot $_ }
$output = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $output -Force | Out-Null

$options = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:anycpu',
    '/codepage:65001',
    "/out:$output\PurifierControl.exe",
    '/r:System.Net.Http.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Web.Extensions.dll',
    '/r:System.Security.dll',
    '/r:Accessibility.dll',
    "/resource:$PSScriptRoot\WinForms.config,PurifierControl.WinForms.config",
    "/resource:$PSScriptRoot\Logo.ico,PurifierControl.Logo.ico",
    "/win32icon:$PSScriptRoot\Logo.ico",
    "/win32manifest:$PSScriptRoot\PurifierControl.manifest"
)

& $compiler @options @sources
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with compiler exit code $LASTEXITCODE."
}
Write-Output (Join-Path $output 'PurifierControl.exe')
