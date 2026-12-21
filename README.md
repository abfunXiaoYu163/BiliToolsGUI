# BiliToolsGUI（WPF 版）

一个用于管理、整理和转换 B 站客户端缓存视频的 Windows 桌面工具，使用 C#、WPF 和 .NET 9 编写。

> 本仓库包含新 WPF 版本源码；早期 WinForms/VB.NET 版本未包含。

本项目以 **GNU General Public License v3.0 or later（GPL-3.0-or-later）** 发布。

作者 B 站主页：<https://space.bilibili.com/1437053299>

## 相关项目

- [BiliToolsGUI.Transcribe](BiliToolsGUI.Transcribe/README.md)：独立的 B 站缓存视频批量转文字工具，提取音频并用 Whisper 生成 SRT，支持敏感词替换。与主程序相互独立，主程序原有处理逻辑不变。

## 功能特性

- 浏览、搜索、筛选和批量勾选本地缓存视频
- 批量处理队列，多线程并行执行（默认最大并发数取 CPU 核数，最多 8）
- 支持仅音频、仅视频、音视频合并
- 输出文件名支持默认数字文件名（缓存文件夹编号）或按视频标题自动填充
- 一键处理规则：统一设置当前队列的文件命名、输出内容、输出格式和删除字节数
- 输出格式支持下拉选择，也允许手动填写其它格式名（如 `mp4`、`mkv`、`mp3`、`flac`）
- 实时读取 ffmpeg 控制台输出：显示百分比、时间、速度和当前文件事件（输入、输出、时长、流映射等）
- 双击缓存视频打开独立预览窗口，支持缓存弹幕 `dm1`、`dm2`……解析与渲染
- 支持滚动、顶部、底部弹幕，以及大会员专属渐变弹幕
- 自定义标题栏、亮色/暗色主题、原生最小化/最大化动画
- 程序关闭时自动清理预览临时文件

## 运行环境

| 项目 | 要求 |
|---|---|
| 操作系统 | Windows 10 / 11 x64（WPF 仅支持 Windows） |
| 运行时 | .NET 9 Desktop Runtime（运行已编译版本） |
| 开发环境 | .NET 9 SDK（编译源码） |
| FFmpeg | 需要可执行的 `ffmpeg.exe`，推荐 Gyan.dev 的 FFmpeg 9.1 essentials 或更新版本 |
| 缓存目录 | 需要 B 站客户端缓存文件夹（包含 `.m4s`、`videoInfo.json`、`dm1` 等文件） |

### 关于 FFmpeg

本仓库不包含 `ffmpeg.exe`，请自行下载后放到程序目录：

