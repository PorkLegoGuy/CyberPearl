$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root ('output/单文件检查-'+[Guid]::NewGuid().ToString('N').Substring(0,10))
$bin=Join-Path $out '空白 目录'
$data=Join-Path $out '本地数据'
New-Item -ItemType Directory -Force -Path $bin,$data | Out-Null
$exe=Join-Path $bin 'CyberPearl.exe'
Copy-Item -LiteralPath (Join-Path $root 'CyberPearl.exe') -Destination $exe
$ErrorActionPreference='Stop'
function Open-Pearl($folder){
  $info=Get-Content -Raw (Join-Path $folder 'endpoint.json') | ConvertFrom-Json
  $base='http://127.0.0.1:'+$info.port
  $token=$info.token
  @{base=$base;headers=@{'X-Pearl-Token'=$token};proc=$info.pid}
}
function Read-Pearl($c) {Invoke-RestMethod ($c.base+'/api/state') -Headers $c.headers -TimeoutSec 4}
function Send-Pearl($c,$route,$data){Invoke-RestMethod ($c.base+'/api/'+$route) -Method Post -Headers $c.headers -ContentType 'application/json' -Body ($data|ConvertTo-Json -Depth 12 -Compress) -TimeoutSec 4|Out-Null}
function Start-PearlTest {
    $proc=Start-Process -FilePath $exe -WorkingDirectory $bin -WindowStyle Hidden -ArgumentList ('--test --headless --data "'+$data+'"') -PassThru
    for($attempt=0;$attempt -lt 80;$attempt++){
        Start-Sleep -Milliseconds 200
        if($proc.HasExited){throw '测试进程提前退出'}
        if(Test-Path (Join-Path $data 'endpoint.json')){
            try { $c=Open-Pearl $data
                if($c.proc -eq $proc.Id -and (Read-Pearl $c).history.Count){return $c}
            }catch{}
        }
    }
    if(!$proc.HasExited){$proc.Kill()}
    throw '单文件运行超时'
}
function Close-PearlTest($c){$p=Get-Process -Id $c.proc; Send-Pearl $c 'exit' @{};if(!$p.WaitForExit(6000)){throw '测试程序未退出'}}
$c=$null
try {
    $c=Start-PearlTest
    $s=Read-Pearl $c
    if(!$s.minerFound -or $s.running -or $s.config.Wallet -or $s.config.TrayStart -or $s.config.Theme -ne 'system'){throw '首次启动默认值不正确'}
    $cfg=$s.config
    $cfg.Worker='test-123';$cfg.Theme='light';$cfg.CoinsPerTHDay=0.12;$cfg.CoinPriceCny=3;$cfg.PreviewTHs=60;$cfg.EstimatePoolFee=2;$cfg.NotifyWorkerChanges=$false;$cfg.AutoDiscoverManager=$false
    Send-Pearl $c 'config' $cfg
    $today=Get-Date -Format yyyy-MM-dd
    Send-Pearl $c 'receipt' @{day=$today;coins=1.2}
    Send-Pearl $c 'receipt' @{day=$today;coins=3.4}
    $bundle=Join-Path (Split-Path $cfg.MinerPath -Parent) 'tominer-cuda.prlkb'
    if(!$bundle.StartsWith((Join-Path $data 'runtime\'),[StringComparison]::OrdinalIgnoreCase)){throw '测试目录无效'}
    Close-PearlTest $c
    $c=$null
    [IO.File]::WriteAllText($bundle,'仅破坏隔离测试副本验证修复能力')
    Remove-Item -LiteralPath $cfg.MinerPath
    $c=Start-PearlTest
    $s=Read-Pearl $c
    if($s.config.Theme -ne 'light' -or $s.config.Worker -ne 'test-123' -or $s.config.NotifyWorkerChanges -or $s.earnings.Receipts.Count -ne 1 -or $s.earnings.Receipts[0].Coins -ne 3.4 -or [Math]::Abs($s.earnings.DailyCoins-7.056) -gt 0.000001){throw '配置、收益、实收持久化失败'}
    if((Get-FileHash $bundle).Hash -ne (Get-FileHash (Join-Path $root 'engine-source/target/prlkb/tominer-cuda.prlkb')).Hash -or (Get-FileHash $cfg.MinerPath).Hash -ne (Get-FileHash (Join-Path $root 'engine-source/target/release/tominer.exe')).Hash){throw '资源修复失败'}
    if(@(Get-ChildItem -LiteralPath $bin -Force).Count -ne 1){throw '程序在分发目录留下额外文件'}
    Write-Output '单文件独立启动、中文路径、主题偏好、配置与实收恢复、收益计算、内核和计算包自动修复通过。'
} finally { if($c){Close-PearlTest $c} }
$out=Join-Path $root ('output/stats-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out | Out-Null
Copy-Item -LiteralPath $exe -Destination (Join-Path $out 'CyberPearl.exe')
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /platform:x64 /optimize+ "/out:$out\统计检查.exe" /utf8output "/reference:$out\CyberPearl.exe" (Join-Path $root 'tests/StatisticsCheck.cs')
if($LASTEXITCODE){throw '测试编译失败'}
& (Join-Path $out '统计检查.exe') $out
if($LASTEXITCODE){throw '统计验证失败'}
