$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $root 'CyberPearl-Windows-x64.zip'))
try {
    $manifest = $archive.GetEntry('SHA256SUMS.txt')
    if (-not $manifest) { throw '运行包缺少校验和文件。' }
    $reader = [IO.StreamReader]::new($manifest.Open())
    try { $lines = $reader.ReadToEnd() -split [char]10 } finally { $reader.Dispose() }
    $count = 0
    foreach ($line in $lines) {
        if ($line.Trim() -notmatch '^([0-9a-f]{64})  (.+)$') { continue }
        $expected = $Matches[1]
        $name = $Matches[2]
        $entry = $archive.GetEntry($name)
        if (-not $entry) { throw ('缺少文件：' + $name) }
        $stream = $entry.Open()
        $algorithm = [Security.Cryptography.SHA256]::Create()
        try {
            $hash = [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-','').ToLowerInvariant()
            if ($hash -ne $expected) { throw ('校验失败：' + $name) }
        } finally { $stream.Dispose(); $algorithm.Dispose() }
        $count++
    }
    if ($count -ne 1 -or $archive.Entries.Count -ne 2 -or $name -ne 'CyberPearl.exe') { throw '运行包应只含单文件程序和校验清单。' }
    if((Get-FileHash (Join-Path $root $name)).Hash -ne $expected){throw '单独分发的文件与压缩包版本不一致。'}
    Write-Output "运行包 $count 个文件校验和全部通过。"
} finally { $archive.Dispose() }
$binary=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $root 'CyberPearl.exe')))
$stream=$binary.GetManifestResourceStream('runtime.zip')
$payload=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read)
try {
    if($payload.Entries | Where-Object { $_.FullName -match '\.(htm|html|js)$' }){throw '运行包内包含多余的网页资源'}
    foreach($item in @('engine/tominer.exe','engine/tominer-cuda.prlkb','licenses/CyberPearl-MIT.txt','licenses/第三方来源.md','licenses/tominer-MIT.txt','licenses/依赖许可证.zip','使用说明.md','构建与验证.md')){if(!$payload.GetEntry($item)){throw ('内置资源缺失 '+$item)}}
    if(@($payload.Entries|Where-Object FullName -Match '(^|/)(config|statistics|fleet|endpoint)\.json$').Count){throw '不应该打包私人配置。'}
    $notices = [IO.Compression.ZipArchive]::new($payload.GetEntry('licenses/依赖许可证.zip').Open(),[IO.Compression.ZipArchiveMode]::Read)
    try { $licenses=@($notices.Entries|Where-Object FullName -Like 'licenses/依赖/*').Count } finally { $notices.Dispose() }
    if($licenses -lt 300){throw '依赖许可文件缺失'}
    Write-Output "程序内置资源已核对，包含 $licenses 份依赖许可。"
} finally {$payload.Dispose();$stream.Dispose()}
$source = [IO.Compression.ZipFile]::OpenRead((Join-Path $root 'CyberPearl-源码.zip'))
try {
    foreach($required in @('LICENSE','THIRD_PARTY_NOTICES.md','BUILDING.md','.gitignore','.gitattributes')){if(!$source.GetEntry($required)){throw ('源码包缺少开源文件：'+$required)}}
    if (@($source.Entries | Where-Object FullName -Match '(^|/)(compare-kernels|compare-kernels-isolated)[.]ps1$').Count) { throw '源码包混入本机专用性能脚本。' }
    if (-not $source.GetEntry('src/Program.cs') -or -not $source.GetEntry('engine-source/Cargo.lock')) { throw '源码包结构不完整。' }
    if (@($source.Entries | Where-Object FullName -Match '(^|/)(target|\.git)/').Count) { throw '源码包混入编译缓存。' }
    Write-Output "源码包结构通过，共 $($source.Entries.Count) 个文件。"
} finally { $source.Dispose() }
Get-Item (Join-Path $root 'CyberPearl.exe'),(Join-Path $root 'CyberPearl-Windows-x64.zip'),(Join-Path $root 'CyberPearl-源码.zip') | Select-Object Name,Length | ConvertTo-Json
