# 从源码构建 CyberPearl

构建在 Windows x64 的 PowerShell 7 中执行。运行程序只需要 NVIDIA 驱动和 .NET Framework 4.8；下面的编译工具不需要安装到矿机上。

## 准备依赖

- Windows 10 或 11 x64，.NET Framework 4.8，系统目录中可找到 64 位 C# 编译器。
- PowerShell 7：脚本使用现代 .NET 的路径与压缩 API。
- Rust 与 Cargo 的 Windows GNU 工具链：stable-x86_64-pc-windows-gnu。本地历史构建使用 Rust 1.101.0；依赖版本由 engine-source/Cargo.lock 记录。
- 带 NVPTX 后端的完整 LLVM，能够找到 clang++.exe、clang.exe。历史构建使用 Clang 20.1.3。
- NVIDIA CUDA Toolkit，包含 ptxas.exe。历史构建使用 13.1。设置 CUDA_PATH 或将 ptxas.exe 所在目录加入 PATH。
- 首次编译需要联网下载 Cargo 依赖，之后缓存保存在使用中的 CARGO_HOME。

安装 Rust 后，主动运行下面的命令安装 GNU 工具链；项目脚本不会代为安装或修改系统默认工具链：

    rustup toolchain install stable-x86_64-pc-windows-gnu
    $env:RUSTUP_TOOLCHAIN = "stable-x86_64-pc-windows-gnu"
    rustc --version --verbose

最后一条命令应显示 host: x86_64-pc-windows-gnu。已有的 RUSTUP_HOME、CARGO_HOME、RUSTUP_TOOLCHAIN 显式设置会优先使用；没有这些设置时，脚本优先识别项目中已有的 tooling/cargo 与 tooling/rustup，否则使用系统命令。干净克隆不包含开发工具链。

build-engine.ps1 从实际 rustc --print sysroot 定位 GNU 链接工具；汇编兼容程序只生成到项目的 tooling/shim，不会写入或覆盖系统 Rust 工具目录。脚本结束时恢复当前工作目录和临时环境变量。自定义 CC、CXX、AR、编译标志或链接器时，请自行保证它们与 GNU 目标兼容。

## 正式构建顺序

在仓库根目录运行：

    # LLVM 已在 PATH 中时无需指定参数；否则将下面路径换成自己的 LLVM bin 目录。
    ./build-engine.ps1 -CompilerDirectory "C:/Program Files/LLVM/bin"
    ./package.ps1

第一步构建 engine-source/target/release/tominer.exe 和 engine-source/target/prlkb/tominer-cuda.prlkb，保留既有 sm_86 原生代码与 compute_75、compute_80 兼容路径。此步骤只编译，不连接矿池、启动挖矿或执行 GPU 自检。

第二步用 build.ps1 编译原生管理界面，并生成根目录的 CyberPearl.exe、CyberPearl-Windows-x64.zip 和 CyberPearl-源码.zip。内核、计算包、说明与许可证嵌入单文件；钱包、连接密钥、历史数据、开发工具链及测试输出不应进入分发包。

如果内核已构建且只修改管理界面，可直接执行 ./build.ps1；结果在 dist/CyberPearl.exe。它不会替换或重启正在运行的客户端。重新生成分发文件使用 ./package.ps1。

## 隔离验证

完成构建或打包后，在根目录按需执行：

    ./tests/verify-display.ps1
    ./tests/verify-theme.ps1
    ./tests/verify-efficiency.ps1
    ./tests/verify-single.ps1
    ./tests/verify-package.ps1

这些脚本使用 output 下的独立目录，检查显示、主题、能效换算、单文件资源、配置持久化、收益统计以及分发包。不会使用本机的钱包配置，也不会启动 GPU 挖矿。显示检查使用离屏窗体与计时器，不修改 Windows 全局显示设置。不要将整个 output 或本机数据目录上传到仓库。其他实机性能脚本会启动内核，不属于上述隔离验证。

1.9.1 的管理界面、热点、惯性动画、主题及单文件分发已在本机通过对应检查；本次开源整理没有重新编译计算内核。现有内核的来源、固定提交、历史工具版本、校验和和硬件实测范围见 [构建与验证.md](构建与验证.md)。不同编译器或工具版本可能产生不同字节，尚未声明跨机器构建可得到完全一致的二进制。

## 可选的 SM86 实验构建

build-sm86.ps1 用 NVRTC 编译器生成独立的实验计算包，历史对比未证明它优于正式包。常规使用和开源重建不需要运行它。

先完成 build-engine.ps1，确认已有 engine-source/target/debug/xtask.exe，并安装带 nvrtc64_130_0.dll 的 CUDA 13 工具包：

    ./build-sm86.ps1 -CompilerDirectory "C:/Program Files/LLVM/bin"

默认结果是 output/sm86-nvidia.prlkb，不替换正式计算包，也不启动 GPU。可使用 -OutputFile 指定另一个文件。该实验帮助程序绑定 CUDA 13 的 NVRTC DLL 名称，其他主版本需要单独适配。
