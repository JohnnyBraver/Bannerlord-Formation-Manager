$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $repoRoot "publish"
$modName = "FormationManager"
$buildScript = Join-Path $PSScriptRoot "build.ps1"
$buildOutput = Join-Path (Join-Path $repoRoot $modName) "bin\Release"
$tempRoot = Join-Path $repoRoot ".tmp"
$packageId = [Guid]::NewGuid().ToString('N')
$tempPublishDir = Join-Path $tempRoot "publish-$packageId"
$tempZipPath = Join-Path $publishDir "$modName.$packageId.tmp.zip"
$packageModDir = Join-Path $tempPublishDir $modName
$packageBinDir = Join-Path $packageModDir "bin\Win64_Shipping_Client"
$zipPath = Join-Path $publishDir "$modName.zip"

Write-Host "Building project in Release configuration..." -ForegroundColor Cyan
$buildArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $buildScript, "-Configuration", "Release")
& powershell @buildArgs
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$builtDll = Join-Path $buildOutput "$modName.dll"
$subModule = Join-Path (Join-Path $repoRoot $modName) "SubModule.xml"
$guiSource = Join-Path (Join-Path $repoRoot $modName) "GUI"
$moduleDataSource = Join-Path (Join-Path $repoRoot $modName) "ModuleData"
foreach ($requiredPath in @($builtDll, $subModule, $guiSource, $moduleDataSource)) {
    if (-not (Test-Path -LiteralPath $requiredPath)) {
        throw "Required build output is missing: $requiredPath"
    }
}

New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null
New-Item -ItemType Directory -Force -Path $publishDir | Out-Null

try {
    New-Item -ItemType Directory -Force -Path $packageBinDir | Out-Null
    Copy-Item -LiteralPath $builtDll -Destination $packageBinDir
    Copy-Item -LiteralPath $subModule -Destination $packageModDir
    Copy-Item -LiteralPath $guiSource -Destination $packageModDir -Recurse
    Copy-Item -LiteralPath $moduleDataSource -Destination $packageModDir -Recurse

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $tempPublishDir,
        $tempZipPath,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false)

    if (Test-Path -LiteralPath $zipPath) {
        $backupZipPath = Join-Path $tempPublishDir "$modName.previous.zip"
        [System.IO.File]::Replace($tempZipPath, $zipPath, $backupZipPath)
    }
    else {
        Move-Item -LiteralPath $tempZipPath -Destination $zipPath
    }
}
finally {
    $resolvedTempRoot = [System.IO.Path]::GetFullPath($tempRoot).TrimEnd('\') + '\'
    $resolvedTempPublishDir = [System.IO.Path]::GetFullPath($tempPublishDir)
    if ($resolvedTempPublishDir.StartsWith($resolvedTempRoot, [System.StringComparison]::OrdinalIgnoreCase) -and
        (Split-Path -Leaf $resolvedTempPublishDir) -match '^publish-[0-9a-f]{32}$' -and
        (Test-Path -LiteralPath $resolvedTempPublishDir)) {
        Remove-Item -LiteralPath $resolvedTempPublishDir -Recurse -Force
    }

    if ((Test-Path -LiteralPath $tempZipPath) -and
        (Split-Path -Leaf $tempZipPath) -match '^FormationManager\.[0-9a-f]{32}\.tmp\.zip$') {
        Remove-Item -LiteralPath $tempZipPath -Force
    }
}

Write-Host "Mod packaged successfully at $zipPath" -ForegroundColor Green
