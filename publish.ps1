param(
    [string]$Version = "1.0.0",
    [string]$Channel = "beta",
    [int]$RolloutPercent = 100,
    [string]$Runtime = "win-x64",
    [string]$PfxPath = "",
    [string]$PfxPassword = ""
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

Remove-Item -LiteralPath $payload -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $payload -Force | Out-Null
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

dotnet publish $project -c Release -f $framework -r $Runtime --self-contained false -p:Version=$Version -o $payload
if ($isWindows) {
    dotnet publish $installerProject -c Release -r $Runtime --self-contained false -p:Version=$Version -o $payload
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
"Manifest: $manifestPath"
if (Test-Path -LiteralPath $signaturePath) { "Signature: $signaturePath" }
else { "Signature missing. Run sign-update.ps1 before publishing the release." }
