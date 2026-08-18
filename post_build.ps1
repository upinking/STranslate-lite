param([string]$Version = "2.1.0-lite.1")
$ErrorActionPreference = "Stop"
$cleanVersion = $Version -replace '^v', ''
$sourcePath = ".\src\.artifacts\Lite\Release"
$outputPath = ".\publish"
$iconPath = ".\src\STranslate\Resources\updater.ico"
if (-not (Test-Path -LiteralPath $sourcePath)) { throw "请先运行 build.ps1。" }
$vpk = Get-Command vpk -ErrorAction SilentlyContinue
if (-not $vpk) {
  $fallback = Join-Path $env:USERPROFILE ".dotnet\tools\vpk.exe"
  if (-not (Test-Path -LiteralPath $fallback)) { throw "未安装 Velopack CLI（vpk）。" }
  $vpk = $fallback
}
New-Item -ItemType Directory -Path $outputPath -Force | Out-Null
& $vpk pack -u STranslate -v $cleanVersion -p $sourcePath -o $outputPath -i $iconPath `
  --framework net10-x64-desktop `
  --delta None `
  --skipVeloAppCheck true
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "STranslate Lite 安装包已生成。" -ForegroundColor Green
