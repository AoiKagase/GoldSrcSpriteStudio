$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$expected = @{
    'SpriteStudio.Core' = @()
    'SpriteStudio.Formats' = @('SpriteStudio.Core')
    'SpriteStudio.Imaging' = @('SpriteStudio.Core')
    'SpriteStudio.Application' = @('SpriteStudio.Core', 'SpriteStudio.Formats', 'SpriteStudio.Imaging')
    'SpriteStudio.Desktop' = @('SpriteStudio.Application')
    'SpriteStudio.Cli' = @('SpriteStudio.Application')
}
foreach ($name in $expected.Keys) {
    [xml]$project = Get-Content (Join-Path $repoRoot "src/$name/$name.csproj")
    $references = @($project.SelectNodes('//ProjectReference') | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_.Include) })
    if (@(Compare-Object $references $expected[$name]).Count -gt 0) { throw "Dependency direction violation: $name" }
    if ($name -in @('SpriteStudio.Core', 'SpriteStudio.Formats') -and $project.SelectNodes('//PackageReference').Count -ne 0) {
        throw "Core/Formats must have no NuGet dependencies: $name"
    }
}
Write-Output 'PASS: all six dependency directions; Core/Formats use BCL only.'
