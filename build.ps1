[CmdletBinding()]
param([switch]$Test, [switch]$TestsOnly, [string]$LocalCapture, [string]$Preview)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Requires the inbox Windows x64 .NET Framework C# compiler.' }
Push-Location -LiteralPath $PSScriptRoot
try {
    $null = New-Item -ItemType Directory -Path 'dist','out' -Force
    $common = @('/nologo','/optimize+','/platform:x64','/codepage:65001','/warnaserror+',
        '/reference:System.Management.dll','/reference:System.Runtime.Serialization.dll','/reference:Microsoft.CSharp.dll',
        'src\Model.cs','src\Collect.cs','src\Display.cs')
    if ($Test -or $TestsOnly -or $LocalCapture) {
        & $csc /target:exe /out:out\Checks.exe @common tests\Checks.cs
        if ($LASTEXITCODE) { throw 'Test build failed' }
        $scratch = Join-Path 'out' (([guid]::NewGuid().ToString('N')) + '.bootdelta.json')
        & '.\out\Checks.exe' $scratch
        if ($LASTEXITCODE) { throw 'Checks failed' }
        if ($LocalCapture) {
            & '.\out\Checks.exe' --local $LocalCapture
            if ($LASTEXITCODE) { throw 'Local capture failed' }
        }
    }
    if (!$TestsOnly) {
        $refs = @('WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object { "/reference:$fx\WPF\$_.dll" }
        & $csc /target:winexe /out:dist\BootDelta.exe @refs /reference:System.Xaml.dll /resource:src\Window.xaml,Window.xaml @common src\Desktop.cs
        if ($LASTEXITCODE) { throw 'Desktop build failed' }
        Write-Output 'Built dist\BootDelta.exe'
        if ($Test) {
            & $csc /target:exe /out:out\DesktopSmoke.exe /main:BootDelta.DesktopSmoke @refs /reference:System.Xaml.dll /resource:src\Window.xaml,Window.xaml @common src\Desktop.cs tests\DesktopSmoke.cs
            if ($LASTEXITCODE) { throw 'UI test build failed' }
            if ($LocalCapture) { & '.\out\DesktopSmoke.exe' $LocalCapture }
            else { & '.\out\DesktopSmoke.exe' }
            if ($LASTEXITCODE) { throw 'UI checks failed' }
        }
        if ($Preview) {
            $p = Start-Process -FilePath '.\dist\BootDelta.exe' -ArgumentList @('--preview',('"' + $Preview + '"')) -WindowStyle Hidden -Wait -PassThru
            if ($p.ExitCode) { throw "Preview failed ($($p.ExitCode))" }
        }
    }
} finally { Pop-Location }
