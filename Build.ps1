param([switch]$Test, [switch]$Preview)
$ErrorActionPreference = "Stop"
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { throw "Requires the .NET Framework 4.x compiler." }
    $null = New-Item -ItemType Directory -Force -Path build
    $common = @('/nologo','/utf8output','/codepage:65001','/optimize+','/platform:anycpu')
    & $compiler @common /target:exe /nowarn:0649 /out:build\art.exe src\CatArt.cs src\Core.cs src\SimpleKitten.cs src\PetModels.cs src\Raster.cs src\Chase.cs src\Motion.cs src\Activities.cs src\Grooming.cs src\Instincts.cs tests\ArtCheck.cs
    if ($LASTEXITCODE) { throw "Icon compiler error." }
    & .\build\art.exe
    if ($LASTEXITCODE) { throw "Artwork check failed." }
    & $compiler @common /target:winexe /win32manifest:app.manifest /win32icon:build\Mochi.ico /out:MochiCursor.exe src\*.cs
    if ($LASTEXITCODE) { throw "App compiler error." }
    if ($Preview) {
        & $compiler @common /target:exe /nowarn:0649 /out:build\preview.exe src\Core.cs src\CatArt.cs src\SimpleKitten.cs src\PetModels.cs src\Raster.cs src\Chase.cs src\Motion.cs src\Activities.cs src\Grooming.cs src\Instincts.cs tests\Preview.cs
        if ($LASTEXITCODE) { throw "Preview compiler error." }
        & .\build\preview.exe
        if ($LASTEXITCODE) { throw "Preview failed." }
        & .\build\preview.exe --pets
        if ($LASTEXITCODE) { throw "Pet preview failed." }
    }
    if ($Test) {
        & $compiler @common /target:exe /main:KittyCursor.Checks /win32manifest:app.manifest /win32icon:build\Mochi.ico /out:build\checks.exe src\*.cs tests\BehaviorTests.cs tests\InstinctTests.cs tests\PreferenceTests.cs tests\ChaseTests.cs tests\Checks.cs
        if ($LASTEXITCODE) { throw "Test compiler error." }
        & .\build\checks.exe
        if ($LASTEXITCODE) { throw "Test run failed." }
    }
    Get-Item -LiteralPath .\MochiCursor.exe | Select-Object FullName,Length,LastWriteTime
}
finally { Pop-Location }