$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root ('output/efficiency-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out | Out-Null
$exe=Join-Path $out 'CyberPearl.exe'
Copy-Item -LiteralPath (Join-Path $root 'dist/CyberPearl.exe') -Destination $exe
$check=Join-Path $out '能效检查.exe'
& 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe' /nologo /platform:x64 /optimize+ ('/out:'+$check) /utf8output ('/reference:'+$exe) /reference:System.Windows.Forms.dll /reference:System.Drawing.dll ('/win32manifest:'+(Join-Path $root 'src/app.manifest')) (Join-Path $root 'tests/EfficiencyCheck.cs')
if($LASTEXITCODE){throw '能效测试编译失败'}
& $check (Join-Path $out 'data')
if($LASTEXITCODE){throw '能效测试失败'}
Write-Output ('能效检查结果：'+$out)
