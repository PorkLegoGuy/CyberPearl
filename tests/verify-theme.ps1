$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root ('output/theme-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out | Out-Null
$exe=Join-Path $out 'CyberPearl.exe'
Copy-Item -LiteralPath (Join-Path $root 'dist/CyberPearl.exe') -Destination $exe
$check=Join-Path $out '主题检查.exe'
& 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe' /nologo /platform:x64 /optimize+ ('/out:'+$check) /utf8output ('/reference:'+$exe) /reference:System.Windows.Forms.dll /reference:System.Drawing.dll ('/win32manifest:'+(Join-Path $root 'src/app.manifest')) (Join-Path $root 'tests/ThemeCheck.cs')
if($LASTEXITCODE){throw '主题测试编译失败'}
& $check $exe (Join-Path $out 'data')
if($LASTEXITCODE){throw '主题测试失败'}
$dateCheck=Join-Path $out '日期检查.exe'
& 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe' /nologo /platform:x64 /optimize+ ('/out:'+$dateCheck) /utf8output /reference:System.Windows.Forms.dll /reference:System.Drawing.dll ('/win32manifest:'+(Join-Path $root 'src/app.manifest')) (Join-Path $root 'tests/DateCheck.cs')
if($LASTEXITCODE){throw '日期测试编译失败'}
& $dateCheck $exe (Join-Path $out '日期')
if($LASTEXITCODE){throw '日期测试失败'}
Write-Output ('主题检查结果：'+$out)
