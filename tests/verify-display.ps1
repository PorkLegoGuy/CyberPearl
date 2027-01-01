$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root ('output/display-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'dist/CyberPearl.exe') -Destination $out
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /platform:x64 /optimize+ "/out:$out\显示检查.exe" /utf8output "/reference:$out\CyberPearl.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "/win32manifest:$root\src\app.manifest" (Join-Path $root 'tests/DisplayCheck.cs')
if($LASTEXITCODE){throw '测试编译失败'}
& (Join-Path $out '显示检查.exe') (Join-Path $out 'data')
if($LASTEXITCODE){throw '多比例及主题验证失败'}
