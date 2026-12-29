[CmdletBinding()]
param(
    [string] $MakeNSIS = "makensis.exe"
)
$ErrorActionPreference = "Stop"
$compiler = (Get-Command $MakeNSIS -CommandType Application -ErrorAction Stop).Source
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    $project = Join-Path $root "StageCue\StageCue.csproj"
    $version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Expected a three-part app version." }
    $work = Join-Path $root ("artifacts\installer\build-" + [guid]::NewGuid().ToString("N"))
    $stage = Join-Path $work "app"
    $exe = Join-Path $work "StageCue-Setup-x64.exe"
    $release = Join-Path $root "artifacts\release"
    New-Item -ItemType Directory -Path $stage, $release -Force | Out-Null
    dotnet restore $project --locked-mode
    if ($LASTEXITCODE) { throw "Locked restore failed." }
    dotnet publish $project -c Release --no-restore -o $stage
    if ($LASTEXITCODE) { throw "Publish failed." }

    # Build from an empty publish folder. Never package the operator's installation.
    $files = @("StageCue.exe", "quick-start.txt", "Demo\show.json", "Loops\concert.json", "Loops\Gold - Or solaire.txt")
    foreach ($folder in "Demo\Media", "Licenses") {
        $files += Get-ChildItem -LiteralPath (Join-Path $stage $folder) -File |
            Where-Object { $_.Extension -in ".txt", ".mp4", ".wav" } |
            ForEach-Object { Join-Path $folder $_.Name }
    }
    $pack = Get-Content -Raw -LiteralPath (Join-Path $stage "Loops\concert.json") | ConvertFrom-Json
    if ($pack.Count -ne 24 -or ($pack.By.Id | Sort-Object -Unique).Count -ne 24) { throw "Invalid concert pack." }
    foreach ($clip in $pack) {
        if ($clip.By.Provider -ne "StageCue" -or $clip.By.Id -notin 86001..86024) { throw "Invalid clip ID." }
        $files += "Loops\StageCue-$($clip.By.Id).mp4"
    }
    $files = @($files | Sort-Object -Unique)
    $payload = @()
    $remove = @()
    $bytes = 0L
    foreach ($file in $files) {
        if ($file -match '["$!*?]' -or $file.Contains("..")) { throw "Unexpected package path $file" }
        $item = Get-Item -LiteralPath (Join-Path $stage $file)
        if ($item.Length -eq 0) { throw "Empty package file $file" }
        $bytes += $item.Length
        $parent = Split-Path -Parent $file
        $payload += 'SetOutPath "$INSTDIR\' + $parent + '"'
        $payload += $(if ($item.Extension -eq ".mp4") { "SetCompress off" } else { "SetCompress auto" })
        $payload += 'File "${WORK}\app\' + $file + '"'
        $remove += 'Delete "$INSTDIR\' + $file + '"'
    }
    $payload | Set-Content -LiteralPath (Join-Path $work "payload.nsh") -Encoding utf8
    $remove | Set-Content -LiteralPath (Join-Path $work "remove.nsh") -Encoding utf8
    $size = [math]::Ceiling($bytes / 1KB)
    & $compiler /V2 "/DWORK=$work" "/DAPPVER=$version" "/DSIZEKB=$size" (Join-Path $PSScriptRoot "StageCue.nsi")
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $exe)) { throw "Installer build failed." }
    $target = Join-Path $release "StageCue-Setup-x64.exe"
    Copy-Item -LiteralPath $exe -Destination $target -Force
    $sha = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    "$sha  StageCue-Setup-x64.exe" | Set-Content -LiteralPath "$target.sha256" -Encoding ascii
    Write-Host "Built $target from $($files.Count) files in $stage"
} finally {
    Pop-Location
}
