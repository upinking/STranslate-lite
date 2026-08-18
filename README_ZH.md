# STranslate Lite

[English](README.md) | 简体中文

STranslate Lite 是一个 Windows 划词翻译托盘应用：选中文字后按 `Alt+D`，译文会以流式方式显示在鼠标附近。

本项目基于 [STranslate](https://github.com/STranslate/STranslate) 精简重构，保留原项目名称、安装身份和 MIT 许可证，并专注于单一的划词翻译体验。

## 功能

- 默认全局快捷键 `Alt+D`，支持自定义并检测冲突。
- 模拟复制选中文字，并尽力恢复原剪贴板内容。
- 中文自动翻译成英文，其他语言翻译成简体中文。
- 使用 OpenAI Chat Completions 兼容接口，支持流式输出、取消和重试。
- 译文窗口自动避开屏幕边缘，适配多显示器和 DPI 缩放。
- 点击译文即可复制；`Esc`、失焦或再次按快捷键可关闭窗口。
- 设置页可配置 API 地址、API Key、模型、温度、提示词、快捷键和开机启动。
- 可从旧版配置中导入当前启用的 DeepSeek 服务，并在迁移前备份旧配置。

## 使用方法

1. 从 Releases 下载并安装最新版。
2. 在托盘菜单中打开“设置”。
3. 填写 OpenAI 兼容服务的 API 地址、API Key 和模型，并测试连接。
4. 在任意支持复制的程序中选中文字。
5. 按 `Alt+D` 查看翻译结果。

配置默认保存在：

```text
%APPDATA%\STranslate\Settings\LiteSettings.json
```

API Key 仅保存在本机配置文件中，不会写入日志。

## 构建

要求：Windows 10/11、.NET 10 SDK，以及打包安装程序时使用的 [Velopack CLI](https://docs.velopack.io/packaging/overview)。

```powershell
dotnet build .\src\STranslate.slnx --configuration Release
dotnet test .\src\Tests\STranslate.Tests\STranslate.Tests.csproj --configuration Release --no-build
```

生成安装包：

```powershell
dotnet tool install -g vpk
.\build.ps1 -Version 2.1.0-lite.8
.\post_build.ps1 -Version 2.1.0-lite.8
```

产物位于 `publish` 目录。

## 上游项目与许可证

本项目由 [STranslate/STranslate](https://github.com/STranslate/STranslate) 精简重构而来。感谢原项目作者和贡献者。

代码依据 [MIT License](LICENSE) 发布。
