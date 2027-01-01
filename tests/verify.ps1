$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$app = Join-Path $root 'dist\CyberPearl.exe'
$output = Join-Path $root 'output'
$hostData = Join-Path $output ('test-host-' + [Guid]::NewGuid().ToString('N'))
$clientData = Join-Path $output ('test-client-' + [Guid]::NewGuid().ToString('N'))
$checks = [System.Collections.Generic.List[string]]::new()
function Assert-Check($condition, $message) { if (-not $condition) { throw $message }; $checks.Add($message); Write-Output "通过：$message" }
function Connect-Local($data) {
    $endpoint = Join-Path $data 'endpoint.json'
    for ($i = 0; $i -lt 40; $i++) {
        if (Test-Path $endpoint) {
            try {
                $info = Get-Content $endpoint -Raw | ConvertFrom-Json
                $url = 'http://127.0.0.1:' + $info.port
                $token = $info.token
                if ($token) { return @{ Url = $url; Headers = @{ 'X-Pearl-Token' = $token }; Pid = $info.pid } }
            } catch { }
        }
        Start-Sleep -Milliseconds 150
    }
    throw '测试实例启动超时。'
}
function Read-State($connection) { Invoke-RestMethod ($connection.Url + '/api/state') -Headers $connection.Headers -TimeoutSec 5 }
function Post($connection, $route, $body) { Invoke-RestMethod ($connection.Url + '/api/' + $route) -Method Post -Headers $connection.Headers -ContentType 'application/json' -Body ($body | ConvertTo-Json -Depth 12 -Compress) -TimeoutSec 5 }
function Start-Instance($data) { Start-Process -FilePath $app -ArgumentList @('--test','--no-browser','--data',('"' + $data + '"')) -WindowStyle Hidden | Out-Null; Connect-Local $data }
$hostConnection = $null
$clientConnection = $null
try {
    $hostConnection = Start-Instance $hostData
    $initial = Read-State $hostConnection
    $hostConfig = $initial.config
    $hostConfig.Wallet = ''
    $hostConfig.Worker = 'test-host'
    $hostConfig.HostManager = $true
    $hostConfig.AllowAutoJoin = $true
    $hostConfig.ManagerPort = 24580
    Post $hostConnection 'config' $hostConfig | Out-Null
    $unauthorized = Invoke-WebRequest ($hostConnection.Url + '/api/state') -SkipHttpErrorCheck
    Assert-Check ($unauthorized.StatusCode -eq 403) '本地接口拒绝无会话令牌的请求'
    $badOriginHeaders = @{ 'X-Pearl-Token' = $hostConnection.Headers['X-Pearl-Token']; Origin = 'http://untrusted.invalid' }
    $badOrigin = Invoke-WebRequest ($hostConnection.Url + '/api/state') -Headers $badOriginHeaders -SkipHttpErrorCheck
    Assert-Check ($badOrigin.StatusCode -eq 403) '本地接口拒绝跨站请求'
    $invalid = $hostConfig | ConvertTo-Json -Depth 8 | ConvertFrom-Json
    $invalid.Pool = 'localhost:99999'
    $badConfig = Invoke-WebRequest ($hostConnection.Url + '/api/config') -Method Post -Headers $hostConnection.Headers -ContentType 'application/json' -Body ($invalid | ConvertTo-Json -Compress) -SkipHttpErrorCheck
    Assert-Check ($badConfig.StatusCode -eq 400 -and (Read-State $hostConnection).config.Pool -eq $hostConfig.Pool) '无效端口被拒绝且不覆盖已保存配置'
    $noWallet = Invoke-WebRequest ($hostConnection.Url + '/api/start') -Method Post -Headers $hostConnection.Headers -Body '{}' -ContentType 'application/json' -SkipHttpErrorCheck
    Assert-Check ($noWallet.StatusCode -eq 400 -and -not (Read-State $hostConnection).running) '未填写钱包时不会启动挖矿'
    $managerUrl = 'http://127.0.0.1:24580'
    $managerHeaders = @{ 'X-Pearl-Fleet-Key' = $hostConfig.HostedKey }
    $remoteUnauthorized = Invoke-WebRequest ($managerUrl + '/nodes') -SkipHttpErrorCheck
    Assert-Check ($remoteUnauthorized.StatusCode -eq 404) '已移除局域网矿机查询接口'
    $publicPage = Invoke-WebRequest $managerUrl -SkipHttpErrorCheck
    Assert-Check ($publicPage.StatusCode -eq 404) '已移除局域网登录页'
    Assert-Check ((Invoke-WebRequest $hostConnection.Url -SkipHttpErrorCheck).StatusCode -eq 404) '本地不再提供网页控制台'
    $invalidReport = Invoke-WebRequest ($managerUrl + '/report') -Method Post -Headers $managerHeaders -ContentType 'application/json' -Body '{"Id":"invalid"}' -SkipHttpErrorCheck
    Assert-Check ($invalidReport.StatusCode -eq 400) '管理端拒绝格式无效的矿机上报'
    $clientConnection = Start-Instance $clientData
    $clientConfig = (Read-State $clientConnection).config
    $clientConfig.Worker = 'test-worker'
    $clientConfig.ReportHost = ''
    $clientConfig.ReportKey = ''
    $clientConfig.AutoDiscoverManager = $true
    Post $clientConnection 'config' $clientConfig | Out-Null
    for ($i = 0; $i -lt 25; $i++) {
        $nodes = (Read-State $hostConnection).fleet
        if (($nodes | Where-Object { $_.id -eq $clientConfig.NodeId -and $_.online }).Count -gt 0) { break }
        Start-Sleep -Milliseconds 500
    }
    Assert-Check (@($nodes | Where-Object { $_.online }).Count -ge 2) '未填写地址端口密钥的客户端自动发现并接入管理端'
    $clientNode = $nodes | Where-Object id -EQ $clientConfig.NodeId
    Assert-Check ($clientNode.worker -eq 'test-worker' -and $clientNode.gpuCount -gt 0 -and $clientNode.power -gt 0 -and $clientNode.temperature -gt 0) '管理端正确显示手填矿工名和真实显卡读数'
    Assert-Check ((Read-State $clientConnection).reportStatus.StartsWith('上报正常')) '客户端显示上报成功状态'
    Assert-Check ((Read-State $clientConnection).reportStatus.Contains('自动接入')) '客户端明确显示自动接入的管理端地址'
    Assert-Check ($clientNode.gpus.Count -gt 0 -and $clientNode.gpus[0].Name -and $clientNode.gpus[0].Utilization -ge 0 -and $clientNode.gpus[0].MiningStatus) '自动上报包含每张显卡的名称负载和挖矿工况'
    Assert-Check (-not $clientNode.PSObject.Properties['wallet']) '多机上报不包含钱包地址'
    $reportHeaders = @{'X-Pearl-Fleet-Key'=$hostConfig.JoinKey}
    $reportRead = Invoke-WebRequest ($managerUrl + '/nodes') -Headers $reportHeaders -SkipHttpErrorCheck
    Assert-Check ($reportRead.StatusCode -eq 404) '自动接入凭证无法读取全部矿机'
    $fixture = [ordered]@{Id=[Guid]::NewGuid().ToString('N');Name='验收设备';Worker='test-two-gpus';Wallet='';Hashrate='80.00 TH/s';Status='挖矿中';Running=$true;GpuCount=2;Accepted=8;Rejected=1;Uptime=120;Fault='';Message='独立测试数据';Gpus=@(@{Index=0;Name='验收显卡一';Hashrate='35.00 TH/s';MiningStatus='挖矿中';Utilization=86;Power=150;Temperature=55;Accepted=3;Rejected=0},@{Index=1;Name='验收显卡二';Hashrate='45.00 TH/s';MiningStatus='挖矿中';Utilization=98;Power=170;Temperature=60;Accepted=5;Rejected=1})}
    Invoke-RestMethod ($managerUrl+'/report') -Method Post -Headers $reportHeaders -ContentType 'application/json' -Body ($fixture|ConvertTo-Json -Depth 10) | Out-Null
    $fixtureNode=(Read-State $hostConnection).fleet|Where-Object id -EQ $fixture.Id
    Assert-Check ($fixtureNode.gpus.Count -eq 2 -and $fixtureNode.gpus[0].Utilization -eq 86 -and $fixtureNode.gpus[1].Hashrate -eq '45.00 TH/s' -and $fixtureNode.rejected -eq 1) '多显卡独立负载算力和拒绝份额准确保留'
    $fixture.Gpus[0].Utilization=101
    $invalidGpu=Invoke-WebRequest ($managerUrl+'/report') -Method Post -Headers $reportHeaders -ContentType 'application/json' -Body ($fixture|ConvertTo-Json -Depth 10) -SkipHttpErrorCheck
    Assert-Check ($invalidGpu.StatusCode -eq 400) '管理端拒绝超过百分之百的显卡负载'
    $clientConfig.ReportHost='127.0.0.1';$clientConfig.ReportPort=24580;$clientConfig.ReportKey=$hostConfig.HostedKey
    Post $clientConnection 'config' $clientConfig | Out-Null
    for($i=0;$i -lt 20;$i++){if((Read-State $clientConnection).reportStatus.Contains('手动连接')){break};Start-Sleep -Milliseconds 500}
    Assert-Check ((Read-State $clientConnection).reportStatus.Contains('手动连接')) '手填管理端地址优先于自动发现'
    $hostConfig.AllowAutoJoin=$false
    Post $hostConnection 'config' $hostConfig | Out-Null
    $fixture.Gpus[0].Utilization=86
    $disabled=Invoke-WebRequest ($managerUrl+'/report') -Method Post -Headers $reportHeaders -ContentType 'application/json' -Body ($fixture|ConvertTo-Json -Depth 10) -SkipHttpErrorCheck
    Assert-Check ($disabled.StatusCode -eq 403) '关闭自动接入立即撤销仅上报凭证'
    $hostConfig.AllowAutoJoin=$true
    Post $hostConnection 'config' $hostConfig | Out-Null
    Post $clientConnection 'exit' @{} | Out-Null
    for ($i = 0; $i -lt 20; $i++) { if (-not (Get-Process -Id $clientConnection.Pid -ErrorAction SilentlyContinue)) { break }; Start-Sleep -Milliseconds 200 }
    Assert-Check (-not (Get-Process -Id $clientConnection.Pid -ErrorAction SilentlyContinue)) '退出接口能够结束客户端并清理托盘进程'
    Write-Output '正在检查 25 秒心跳离线阈值…'
    Start-Sleep -Seconds 27
    $nodes = (Read-State $hostConnection).fleet
    Assert-Check (-not ($nodes | Where-Object id -EQ $clientConfig.NodeId).online) '客户端停止上报后自动显示离线'
    Post $hostConnection 'exit' @{} | Out-Null
    for ($i = 0; $i -lt 20; $i++) { if (-not (Get-Process -Id $hostConnection.Pid -ErrorAction SilentlyContinue)) { break }; Start-Sleep -Milliseconds 200 }
    $hostConnection = Start-Instance $hostData
    $nodes = (Read-State $hostConnection).fleet
    Assert-Check (@($nodes | Where-Object id -EQ $clientConfig.NodeId).Count -eq 1) '重启管理端后保留矿机记录'
    $compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /optimize+ "/out:$output\ProcessCheck.exe" (Join-Path $PSScriptRoot 'ProcessCheck.cs')
    if ($LASTEXITCODE -ne 0) { throw '进程检查程序编译失败。' }
    & "$output\ProcessCheck.exe" $app
    Assert-Check ($LASTEXITCODE -eq 0) '进程保护容器和中文路径转义验证通过'
    @{ passed = $checks.Count; checks = $checks; time = [DateTime]::UtcNow.ToString('o') } | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $output 'verification.json') -Encoding utf8
    Write-Output "完成：$($checks.Count) 项检查通过。"
} finally {
    if ($clientConnection -and (Get-Process -Id $clientConnection.Pid -ErrorAction SilentlyContinue)) { try { Post $clientConnection 'exit' @{} | Out-Null } catch { } }
    if ($hostConnection -and (Get-Process -Id $hostConnection.Pid -ErrorAction SilentlyContinue)) { try { Post $hostConnection 'exit' @{} | Out-Null } catch { } }
}
