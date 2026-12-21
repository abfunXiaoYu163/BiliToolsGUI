# BiliToolsGUI.Transcribe

独立的 B 站缓存视频批量转文字工具：自动提取缓存视频音频，用本地 Whisper 转写为 SRT 字幕，并在写入前应用敏感词替换规则。

它是本仓库中与主程序 **BiliToolsGUI.Wpf** 相互独立的第二个项目；主程序的视频处理逻辑不受影响。

## 功能

- 选择 B 站缓存根目录，自动扫描其中带音频轨的缓存视频
- 批量勾选、全选/取消全选
- 使用 FFmpeg 提取 16kHz 单声道 WAV，使用 whisper.cpp 本地离线转写
- 输出标准 `.srt` 字幕文件
- 支持查看 ffmpeg 提取音频和 Whisper 转写的实时进度、阶段和当前事件
- 支持停止当前转写批次（结束正在运行的子进程）
- 敏感词替换规则：
  - 可配置多条 `From -> To` 规则
  - 按字面匹配、区分大小写、长词优先
  - `To` 留空表示删除匹配文本
  - 只修改 SRT 字幕正文，时间轴和序号保持不变
- 自动使用视频标题作为输出文件名，标题冲突时附加缓存文件夹编号
- 支持直接选择单个视频缓存文件夹进行转写

## 运行环境

- Windows 10 / 11 x64
- .NET 9 Desktop Runtime（运行）/ .NET 9 SDK（构建）
- FFmpeg（`ffmpeg.exe`）
- whisper.cpp（`whisper-cli.exe` 及其同目录 DLL）
- GGML Whisper 模型（例如 `ggml-base.bin`）

FFmpeg、whisper.cpp 和模型都不随本程序分发，需要自行准备。

### 获取 FFmpeg

- 推荐：[https://www.gyan.dev/ffmpeg/builds/](https://www.gyan.dev/ffmpeg/builds/)
- 备用：[https://github.com/BtbN/FFmpeg-Builds/releases](https://github.com/BtbN/FFmpeg-Builds/releases)

### 获取 whisper.cpp 与模型

- whisper.cpp Windows 发行包：[https://github.com/ggml-org/whisper.cpp/releases](https://github.com/ggml-org/whisper.cpp/releases)
  - 解压后保留 `whisper-cli.exe` 和同目录所有 DLL
- GGML 模型：[https://huggingface.co/ggerganov/whisper.cpp/tree/main](https://huggingface.co/ggerganov/whisper.cpp/tree/main)
  - 推荐 `ggml-base.bin` 或 `ggml-small.bin`
  - `ggml-tiny.bin` 只适合快速测试，中文识别质量较低

## 构建与运行

```powershell
cd BiliToolsGUI
dotnet build BiliToolsGUI.Transcribe.sln -c Release
.\BiliToolsGUI.Transcribe\bin\Release\net9.0-windows\BiliToolsGUI.Transcribe.exe
```

也可以：

```powershell
dotnet run --project BiliToolsGUI.Transcribe
```

## 使用方法

1. 点击“缓存目录”选择 B 站客户端的下载根目录，或直接选择某个视频缓存文件夹。
2. 点击“输出目录”选择 SRT 输出位置。
3. 点击“扫描缓存”，程序会扫描根目录的直接子文件夹，并识别其中的音频 `.m4s`。
4. 点击右上角“转写设置”，填写：
   - FFmpeg 程序路径
   - Whisper 程序路径（`whisper-cli.exe`）
   - GGML 模型路径
   - 语言（默认 `zh`，可以填 `auto`）
   - 敏感词替换规则
5. 在列表中勾选要转写的视频，点击“开始转写”。
6. 转写完成后，可在列表中看到输出文件路径，或点击“打开输出目录”。

点击“停止”会结束当前 FFmpeg/Whisper 子进程，并停止后续任务；已经完成的 SRT 不会被删除。

## 输出规则

- 每个视频输出一个 `.srt` 文件到输出目录。
- 文件名优先使用 `videoInfo.json` 里的标题，去除空格和 Windows 非法文件名字符；标题为空时使用缓存文件夹名。
- 同名冲突时自动追加缓存文件夹编号。
- 音频 `.m4s` 默认按 B 站缓存格式去掉前 9 字节文件头，再由 ffmpeg 提取为 16kHz 单声道 PCM WAV。
- 处理按列表顺序逐个执行，每个视频使用一次 whisper-cli 调用。

## 配置文件

配置保存在程序目录的 `transcribe-config.json`，界面操作会自动保存。可参考 [transcribe-config.example.json](transcribe-config.example.json) 手动创建：

```json
{
  "CacheRoot": "D:\\BiliCache",
  "OutputFolder": "D:\\BiliSubtitles",
  "FfmpegExecutable": "ffmpeg.exe",
  "WhisperExecutable": "whisper-cli.exe",
  "WhisperModel": "models\\ggml-base.bin",
  "Language": "zh",
  "SensitiveWordRules": [
    {
      "From": "敏感词",
      "To": "***"
    }
  ]
}
```

程序路径和模型路径可以填绝对路径，或相对于程序目录的路径。

## 已知限制

- 仅支持 Windows
- 只扫描缓存根目录的直接子文件夹；不会递归整个磁盘
- 只识别 `.m4s` 音频轨；如果 B 站缓存结构变化，可能需要更新 `Services/CacheScanner.cs`
- 文件头固定删除 9 字节；如果缓存格式变化，可能需要更新 `Services/TranscriptionPipeline.cs`
- 转写质量取决于所选模型和音频；默认不强制 GPU 加速，速度取决于 whisper.cpp 构建和机器性能
- 敏感词匹配按字面进行，不支持正则表达式

## 许可证与第三方组件

本项目是 BiliToolsGUI 仓库的一部分，采用 **GPL-3.0-or-later**。第三方组件说明见上级目录的 [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md)。

FFmpeg、whisper.cpp 和 Whisper 模型均由用户自行获取，本仓库和官方 Release 不包含这些二进制或模型文件。
