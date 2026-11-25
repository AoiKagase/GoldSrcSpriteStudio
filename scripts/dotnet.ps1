# Use the fixed local SDK when installed, otherwise the SDK selected by global.json.
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$env:DOTNET_CLI_HOME = Join-Path $repoRoot '.tools/dotnet-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:MSBUILDDISABLENODEREUSE = '1'
$dotnetArgs = @($args)
if ($args.Count -gt 0 -and $args[0] -in @('build', 'test', 'restore', 'publish')) {
    $dotnetArgs += @('-m:1', '-nr:false', '-p:UseSharedCompilation=false')
}
$localDotnet = Join-Path $repoRoot '.tools/dotnet/dotnet.exe'
if (Test-Path $localDotnet) { & $localDotnet @dotnetArgs } else { & dotnet @dotnetArgs }
exit $LASTEXITCODE
