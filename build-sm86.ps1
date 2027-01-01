param([string]$CompilerDirectory = '', [string]$OutputFile = '')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$names = @('PEARL_CUDA_DIR','TOMINER_CLANG','TOMINER_PTXAS','PATH','CUDA_PATH')
$before = @{}
foreach ($name in $names) { $before[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
$pushed = $false
try {
    if ($CompilerDirectory) { $clang = Join-Path $CompilerDirectory 'clang++.exe' }
    elseif ($env:TOMINER_CLANG) { $clang = $env:TOMINER_CLANG }
    else { $command = Get-Command clang++.exe -ErrorAction SilentlyContinue; $clang = if ($command) { $command.Source } else { '' } }
    if (-not $clang -or -not (Test-Path -LiteralPath $clang)) { throw '请安装带 NVPTX 后端的 LLVM，并通过 PATH 或 -CompilerDirectory 指定 clang++.exe。' }
    $clang = (Resolve-Path -LiteralPath $clang).ProviderPath
    if (-not $env:CUDA_PATH) {
        $command = Get-Command ptxas.exe -ErrorAction SilentlyContinue
        if ($command) { $env:CUDA_PATH = Split-Path (Split-Path $command.Source -Parent) -Parent }
    }
    if (-not $env:CUDA_PATH -or -not (Test-Path -LiteralPath (Join-Path $env:CUDA_PATH 'bin/ptxas.exe'))) { throw '实验构建需要 CUDA Toolkit。请设置 CUDA_PATH，使其 bin/ptxas.exe 存在。' }
    $cudaBins = @((Join-Path $env:CUDA_PATH 'bin/x64'), (Join-Path $env:CUDA_PATH 'bin'))
    if (-not @($cudaBins | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'nvrtc64_130_0.dll') }).Count) { throw '实验编译器需要 CUDA 13 的 nvrtc64_130_0.dll；本路径不适用于其他 NVRTC 主版本。' }
    $task = Join-Path $root 'engine-source/target/debug/xtask.exe'
    if (-not (Test-Path -LiteralPath $task)) { throw '请先运行 build-engine.ps1 生成正式计算包及构建工具，再执行可选实验构建。' }
    if (-not $OutputFile) { $OutputFile = Join-Path $root 'output/sm86-nvidia.prlkb' }
    $OutputFile = [IO.Path]::GetFullPath($OutputFile)
    New-Item -ItemType Directory -Path (Split-Path $OutputFile -Parent) -Force | Out-Null
    $helper = Join-Path $root 'output/CudaCompiler.exe'
    New-Item -ItemType Directory -Path (Split-Path $helper -Parent) -Force | Out-Null
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { throw '未找到 .NET Framework 64 位 C# 编译器，请安装 .NET Framework 4.8。' }
    & $csc /nologo /platform:x64 /optimize+ ('/out:' + $helper) (Join-Path $root 'tooling/CudaCompiler.cs')
    if ($LASTEXITCODE -ne 0) { throw '构建实验编译工具失败。' }
    $env:PEARL_CUDA_DIR = Join-Path $root 'engine-source/kernels/cuda'
    $env:TOMINER_CLANG = $clang
    # 此入口专门使用 NVRTC 实验编译器；不覆盖正式计算包。
    $env:TOMINER_PTXAS = $helper
    $env:PATH = ($cudaBins -join ';') + ';' + $env:PATH
    Push-Location (Join-Path $root 'engine-source'); $pushed = $true
    & $task build-kernels --vendor cuda --targets sm_86,compute_75,compute_80 --clang-ptx --output $OutputFile --json
    if ($LASTEXITCODE -ne 0) { throw '生成实验计算包失败。' }
} finally {
    if ($pushed) { Pop-Location }
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $before[$name], 'Process') }
}
