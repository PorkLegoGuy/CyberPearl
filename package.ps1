$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
& (Join-Path $root 'build.ps1')
$exe=Join-Path $root 'CyberPearl.exe'
Copy-Item -LiteralPath (Join-Path $dist 'CyberPearl.exe') -Destination $exe -Force
$manifest=Join-Path $root 'output\SHA256SUMS.txt'
(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()+'  CyberPearl.exe' | Set-Content -LiteralPath $manifest -Encoding utf8
$zip=Join-Path $root 'CyberPearl-Windows-x64.zip'
Compress-Archive -LiteralPath $exe,$manifest -DestinationPath $zip -Force -WarningAction SilentlyContinue
Write-Output "可单独分发的应用 $exe"
Write-Output "带校验清单的运行包 $zip"
$sourceZip = Join-Path $root 'CyberPearl-源码.zip'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$sourceFiles = @(Get-ChildItem (Join-Path $root 'src'),(Join-Path $root 'tests') -Recurse -File | Where-Object { $_.Name -notin @('compare-kernels.ps1','compare-kernels-isolated.ps1','pearl.ico') })
$sourceFiles += @(Get-ChildItem (Join-Path $root 'docs') -File -Recurse)
$sourceFiles += @(Get-ChildItem (Join-Path $root 'engine-source') -File -Recurse -Force | Where-Object { $_.FullName -notmatch '[\\/](target|\.git)[\\/]' })
$sourceFiles += @(Get-Item (Join-Path $root 'LICENSE'),(Join-Path $root 'THIRD_PARTY_NOTICES.md'),(Join-Path $root 'BUILDING.md'),(Join-Path $root '.gitignore'),(Join-Path $root '.gitattributes'),(Join-Path $root 'README.md'),(Join-Path $root '构建与验证.md'),(Join-Path $root 'build.ps1'),(Join-Path $root 'build-engine.ps1'),(Join-Path $root 'package.ps1'),(Join-Path $root 'tooling\Assembler.cs'),(Join-Path $root 'tooling\CudaCompiler.cs'),(Join-Path $root 'build-sm86.ps1'))
$sourceStream = [IO.File]::Open($sourceZip, [IO.FileMode]::Create)
$archive = [IO.Compression.ZipArchive]::new($sourceStream, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($sourceFile in $sourceFiles) {
        $entry = [IO.Path]::GetRelativePath($root, $sourceFile.FullName).Replace([char]92,[char]47)
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $sourceFile.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
} finally { $archive.Dispose(); $sourceStream.Dispose() }
Write-Output "源码包：$sourceZip"
