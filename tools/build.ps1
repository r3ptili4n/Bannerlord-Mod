[CmdletBinding()]
param([string]$GameFolder, [string]$McmDll, [string]$ReleaseDir, [switch]$Deploy)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath("$PSScriptRoot\..")
if (!$GameFolder) { $GameFolder = [IO.Path]::GetFullPath("$root\..\..\..") }
$gameXml = [xml](Get-Content -Raw -LiteralPath "$GameFolder\bin\Win64_Shipping_Client\Version.xml")
if ($gameXml.Version.Singleplayer.Value -ne 'v1.5.7') { throw 'This build targets Bannerlord v1.5.7.' }
$buildArgs = @('build', "$root\src\AIBannerFix.csproj", '-c', 'Release', '--nologo', '-warnaserror', "-p:GameFolder=$GameFolder")
$verifyArgs = @('-NoProfile','-ExecutionPolicy','Bypass','-File',"$PSScriptRoot\verify.ps1",'-GameFolder',$GameFolder)
if ($McmDll) {
    $buildArgs += "-p:McmDll=$McmDll"
    $verifyArgs += @('-McmDll',$McmDll)
}
& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
& powershell.exe @verifyArgs
if ($LASTEXITCODE -ne 0) { throw 'Assembly checks failed.' }

$files = @('SubModule.xml','GUI\Prefabs\FormationCrouchPopup.xml','bin\Win64_Shipping_Client\SoldierBehaviorTweaks.dll')
$localConfig = Join-Path $root 'release-dir.local.txt'
if (!$ReleaseDir -and (Test-Path -LiteralPath $localConfig -PathType Leaf)) {
    $ReleaseDir = ([string](Get-Content -Raw -Encoding UTF8 -LiteralPath $localConfig)).Trim()
}
if (!$ReleaseDir) { $ReleaseDir = Join-Path $root 'dist' }
$ReleaseDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ReleaseDir)
[void][IO.Directory]::CreateDirectory($ReleaseDir)
$zip = Join-Path $ReleaseDir 'SoldierBehaviorTweaks-1.5.7.zip'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$pending = Join-Path $ReleaseDir ("package-" + [guid]::NewGuid().ToString('N') + '.zip')
$archive = [IO.Compression.ZipFile]::Open($pending,'Create')
try {
    foreach ($f in $files) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $root $f), ('SoldierBehaviorTweaks/' + $f.Replace('\','/')))
    }
} finally { $archive.Dispose() }
Move-Item -LiteralPath $pending -Destination $zip -Force
Write-Output "Package $zip"
if (!$Deploy) { return }
$dest = Join-Path $GameFolder 'Modules\1.5.7\SoldierBehaviorTweaks'
if (Test-Path -LiteralPath $dest) {
    $existing = [xml](Get-Content -Raw -LiteralPath "$dest\SubModule.xml" -Encoding UTF8)
    if ($existing.Module.Id.value -cne 'SoldierBehaviorTweaks' -or $existing.Module.Version.value -ne 'v1.5.7' -or ((Get-Item -LiteralPath $dest).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected deployment target.' }
    $backup = Join-Path $root ('backups\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    foreach ($f in $files) {
        $original = Join-Path $dest $f
        if (Test-Path -LiteralPath $original) {
            $copy = Join-Path $backup $f
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($copy))
            Copy-Item -LiteralPath $original -Destination $copy
        }
    }
}
foreach ($f in $files) {
    $target = Join-Path $dest $f
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    Copy-Item -LiteralPath (Join-Path $root $f) -Destination $target -Force
    if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath (Join-Path $root $f)).Hash) { throw "File mismatch: $f" }
}
Write-Output "Deployed $dest"
