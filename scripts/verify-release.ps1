param([string]$RealSpriteDirectory, [string]$PublishRoot = 'artifacts/publish/phase03')
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
Set-Location -LiteralPath $repoRoot
$wrapper = Join-Path $PSScriptRoot 'dotnet.ps1'
function Invoke-DotNet([string[]]$CommandArguments) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File $wrapper @CommandArguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($CommandArguments -join ' ') failed ($LASTEXITCODE)" }
}
Invoke-DotNet -CommandArguments @('restore', '--locked-mode')
Invoke-DotNet -CommandArguments @('build', '-c', 'Release', '--no-restore')
Invoke-DotNet -CommandArguments @('test', '-c', 'Release', '--no-build', '--no-restore')
Invoke-DotNet -CommandArguments @('publish', 'src/SpriteStudio.Desktop', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', (Join-Path $PublishRoot 'desktop'))
Invoke-DotNet -CommandArguments @('publish', 'src/SpriteStudio.Cli', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', (Join-Path $PublishRoot 'cli'))
# Publish must not leave a lock file that normal restore cannot consume.
Invoke-DotNet -CommandArguments @('restore', '--locked-mode')
& powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-dependencies.ps1
if ($LASTEXITCODE -ne 0) { throw 'Dependency check failed.' }
& python scripts/make-fixtures.py
if ($LASTEXITCODE -ne 0) { throw 'Fixture generation failed.' }
& python scripts/smoke-cli.py
if ($LASTEXITCODE -ne 0) { throw 'CLI smoke failed.' }
& python scripts/smoke-library.py --published --publish-root $PublishRoot
if ($LASTEXITCODE -ne 0) { throw 'Phase 3 CLI smoke failed.' }
if ($RealSpriteDirectory) {
    Invoke-DotNet -CommandArguments @('build', 'scripts/RealSprites', '-c', 'Release')
    $localHost = Join-Path $repoRoot '.tools/dotnet/dotnet.exe'
    if (-not (Test-Path $localHost)) { $localHost = 'dotnet' }
    & $localHost scripts/RealSprites/bin/Release/net10.0/RealSprites.dll $RealSpriteDirectory artifacts/real-sprite-smoke
    if ($LASTEXITCODE -ne 0) { throw 'Real sprite check failed.' }
}
& python scripts/third-party-notices.py
if ($LASTEXITCODE -ne 0) { throw 'Third party notice generation failed.' }
Write-Output 'PASS: locked restore, build, tests, both publishes, post-publish locked restore, dependency and CLI checks.'
