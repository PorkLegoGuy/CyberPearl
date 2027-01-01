$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$app=Join-Path $root 'dist\CyberPearl.exe'
$hostData=Join-Path $root 'output\ui-v12'
$clientData=Join-Path $root 'output\ui-v12-client'
function Connect($data){
    for($i=0;$i -lt 40;$i++){
        try{
            $e=Get-Content (Join-Path $data 'endpoint.json') -Raw|ConvertFrom-Json
            $u='http://127.0.0.1:'+$e.port
            $t=$e.token
            if($t){return @{Url=$u;Headers=@{'X-Pearl-Token'=$t};Pid=$e.pid}}
        }catch{}
        Start-Sleep -Milliseconds 150
    }
    throw '隔离测试实例启动失败。'
}
function Start-Instance($data){Start-Process -FilePath $app -ArgumentList ('--test --headless --data "'+$data+'"') -WindowStyle Hidden;Connect $data}
function State($c){Invoke-RestMethod ($c.Url+'/api/state') -Headers $c.Headers}
function Post($c,$route,$body){Invoke-RestMethod ($c.Url+'/api/'+$route) -Method Post -Headers $c.Headers -ContentType 'application/json' -Body ($body|ConvertTo-Json -Depth 10)|Out-Null}
$hostConnection=$null;$clientConnection=$null
try{
    $hostConnection=Start-Instance $hostData
    $c=(State $hostConnection).config;$c.HostManager=$true;$c.ManagerPort=24582;$c.AllowAutoJoin=$true;$c.Worker='ui-manager';$c.AutoStart=$false
    Post $hostConnection 'config' $c
    $clientConnection=Start-Instance $clientData
    $clientConfig=(State $clientConnection).config;$clientConfig.ReportHost='';$clientConfig.ReportKey='';$clientConfig.HostManager=$false;$clientConfig.AutoDiscoverManager=$true;$clientConfig.AutoStart=$false
    Post $clientConnection 'config' $clientConfig
    for($i=0;$i -lt 35;$i++){if((State $clientConnection).reportStatus.Contains('自动接入')){break};Start-Sleep -Milliseconds 500}
    if(-not (State $clientConnection).reportStatus.StartsWith('上报正常')){throw '首次自动接入失败。'}
    Post $hostConnection 'exit' @{}
    Wait-Process -Id $hostConnection.Pid -Timeout 5 -ErrorAction SilentlyContinue
    for($i=0;$i -lt 35;$i++){if(-not (State $clientConnection).reportStatus.StartsWith('上报正常')){break};Start-Sleep -Milliseconds 500}
    if((State $clientConnection).reportStatus.StartsWith('上报正常')){throw '管理端离线后客户端仍显示连接正常。'}
    $hostConnection=Start-Instance $hostData
    for($i=0;$i -lt 70;$i++){
        $s=State $clientConnection
        if($s.reportStatus.StartsWith('上报正常') -and @((State $hostConnection).fleet|Where-Object {$_.id -eq $clientConfig.NodeId -and $_.online}).Count -eq 1){break}
        Start-Sleep -Milliseconds 500
    }
    if(-not $s.reportStatus.StartsWith('上报正常')){throw '管理端恢复后客户端没有自动重连。'}
    if(@((State $hostConnection).fleet|Where-Object {$_.id -eq $clientConfig.NodeId -and $_.online}).Count -ne 1){throw '重连后未在主管理端显示在线。'}
    @{passed=$true;checks=@('主管理端退出后显示断线','主管理端重启后自动重连','恢复逐卡状态上报');time=[DateTime]::UtcNow.ToString('o')}|ConvertTo-Json|Set-Content (Join-Path $root 'output\reconnect-verification.json') -Encoding utf8
    '通过：管理端中断后客户端显示断线，并在管理端恢复后自动重连、恢复显卡工况上报。'
}finally{
    foreach($connection in @($clientConnection,$hostConnection)){if($connection -and (Get-Process -Id $connection.Pid -ErrorAction SilentlyContinue)){try{Post $connection 'exit' @{}}catch{}}}
}
