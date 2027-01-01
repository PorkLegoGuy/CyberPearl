# 第三方来源与许可证

CyberPearl 的 Windows 管理界面、监控与局域网管理代码、构建脚本按根目录 [MIT 许可证](LICENSE) 开放。第三方代码保留各自版权与许可证。

## tominer

- 上游仓库：<https://github.com/tomprl/tominer>
- 源码版本：1.1.3。
- 固定提交：`16a9932fc7538fa499685191b5c52b9b085af7e4`。
- 版权：Copyright (c) 2026 Tom Pearl。
- 许可证：[engine-source/LICENSE](engine-source/LICENSE)，MIT。

`engine-source/` 保留该版本的源码，包含为 Windows Clang 目标与 SM86 PTX/CUBIN 构建适配的改动。构建适配不等于新的计算算法，也不构成算力提升保证。嵌套的上游 Git 历史和构建缓存不进入本仓库。

Cargo 第三方依赖版本记录在 `engine-source/Cargo.lock`。完整构建使用 Cargo 下载的各依赖许可证，随运行包内置的 `licenses/依赖许可证.zip` 和索引一同分发；没有把这些依赖统称为本项目原创代码。

## 功能与视觉参考

- Cyberminer：<https://github.com/CyberHighPing/Cyberminer>。参考能效与驱动限制状态的展示思路，本版本没有引入其代码、依赖或计算内核。
- 界面采用自行绘制的显卡线框、矢量风扇、单线字形与气流效果。用户提供的视觉参考视频、截图、音乐及第三方品牌素材不在本仓库中分发。
- 界面使用系统可用字体，不随仓库分发字体文件。

NVIDIA 驱动、CUDA Toolkit、LLVM、Rust 和 Windows/.NET 是运行或构建所需的独立工具；它们的许可不由本项目的 MIT 许可证替代。
