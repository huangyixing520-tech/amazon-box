$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "src\Shopick.Desktop\Shopick.Desktop.csproj"
$apiProject = Join-Path $root "src\Shopick.Api\Shopick.Api.csproj"
$publishDir = Join-Path $root "artifacts\publish"
$apiPublishDir = Join-Path $root "artifacts\publish-api"
$installerScript = Join-Path $PSScriptRoot "Shopick.iss"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 10 SDK 未安装。请先从 https://dotnet.microsoft.com/download 安装。"
}

Remove-Item $publishDir -Recurse -Force -ErrorAction SilentlyContinue
New-Item $publishDir -ItemType Directory -Force | Out-Null

dotnet publish $project `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    --output $publishDir `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:PublishTrimmed=false `
    -p:DebugType=None

if ($LASTEXITCODE -ne 0) {
    throw "跨平台桌面端发布失败。"
}

Remove-Item $apiPublishDir -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish $apiProject `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    --output $apiPublishDir `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:PublishTrimmed=false `
    -p:DebugType=None

if ($LASTEXITCODE -ne 0) {
    throw "本地 API 发布失败。"
}

Copy-Item (Join-Path $apiPublishDir "*") $publishDir -Recurse -Force

$isccCandidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc) {
    throw "未找到 Inno Setup 6。请从 https://jrsoftware.org/isinfo.php 安装后重试。"
}

& $iscc $installerScript
if ($LASTEXITCODE -ne 0) {
    throw "安装包生成失败。"
}

Write-Host "安装包已生成：$root\artifacts\installer\Shopick-Setup-0.1.0.exe"
