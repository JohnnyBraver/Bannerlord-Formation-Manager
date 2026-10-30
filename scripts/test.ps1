param([switch]$Restore)
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$testTemp = Join-Path $repositoryRoot '.tmp\dotnet-temp'
New-Item -ItemType Directory -Force -Path $testTemp | Out-Null
$env:TEMP = $testTemp
$env:TMP = $testTemp
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:MSBUILDDISABLENODEREUSE = '1'
$testArguments = @('test', (Join-Path $repositoryRoot 'tests\FormationManager.Tests\FormationManager.Tests.csproj'), '-m:1', '-nr:false', '-p:UseSharedCompilation=false')
if (-not $Restore) { $testArguments += '--no-restore' }
try { dotnet @testArguments; $testExitCode = $LASTEXITCODE }
finally { dotnet build-server shutdown | Out-Null }
exit $testExitCode
