[CmdletBinding()]
param([switch]$WithModels)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$oldModelPath = $env:SEE_ME_TEST_MODELS
Push-Location $root
try {
    if ($WithModels) {
        $env:SEE_ME_TEST_MODELS = Join-Path $root 'artifacts\test-models'
    }
    dotnet restore tests\SeeMe.Tests.csproj --locked-mode
    if ($LASTEXITCODE) { throw 'Dependency restore failed.' }
    dotnet test tests\SeeMe.Tests.csproj --no-restore -c Release -warnaserror
    if ($LASTEXITCODE) { throw 'Tests failed.' }
    dotnet publish src\SeeMe.csproj --no-restore -c Release -o artifacts\win-x64 -warnaserror
    if ($LASTEXITCODE) { throw 'Publish failed.' }

    $binary = Get-Item -LiteralPath 'artifacts\win-x64\see-me.exe'
    $check = Start-Process -FilePath $binary.FullName -ArgumentList '--self-test' -WindowStyle Hidden -PassThru -Wait
    if ($check.ExitCode -ne 0) { throw "The published EXE failed its offline self-test ($($check.ExitCode))." }
    $hash = (Get-FileHash -LiteralPath $binary.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$($binary.FullName).sha256" -Value "$hash  see-me.exe" -Encoding ascii
    Write-Host "Built $($binary.FullName)"
    Write-Host "SHA-256 $hash"
} finally {
    $env:SEE_ME_TEST_MODELS = $oldModelPath
    Pop-Location
}
