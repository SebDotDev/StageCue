# Run from an interactive Windows desktop. Only diagnostic processes are launched.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    $project = '.\StageCue\StageCue.csproj'
    dotnet restore $project --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed. Check the .NET SDK version and NuGet access.' }

    dotnet build $project -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

    $exe = (Resolve-Path -LiteralPath '.\StageCue\bin\Release\net10.0-windows\win-x64\StageCue.exe').Path
    $logs = (New-Item -ItemType Directory -Force -Path '.\artifacts\checks').FullName

    foreach ($mode in 'self-test', 'ui-test') {
        $log = Join-Path $logs "$mode.txt"
        $arguments = '--{0} "{1}"' -f $mode, $log
        Write-Host "Running $mode"
        $process = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
        if ($process.ExitCode -ne 0) {
            if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 15 }
            throw "$mode failed with exit code $($process.ExitCode). See $log"
        }
        $passed = @(Select-String -LiteralPath $log -Pattern '^PASS ').Count
        if ($passed -eq 0) { throw "No passing checks reported in $log" }
        Write-Host "$passed checks passed in $mode"
    }
    Write-Host "Logs and console snapshots are in $logs"
}
finally {
    Pop-Location
}
