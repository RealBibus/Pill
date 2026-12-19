param(
    [string]$Version = "1.0.1",
    [string]$Channel = "beta",
    [int]$RolloutPercent = 100,
    [string]$Runtime = "win-x64",
    [string]$PfxPath = "",
    [string]$PfxPassword = "",
    [switch]$SingleFile
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root 'Pill.Avalonia\Pill.Avalonia.csproj'
$installerProject = Join-Path $root 'Pill.Installer\Pill.Installer.csproj'
$isWindows = $Runtime -like 'win*'
$framework = if ($isWindows) { 'net10.0-windows10.0.17763.0' } else { 'net10.0' }
$entry = if ($isWindows) { 'Pill.exe' } else { 'Pill' }
$payload = Join-Path $root "Release\payload-$Runtime"
$releaseDir = Join-Path $root 'Release'
$notesPath = Join-Path $root 'RELEASE_NOTES.md'
$manifestPath = Join-Path $payload 'manifest.json'
$signaturePath = Join-Path $payload 'manifest.sig'
$archiveName = if ($isWindows) { "Pill-$Version-$Channel-$Runtime.zip" } else { "Pill-$Version-$Channel-$Runtime.tar.gz" }
$zip = Join-Path $releaseDir $archiveName
$singleFileDir = Join-Path $releaseDir 'single-file'
$singleFileExe = Join-Path $releaseDir "Pill.Installer-$Version-$Runtime.exe"
$embeddedPayload = Join-Path $releaseDir 'embedded-payload'
$embeddedArchive = Join-Path $releaseDir "Pill-$Version-$Channel-$Runtime-payload.zip"

if ($SingleFile -and -not $isWindows) {
    throw 'Single-file installer is only available for Windows runtime.'
}

Remove-Item -LiteralPath $payload -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $payload -Force | Out-Null
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

dotnet publish $project -c Release -f $framework -r $Runtime --self-contained false -p:Version=$Version -o $payload
if ($isWindows) {
    dotnet publish $installerProject -c Release -r $Runtime --self-contained false -p:Version=$Version -o $payload
}

if ($SingleFile -and $isWindows) {
    Remove-Item -LiteralPath $embeddedPayload -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $singleFileDir -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $embeddedArchive -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $embeddedPayload -Force | Out-Null
    New-Item -ItemType Directory -Path $singleFileDir -Force | Out-Null

    Get-ChildItem -LiteralPath $payload -File | Where-Object {
        $_.Name -notlike 'Pill.Installer*' -and
        $_.Name -ne 'manifest.json' -and
        $_.Name -ne 'manifest.sig'
    } | Copy-Item -Destination $embeddedPayload
    Compress-Archive -Path (Join-Path $embeddedPayload '*') -DestinationPath $embeddedArchive -Force

    dotnet publish $installerProject -c Release -f $framework -r $Runtime --self-contained true -p:Version=$Version -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -p:PayloadArchive=$embeddedArchive -o $singleFileDir
    Copy-Item -LiteralPath (Join-Path $singleFileDir 'Pill.Installer.exe') -Destination $singleFileExe -Force

    Remove-Item -LiteralPath $embeddedPayload -Recurse -Force
    Remove-Item -LiteralPath $singleFileDir -Recurse -Force
    Remove-Item -LiteralPath $embeddedArchive -Force
}

if (-not $isWindows) {
    if (Test-Path -LiteralPath (Join-Path $root 'Pill.Avalonia\Assets\pill-tray.png')) {
        Copy-Item -LiteralPath (Join-Path $root 'Pill.Avalonia\Assets\pill-tray.png') -Destination $payload -Force
    }
    if (Test-Path -LiteralPath (Join-Path $root 'install.sh')) {
        Copy-Item -LiteralPath (Join-Path $root 'install.sh') -Destination $payload -Force
    }
    Set-Content -LiteralPath (Join-Path $payload 'version.txt') -Value $Version -NoNewline -Encoding UTF8
}

$notes = ""
if (Test-Path -LiteralPath $notesPath) {
    $notes = [string](Get-Content -LiteralPath $notesPath -Raw -Encoding UTF8)
}

$files = @()
Get-ChildItem -LiteralPath $payload -File | Where-Object {
    $_.Name -ne 'manifest.json' -and
    $_.Name -ne 'manifest.sig' -and
    $_.Extension -ne '.zip' -and
    $_.Extension -ne '.dl' -and
    $_.Extension -ne '.tmp'
} | Sort-Object Name | ForEach-Object {
    $files += [ordered]@{
        path = $_.Name
        sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        size = $_.Length
        asset = $_.Name
    }
}

$manifest = [ordered]@{
    version = $Version
    channel = $Channel
    rollout_percent = $RolloutPercent
    release_notes = $notes
    entry = $entry
    files = @($files)
}

$manifestJson = $manifest | ConvertTo-Json -Depth 6
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($manifestPath, $manifestJson, $utf8NoBom)

if (-not [string]::IsNullOrWhiteSpace($PfxPath)) {
    & (Join-Path $root 'sign-update.ps1') -ManifestPath $manifestPath -OutputPath $signaturePath -PfxPath $PfxPath -PfxPassword $PfxPassword
}

if ($isWindows) {
    Compress-Archive -Path (Join-Path $payload '*') -DestinationPath $zip -Force
}
else {
    if (Get-Command chmod -ErrorAction SilentlyContinue) {
        & chmod +x (Join-Path $payload $entry)
    }
    tar -czf $zip -C $payload .
}

"Payload: $payload"
"Archive: $zip"
if ($SingleFile -and $isWindows) { "Single-file installer: $singleFileExe" }
"Manifest: $manifestPath"
if (Test-Path -LiteralPath $signaturePath) { "Signature: $signaturePath" }
else { "Signature missing. Run sign-update.ps1 before publishing the release." }
