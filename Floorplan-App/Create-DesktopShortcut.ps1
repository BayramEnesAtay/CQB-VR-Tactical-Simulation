$ErrorActionPreference = 'Stop'
$python = Join-Path $PSScriptRoot '.venv\Scripts\pythonw.exe'
$launcher = Join-Path $PSScriptRoot 'launch.pyw'
$icon = Join-Path $PSScriptRoot 'assets\floor-plan-studio-sage.ico'
$desktop = [Environment]::GetFolderPath('DesktopDirectory')
$path = Join-Path $desktop 'Floor Plan 3D Studio.lnk'
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($path)
if ((Test-Path -LiteralPath $path) -and ($shortcut.TargetPath -ne $python -or $shortcut.Arguments -ne ('"{0}"' -f $launcher))) {
    throw "A different shortcut already exists at $path"
}
foreach ($file in @($python, $launcher, $icon, (Join-Path $PSScriptRoot 'runtime\.venv\Scripts\python.exe'))) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing file: $file" }
}
$shortcut.TargetPath = $python
$shortcut.Arguments = '"{0}"' -f $launcher
$shortcut.WorkingDirectory = $PSScriptRoot
$shortcut.Description = 'Floor Plan 3D Studio'
$shortcut.IconLocation = "$icon,0"
$shortcut.Save()
Write-Output $path
