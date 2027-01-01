$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root ('output/control-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'dist/CyberPearl.exe') -Destination $out
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /platform:x64 /optimize+ "/out:$out\远程检查.exe" /utf8output "/reference:$out\CyberPearl.exe" /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll (Join-Path $root 'tests/ControlCheck.cs')
if($LASTEXITCODE){throw '测试编译失败'}
& (Join-Path $out '远程检查.exe') $out
if($LASTEXITCODE){throw '授权及回执检查失败'}
