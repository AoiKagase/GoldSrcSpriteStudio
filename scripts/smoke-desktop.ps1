param(
    [Parameter(Mandatory = $true)][string]$SpritePath,
    [string]$PublishRoot = 'artifacts/publish/phase03'
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$executable = Join-Path (Join-Path $repoRoot $PublishRoot) 'desktop/SpriteStudio.Desktop.exe'
$path = (Resolve-Path -LiteralPath $SpritePath).Path
function Get-Sha256([string]$FilePath) {
    $stream = [IO.File]::OpenRead($FilePath)
    $hash = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($hash.ComputeHash($stream)).Replace('-', '') }
    finally { $hash.Dispose(); $stream.Dispose() }
}
$before = Get-Sha256 $path
$process = Start-Process -FilePath $executable -ArgumentList @('"' + $path + '"') -WindowStyle Hidden -PassThru
try {
    $idle = $process.WaitForInputIdle(10000)
    Start-Sleep -Milliseconds 1000
    $process.Refresh()
    if ($process.HasExited) { throw "Desktop exited during startup: $($process.ExitCode)" }
    $record = [ordered]@{ input = '<RUNTIME_SPRITE>'; inputIdle = $idle; responding = $process.Responding }
    $hasVisibleWindow = $process.MainWindowHandle -ne [IntPtr]::Zero
    $record.hiddenProcessCheck = -not $hasVisibleWindow
    $closed = $process.CloseMainWindow()
    $exited = $closed -and $process.WaitForExit(10000)
    $record.closedNormally = $exited
    if (-not $exited -and -not $hasVisibleWindow) {
        # Process.MainWindowHandle excludes invisible windows. This is a startup check;
        # normal window close is covered by Avalonia headless tests.
        Stop-Process -Id $process.Id
        $process.WaitForExit()
        $record.stoppedHiddenProcess = $true
    }
    $record.sourceHashUnchanged = $before -eq (Get-Sha256 $path)
    $json = $record | ConvertTo-Json
    $json | Set-Content -LiteralPath (Join-Path $repoRoot 'artifacts/desktop-smoke-results.json') -Encoding UTF8
    Write-Output $json
    if (-not $idle -or -not $record.responding -or -not $record.sourceHashUnchanged -or ($hasVisibleWindow -and -not $exited)) { throw 'Desktop smoke check failed.' }
}
finally {
    # Only the process created above is owned by this check. No editing commands are issued.
    if (-not $process.HasExited) { Stop-Process -Id $process.Id }
    $process.Dispose()
}
