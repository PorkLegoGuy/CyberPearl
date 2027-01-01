$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$iconFile = Join-Path $root 'src\pearl.ico'
$maker=Join-Path $root 'output\图标生成.exe'
New-Item -ItemType Directory -Path (Split-Path $maker -Parent) -Force|Out-Null
& $compiler /nologo /define:CREATE_ICON /reference:System.Drawing.dll "/out:$maker" "$root\src\PearlMark.cs"
if($LASTEXITCODE){throw '图标工具编译失败'}
& $maker $iconFile
if($LASTEXITCODE){throw '图标生成失败'}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$payload=Join-Path $root 'output\runtime.zip'
New-Item -ItemType Directory -Path (Split-Path $payload -Parent) -Force|Out-Null
$runtimeFiles=@(
    @{source=(Join-Path $root 'engine-source\target\release\tominer.exe');entry='engine/tominer.exe'},
    @{source=(Join-Path $root 'engine-source\target\prlkb\tominer-cuda.prlkb');entry='engine/tominer-cuda.prlkb'},
    @{source=(Join-Path $root 'README.md');entry='使用说明.md'},
    @{source=(Join-Path $root 'LICENSE');entry='licenses/CyberPearl-MIT.txt'},
    @{source=(Join-Path $root 'THIRD_PARTY_NOTICES.md');entry='licenses/第三方来源.md'},
    @{source=(Join-Path $root '构建与验证.md');entry='构建与验证.md'},
    @{source=(Join-Path $root 'engine-source\LICENSE');entry='licenses/tominer-MIT.txt'}
)
$licenseFiles=@()
$licenseIndex=[Collections.Generic.List[string]]::new()
$licenseCounter=0
$licenseRoot=Join-Path $root 'tooling\cargo\registry\src'
if(-not (Test-Path $licenseRoot)){$licenseRoot=Join-Path $dist 'licenses\依赖许可证'}
foreach($f in Get-ChildItem -LiteralPath $licenseRoot -File -Recurse | Where-Object Name -Match '^(LICENSE|LICENCE|COPYING|NOTICE|UNLICENSE)([._-].*)?$' | Sort-Object FullName){
    $licenseCounter++
    $name='licenses/依赖/'+$licenseCounter.ToString('D4')+'-'+$f.Name.Substring(0,[Math]::Min(35,$f.Name.Length))
    $licenseFiles+=@{source=$f.FullName;entry=$name}
    $licenseIndex.Add($name+'  '+[IO.Path]::GetRelativePath($licenseRoot,$f.FullName))
}
if(!$licenseCounter){throw '找不到依赖许可文件，请先构建内核。'}
$indexFile=Join-Path $root 'output\依赖许可证索引.txt'
$licenseIndex|Set-Content -LiteralPath $indexFile -Encoding utf8
$licenseFiles+=@{source=$indexFile;entry='licenses/依赖许可证索引.txt'}
function Write-PearlBundle($payload,$files){
$stream=[IO.File]::Open($payload,[IO.FileMode]::Create)
$zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach($f in $files){
        $entry=$zip.CreateEntry($f.entry,[IO.Compression.CompressionLevel]::Optimal)
        $entry.LastWriteTime=[DateTimeOffset]::new(2020,1,1,0,0,0,[TimeSpan]::Zero)
        $sourceStream=[IO.File]::OpenRead($f.source)
        $entryStream=$entry.Open()
        try{$sourceStream.CopyTo($entryStream)} finally {$entryStream.Dispose();$sourceStream.Dispose()}
    }
} finally { $zip.Dispose(); $stream.Dispose() }
}
$notices=Join-Path $root 'output/依赖许可证.zip'
Write-PearlBundle $notices $licenseFiles
$runtimeFiles+=@{source=$notices;entry='licenses/依赖许可证.zip'}
Write-PearlBundle $payload $runtimeFiles
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /utf8output "/out:$dist\CyberPearl.exe" "/win32icon:$iconFile" "/win32manifest:$root\src\app.manifest" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll /reference:System.Core.dll /reference:System.IO.Compression.dll "/resource:$payload,runtime.zip" "/resource:$iconFile,pearl.ico" "$root\src\Program.cs" "$root\src\Fleet.cs" "$root\src\FleetUI.cs" "$root\src\FleetTrack.cs" "$root\src\FleetControl.cs" "$root\src\Discovery.cs" "$root\src\EmbeddedEngine.cs" "$root\src\Statistics.cs" "$root\src\MainWindow.cs" "$root\src\PearlMark.cs" "$root\src\Cockpit.cs" "$root\src\BoardModel.cs" "$root\src\Appearance.cs" "$root\src\ThemeControls.cs" "$root\src\ThemeDatePicker.cs" "$root\src\FinanceUI.cs" "$root\src\TelemetryUI.cs" "$root\src\VideoMemory.cs" "$root\src\Driver.cs" "$root\src\ProcessMeter.cs"
if ($LASTEXITCODE -ne 0) { throw '管理程序编译失败。' }
Write-Output "管理程序已生成：$dist\CyberPearl.exe"

