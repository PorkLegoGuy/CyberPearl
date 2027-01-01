param([string]$CompilerDirectory = '')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$names = @('RUSTUP_HOME','CARGO_HOME','RUSTUP_TOOLCHAIN','PATH','CC','CXX','AR','CFLAGS','CXXFLAGS','RUSTFLAGS','CARGO_BUILD_JOBS','COMPILER_PATH','PEARL_ASSEMBLER_COMPILER','CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER','TOMINER_CLANG','TOMINER_PTXAS','TOMINER_EMBED_HIP_PRLKB')
$before = @{}
foreach ($name in $names) { $before[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
$pushed = $false
try {
    # 调用者显式指定的目录优先；已有项目隔离工具链其次，最后使用系统命令。
    $localCargo = Join-Path $root 'tooling/cargo'
    $localRustup = Join-Path $root 'tooling/rustup'
    if (-not $env:CARGO_HOME -and -not $env:RUSTUP_HOME -and (Test-Path -LiteralPath (Join-Path $localCargo 'bin/cargo.exe')) -and (Test-Path -LiteralPath (Join-Path $localRustup 'toolchains'))) {
        $env:CARGO_HOME = $localCargo
        $env:RUSTUP_HOME = $localRustup
    }
    if ($env:CARGO_HOME) { $env:PATH = (Join-Path $env:CARGO_HOME 'bin') + ';' + $env:PATH }
    if (-not $env:RUSTUP_TOOLCHAIN) { $env:RUSTUP_TOOLCHAIN = 'stable-x86_64-pc-windows-gnu' }
    $cargo = Get-Command cargo.exe -ErrorAction SilentlyContinue
    $rustc = Get-Command rustc.exe -ErrorAction SilentlyContinue
    if (-not $cargo -or -not $rustc) { throw '未找到 Rust 命令。请先安装 rustup，然后运行 rustup toolchain install stable-x86_64-pc-windows-gnu；脚本不会自动安装或改变默认工具链。' }
    $sysrootLines = & $rustc.Source --print sysroot
    if ($LASTEXITCODE -ne 0 -or -not $sysrootLines) { throw '无法读取 GNU 工具链。请运行 rustup toolchain install stable-x86_64-pc-windows-gnu；也可在当前会话设置 RUSTUP_TOOLCHAIN 为已安装的 GNU 工具链。' }
    $sysroot = ($sysrootLines -join '').Trim()
    $version = & $rustc.Source --version --verbose
    if ($LASTEXITCODE -ne 0 -or ($version -join [Environment]::NewLine) -notmatch '(?m)^host: x86_64-pc-windows-gnu\s*$') { throw '当前 rustc 不是 Windows x64 GNU 工具链。请在当前会话运行 $env:RUSTUP_TOOLCHAIN="stable-x86_64-pc-windows-gnu"，再重试。' }
    $rustBin = Join-Path $sysroot 'lib/rustlib/x86_64-pc-windows-gnu/bin'
    $rustTools = Join-Path $rustBin 'self-contained'
    $linker = Join-Path $rustTools 'x86_64-w64-mingw32-gcc.exe'
    $archiver = Join-Path $rustBin 'llvm-ar.exe'
    if (-not (Test-Path -LiteralPath $linker) -or -not (Test-Path -LiteralPath $archiver)) { throw '当前 GNU sysroot 缺少链接工具或 llvm-ar.exe。请使用 rustup toolchain install stable-x86_64-pc-windows-gnu 安装完整工具链。' }
    if ($CompilerDirectory) { $clang = Join-Path $CompilerDirectory 'clang++.exe' }
    elseif ($env:TOMINER_CLANG) { $clang = $env:TOMINER_CLANG }
    else { $command = Get-Command clang++.exe -ErrorAction SilentlyContinue; $clang = if ($command) { $command.Source } else { '' } }
    if (-not $clang -or -not (Test-Path -LiteralPath $clang)) { throw '未找到 clang++.exe。请安装带 NVPTX 后端的 LLVM，将其加入 PATH，或使用 -CompilerDirectory 指定 bin 目录。' }
    $clang = (Resolve-Path -LiteralPath $clang).ProviderPath
    $compiler = Split-Path $clang -Parent
    $targets = & $clang --print-targets
    if ($LASTEXITCODE -ne 0 -or ($targets -join [Environment]::NewLine) -notmatch 'nvptx') { throw '所选 LLVM 未提供 NVPTX 后端，请更换完整 LLVM 构建。' }
    $clangC = Join-Path $compiler 'clang.exe'
    if (-not (Test-Path -LiteralPath $clangC)) { $clangC = Join-Path $compiler 'clang-20.exe' }
    if (-not (Test-Path -LiteralPath $clangC)) { throw '所选 LLVM 目录缺少 clang.exe，请提供完整的 LLVM bin 目录。' }
    if (-not $env:TOMINER_PTXAS) {
        $assembler = if ($env:CUDA_PATH) { Join-Path $env:CUDA_PATH 'bin/ptxas.exe' } else { '' }
        if (-not $assembler -or -not (Test-Path -LiteralPath $assembler)) { $command = Get-Command ptxas.exe -ErrorAction SilentlyContinue; $assembler = if ($command) { $command.Source } else { '' } }
        if (-not $assembler -or -not (Test-Path -LiteralPath $assembler)) { throw '未找到 ptxas.exe。请安装 CUDA Toolkit，并设置 CUDA_PATH 或将 ptxas.exe 加入 PATH。' }
        $env:TOMINER_PTXAS = $assembler
    }
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { throw '未找到 .NET Framework 64 位 C# 编译器，请安装 .NET Framework 4.8。' }
    $shim = Join-Path $root 'tooling/shim'
    New-Item -ItemType Directory -Path $shim -Force | Out-Null
    & $csc /nologo /optimize+ ('/out:' + (Join-Path $shim 'as.exe')) (Join-Path $root 'tooling/Assembler.cs')
    if ($LASTEXITCODE -ne 0) { throw '构建汇编兼容工具失败。' }
    Copy-Item -LiteralPath (Join-Path $shim 'as.exe') -Destination (Join-Path $shim 'x86_64-w64-mingw32-as.exe') -Force
    # 兼容程序只写入项目目录，不覆盖 rustup 或系统中的汇编器。
    $env:PATH = "$shim;$rustTools;$compiler;$env:PATH"
    if (-not $env:COMPILER_PATH) { $env:COMPILER_PATH = $shim }
    if (-not $env:CC) { $env:CC = $clangC }
    if (-not $env:CXX) { $env:CXX = $clang }
    if (-not $env:AR) { $env:AR = $archiver }
    if (-not $env:CFLAGS) { $env:CFLAGS = '--target=x86_64-w64-windows-gnu' }
    if (-not $env:CXXFLAGS) { $env:CXXFLAGS = '--target=x86_64-w64-windows-gnu' }
    if (-not $env:RUSTFLAGS) { $env:RUSTFLAGS = '-C link-self-contained=yes -C target-feature=+crt-static' }
    if (-not $env:CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER) { $env:CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER = $linker }
    if (-not $env:CARGO_BUILD_JOBS) { $env:CARGO_BUILD_JOBS = '8' }
    if (-not $env:PEARL_ASSEMBLER_COMPILER) { $env:PEARL_ASSEMBLER_COMPILER = $env:CC }
    $env:TOMINER_CLANG = $clang
    if (-not $env:TOMINER_EMBED_HIP_PRLKB) { $env:TOMINER_EMBED_HIP_PRLKB = 'none' }
    Push-Location (Join-Path $root 'engine-source'); $pushed = $true
    # 保留既有目标，只构建计算包和内核，不启动挖矿或 GPU 自检。
    & $cargo.Source xtask build-kernels --vendor cuda --targets sm_86,compute_75,compute_80 --clang-ptx --json
    if ($LASTEXITCODE -ne 0) { throw 'CUDA 计算包编译失败。' }
    & $cargo.Source xtask build-release --json
    if ($LASTEXITCODE -ne 0) { throw '挖矿内核编译失败。' }
} finally {
    if ($pushed) { Pop-Location }
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $before[$name], 'Process') }
}