- 下载页面：[https://www.gyan.dev/ffmpeg/builds/](https://www.gyan.dev/ffmpeg/builds/)
- 备用构建：[https://github.com/BtbN/FFmpeg-Builds/releases](https://github.com/BtbN/FFmpeg-Builds/releases)

构建前可把 `ffmpeg.exe` 放到 `BiliToolsGUI.Wpf/ffmpeg.exe`，项目会自动复制到输出目录；也可以直接放到最终 `.exe` 所在目录。

**官方仓库和 Release 都不分发 FFmpeg 二进制**；FFmpeg 由用户自行获取。第三方许可与合规说明见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

`ffmpeg.exe` 必须支持读取输入音视频并使用 `-codec copy` 进行封装；是否启用 CUDA、QSV 等硬件加速取决于你使用的 FFmpeg 构建和显卡驱动。当前处理流程以兼容性优先，使用普通软件转码/封装命令。

### 路径要求

缓存目录、输出目录不能包含空格或非法路径字符；项目会按 ffmpeg 命令行要求进行校验。

## 快速开始

### 下载 Release

可以在 [Releases](https://github.com/abfunXiaoYu163/BiliToolsGUI/releases) 下载 Windows x64 的预编译包。预编译包需要：

- .NET 9 Desktop Runtime
- 用户自行准备并放到程序目录的 `ffmpeg.exe`

预编译包不会包含 FFmpeg，具体说明见第三方组件声明。

### 从源码构建

```powershell
git clone https://github.com/abfunXiaoYu163/BiliToolsGUI.git
cd BiliToolsGUI

# 把 ffmpeg.exe 放到 BiliToolsGUI.Wpf 目录下
dotnet build BiliToolsGUI.Wpf.sln -c Release

# 运行（示例）
.\BiliToolsGUI.Wpf\bin\Release\net9.0-windows\BiliToolsGUI.Wpf.exe
```

也可以直接开发运行：

```powershell
dotnet run --project BiliToolsGUI.Wpf
```

## 使用方法

1. 启动程序，点击顶部“缓存目录”选择 B 站客户端缓存文件夹。
2. 点击“输出目录”选择处理结果保存位置。
3. 在左侧列表中搜索、勾选视频，点击“加入队列”。
4. 展开队列卡片可单独设置每个任务的：
   - 仅音频 / 仅视频 / 音视频合并
   - 输出格式（可编辑）
   - 输出文件名（可使用“按标题填充”按钮）
   - 删除文件头字节数（默认 9）
5. 需要批量设置时，点击处理队列标题栏的“一键处理规则”，统一选择：
   - 默认数字文件名 / 一键填充文件名
   - 仅音频 / 仅视频 / 合并
   - 输出格式
   - 删除字节数（默认 9）
   
   一键规则只作用于当前处理队列；后续重新“加入队列”会按原逻辑重建队列。
6. 点击“开始处理”执行队列。处理中可查看百分比、目标时间/总时长、速度以及 ffmpeg 输出的文件事件。
7. 在左侧缓存列表双击视频可打开独立预览窗口，查看画面和弹幕。预览所需的临时 mp4 由 ffmpeg 从缓存 `.m4s` 生成，关闭窗口时自动删除。

## 快捷键与行为

- 双击缓存视频行：打开/切换预览窗口
- 缓存列表右键：复制 BV 号、打开所属目录
- 预览窗口：空格播放/暂停，方向键左右快退/快进，Esc 关闭
- 处理队列“加入队列”会重建队列，再次点击“开始处理”才会真正运行
- 输出文件位于输出目录，打开任务完成后可用“打开输出位置”

## 配置文件

程序运行后在程序目录生成 `config.json`，也可以参考 [config.example.json](BiliToolsGUI.Wpf/config.example.json) 手动创建：

```json
{
  "VideoPath": "D:\\BiliCache",
  "OutFolder": "D:\\BiliToolsOutput",
  "DarkTheme": false
}
```

字段含义：

- `VideoPath`：缓存目录
- `OutFolder`：输出目录
- `DarkTheme`：是否使用暗色主题

## 项目结构

```text
BiliToolsGUI.Wpf/
├─ App.xaml / App.xaml.cs         程序入口与主题初始化
├─ MainWindow.xaml / .xaml.cs     主窗口
├─ BatchRuleDialog.xaml / .xaml.cs 一键处理规则对话框
├─ PreviewWindow.xaml / .xaml.cs  独立视频预览窗口
├─ Common/                        通用工具与原生窗口辅助
├─ Controls/                      Icon、弹幕绘制控件
├─ Models/                        VideoItem、TaskItem、DanmakuItem
├─ Services/                      缓存处理、ffmpeg 调用、进度解析、配置
├─ Themes/                        主题与配色
└─ ViewModels/                    主窗口视图模型
```

## 已知限制

- 仅支持 Windows
- 目前不渲染高级弹幕、代码弹幕、BAS 弹幕（mode 7/8/9）
- 预览依赖 Windows 自带的 Media Foundation 解码器；某些 HEVC/AV1 视频可能需要系统解码扩展，失败时可用“用外部播放器打开”兜底
- 输出容器格式由文件名后缀决定；如果填写了 ffmpeg 不支持的组合，ffmpeg 会报错
- 缓存目录结构和文件头格式来自 B 站客户端；如果 B 站改变缓存格式，可能需要调整 `Services/VideoTask.cs` 和 `Services/DanmakuParser.cs`

## 许可证

Copyright (C) 2026 abfunXiaoYu163

本项目采用 **GNU General Public License v3.0 or later（GPL-3.0-or-later）**。完整许可证文本见 [LICENSE](LICENSE)。

本程序是自由软件：你可以依据自由软件基金会发布的 GNU 通用公共许可证第 3 版或更高版本的条款重新分发和/或修改它。

本程序按“现有状态”分发，不附带任何明示或默示的担保，包括但不限于对适销性或特定用途适用性的担保。详细信息请参见 GNU 通用公共许可证。

第三方组件（尤其是 FFmpeg）的许可说明见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。FFmpeg 不随本项目的官方仓库或 Release 分发。
