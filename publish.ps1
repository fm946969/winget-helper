param(
    [string]$Version = "0.1.0"
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$publishDirectory = Join-Path $root "artifacts\publish"
$installerScript = Join-Path $root "installer\WingetHelper.iss"
$installerPath = Join-Path $root "artifacts\WingetHelper-Setup.exe"

dotnet publish (Join-Path $root "src\WingetHelper.App\WingetHelper.App.csproj") `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    "-p:Version=$Version" `
    --output $publishDirectory
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

Get-ChildItem -Path $publishDirectory -Filter "*.pdb" -File | Remove-Item -Force

$compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
$compilerCandidates = @(
    $compiler,
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
)
$compiler = $compilerCandidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $compiler) {
    throw "Inno Setup 6 is required. Install it from https://jrsoftware.org/isinfo.php and run this script again."
}

& $compiler "/DMyAppVersion=$Version" $installerScript
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed with exit code $LASTEXITCODE."
}

Write-Output "Installer created: $installerPath"
