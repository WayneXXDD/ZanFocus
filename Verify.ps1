[CmdletBinding()]
param([string]$DalamudDir = "$env:APPDATA\XIVLauncher\addon\Hooks\dev")

$ErrorActionPreference = 'Stop'
$sdk = (Resolve-Path -LiteralPath $DalamudDir).Path
$manifest = Get-Content -LiteralPath "$PSScriptRoot/ZanFocus.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$version = [Reflection.AssemblyName]::GetAssemblyName("$sdk/Dalamud.dll").Version
if ($version.Major -ne 15 -or $manifest.DalamudApiLevel -ne 15) { throw "ZanFocus expects Dalamud API 15, got $version." }

function Build-LocalProject([string]$project) {
    dotnet build $project -c Release "-p:DalamudDir=$sdk" -warnaserror -p:UseSharedCompilation=false --nologo -v:q
    if ($LASTEXITCODE -ne 0) { throw "Build failed for $project" }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    Build-LocalProject 'src/ZanFocus.csproj'
    # Test the exact Scan and Follow bodies with simulated services, without loading the game.
    $body = [IO.File]::ReadAllText("$PSScriptRoot/src/Plugin.cs")
    $start = $body.IndexOf('private unsafe void Scan(', [StringComparison]::Ordinal)
    if ($start -lt 0) { throw 'Scan method not found. Update the flow simulation.' }
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/flow/obj")
    [IO.File]::WriteAllText("$PSScriptRoot/flow/obj/Scan.cs", 'using ZanFocus; partial class Run {' + $body.Substring($start))
    Build-LocalProject 'tests/Checks.csproj'
    dotnet tests/bin/Release/net10.0/Checks.dll
    if ($LASTEXITCODE -ne 0) { throw 'Selection and guard checks failed.' }
    Build-LocalProject 'flow/Flow.csproj'
    dotnet flow/bin/Release/net10.0/Flow.dll
    if ($LASTEXITCODE -ne 0) { throw 'Simulated action flow failed.' }
    Build-LocalProject 'smoke/Smoke.csproj'
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/obj")
    $fixture = "$PSScriptRoot/obj/conflict-enabled.json"
    [IO.File]::WriteAllText($fixture, '{"ModuleEnabled":{"SamuraiZantetsuken":true}}')
    $zip = "$PSScriptRoot/obj/test.zip"
    Compress-Archive -LiteralPath src/bin/Release/net10.0-windows/ZanFocus.dll,ZanFocus.json -DestinationPath $zip -Force
    dotnet smoke/bin/Release/net10.0-windows/Smoke.dll $sdk $zip $fixture
    if ($LASTEXITCODE -ne 0) { throw 'Package smoke test failed.' }
}
finally { Pop-Location }
