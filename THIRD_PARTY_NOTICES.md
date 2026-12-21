# 第三方组件与许可说明

## FFmpeg

BiliToolsGUI 通过命令行调用用户自行安装的 FFmpeg（`ffmpeg.exe`），用于音视频转码、封装和预览临时文件生成。

- **本仓库和官方 Release 都不包含 `ffmpeg.exe`，也不包含 FFmpeg 的库文件。**
- FFmpeg 是独立的第三方项目，其版权归 FFmpeg 项目及其贡献者所有。
- FFmpeg 是 Fabrice Bellard（FFmpeg 项目创始人）的商标。本项目与 FFmpeg 项目没有隶属、合作或背书关系，也不代表 FFmpeg 官方。
- FFmpeg 官方说明：FFmpeg 主体使用 LGPL v2.1 或更高版本；部分可选组件使用 GPL v2 或更高版本，具体以你下载的 FFmpeg 构建和其许可证文件为准。
- 官方许可说明：<https://ffmpeg.org/legal.html>
- 下载入口：<https://www.gyan.dev/ffmpeg/builds/> 或 <https://github.com/BtbN/FFmpeg-Builds/releases>

### 使用 FFmpeg 时需要注意

本项目的官方 Release 选择不随包分发 FFmpeg，以避免替第三方二进制承担再分发义务。用户自行下载、安装或构建 FFmpeg 时，应遵守对应 FFmpeg 构建的许可证：

- 不要删除 FFmpeg 自带的版权声明和许可证文件。
- 如果你要**随自己的程序一起分发 FFmpeg 二进制**，请自行确认并满足 FFmpeg 的许可证要求，包括提供对应版本的 FFmpeg 源代码、许可证文本、构建配置以及必要的修改说明等。
- 如果使用带 GPL 组件的 FFmpeg 构建，请确认你的整体分发方式符合 GPL 的要求。
- 本项目自身的 GPL-3.0-or-later 许可证不改变 FFmpeg 的许可证，也不代表可以忽略 FFmpeg 的许可条件。

以上说明不构成法律意见；涉及正式分发前，建议根据实际使用的 FFmpeg 构建复核许可证义务。

## whisper.cpp 与 Whisper 模型（BiliToolsGUI.Transcribe）

独立项目 BiliToolsGUI.Transcribe 通过命令行调用用户自行安装的 `whisper-cli.exe`（whisper.cpp）完成语音转写。

- **本仓库和官方 Release 都不包含 `whisper-cli.exe`、whisper.cpp 的其他二进制文件、DLL 或 GGML 模型文件。**
- whisper.cpp 是独立的第三方开源项目，采用 MIT 许可证；具体版权声明和条款以项目仓库为准：<https://github.com/ggml-org/whisper.cpp>
- 模型文件可能有独立的许可或使用条款，请以对应模型发布页面为准。
- 本项目与 whisper.cpp、OpenAI 或模型发布方没有隶属、合作或背书关系。

如果你要随自己的程序一起分发 whisper.cpp 二进制或模型文件，请自行保留其版权声明和许可证文本，并遵守对应项目的许可证要求。

## .NET 与 WPF

本项目使用 .NET 9 和 WPF。如果 Release 采用依赖框架（framework-dependent）形式发布，则运行环境中的 .NET Desktop Runtime 由用户自行安装，Release 包内不包含 .NET 运行时文件。
