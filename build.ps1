param([string]$Version = "2.1.0-lite.1")
$ErrorActionPreference = "Stop"
$cleanVersion = $Version -replace '^v', ''
dotnet build .\src\STranslate.slnx --configuration Release --no-incremental `
  /p:Version=$cleanVersion `
  /p:FileVersion=2.1.0.1 `
  /p:InformationalVersion=$cleanVersion
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$plugins = ".\src\.artifacts\Lite\Release\Plugins"
if (Test-Path -LiteralPath $plugins) {
  throw "轻量版发布输出不应包含 Plugins 目录：$plugins"
}
Write-Host "STranslate Lite $cleanVersion 构建完成。" -ForegroundColor Green
