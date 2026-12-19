# 打包 Windows 便携压缩包（功能规格 §11）：
#   框架依赖单文件 RandPlay.exe（目标机器需安装 .NET 10 或更高版本运行时）+ LICENSE + README.md
#   + THIRD-PARTY-NOTICES.md，输出到 dist/RandPlay-<版本>-<RID>.zip。
#
# 用法（在仓库根目录）：
#   powershell -ExecutionPolicy Bypass -File packaging/windows/pack.ps1
#   powershell -ExecutionPolicy Bypass -File packaging/windows/pack.ps1 -Runtime win-arm64
#   powershell -ExecutionPolicy Bypass -File packaging/windows/pack.ps1 -OutputDirectory D:\out
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',

    [string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $repoRoot 'src\RandPlay.App\RandPlay.App.csproj'
if (-not (Test-Path -LiteralPath $project)) {
    throw "找不到工程文件：$project"
}

# 版本号唯一来源（功能规格 FR-12.1）。
$props = Get-Content -LiteralPath (Join-Path $repoRoot 'Directory.Build.props') -Raw
$versionMatch = [regex]::Match($props, '<Version>\s*([^<\s]+)\s*</Version>')
if (-not $versionMatch.Success) {
    throw '无法从 Directory.Build.props 读取 <Version>。'
}
$version = $versionMatch.Groups[1].Value

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $repoRoot 'dist'
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$publishDir = Join-Path $OutputDirectory "publish\$Runtime"
$stageDir = Join-Path $OutputDirectory "stage\$Runtime"
$zipPath = Join-Path $OutputDirectory "RandPlay-$version-$Runtime.zip"

foreach ($dir in @($publishDir, $stageDir)) {
    if (Test-Path -LiteralPath $dir) {
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
}
New-Item -ItemType Directory -Path $publishDir, $stageDir -Force | Out-Null

Write-Host "发布 RandPlay $version（$Runtime，框架依赖单文件）..."
# 框架依赖单文件不支持单文件内压缩（NETSDK1176），体积交给外层 zip。
dotnet publish $project `
    --configuration Release `
    --runtime $Runtime `
    --self-contained false `
    --output $publishDir `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:RestorePackagesWithLockFile=false `
    -p:RestoreLockedMode=false `
    "-p:NuGetLockFilePath=$env:TEMP\RandPlay-no-lock.json" `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:ContinuousIntegrationBuild=true
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish 失败（退出码 $LASTEXITCODE）。"
}

$exe = Join-Path $publishDir 'RandPlay.exe'
if (-not (Test-Path -LiteralPath $exe)) {
    throw "发布结果里没有 RandPlay.exe：$publishDir"
}

Copy-Item -LiteralPath $exe -Destination $stageDir
Copy-Item -LiteralPath (Join-Path $repoRoot 'LICENSE') -Destination $stageDir
Copy-Item -LiteralPath (Join-Path $repoRoot 'README.md') -Destination $stageDir
Copy-Item -LiteralPath (Join-Path $repoRoot 'THIRD-PARTY-NOTICES.md') -Destination $stageDir

if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

Remove-Item -LiteralPath $publishDir, $stageDir -Recurse -Force
# 中间目录的父目录也一并清掉，避免 dist\publish、dist\stage 空壳残留。
foreach ($parent in @((Join-Path $OutputDirectory 'publish'), (Join-Path $OutputDirectory 'stage'))) {
    if ((Test-Path -LiteralPath $parent) -and -not (Get-ChildItem -LiteralPath $parent -Force)) {
        Remove-Item -LiteralPath $parent -Force
    }
}

$sizeMb = [math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 1)
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
Write-Host "完成：$zipPath（$sizeMb MB）"
Write-Host "SHA256：$hash"
