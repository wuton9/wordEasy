# 沃得易 · Easy Word

把「选中文字 → 立即翻译」做成顺手的小工具：鼠标侧键或快捷键取词，浮窗显示原文、音标、
语境义与译义；浮窗支持卡片 / 气泡 / 固定位置三种模式，并提供历史记录、单词本与
CSV / Anki / PDF 导出。

本仓库包含两个平台的**原生重写实现**：

| 平台 | 技术 | 产物 |
| --- | --- | --- |
| macOS | Swift + AppKit（菜单栏应用） | `沃得易.app` / `.dmg` |
| Windows | C# / WinForms（.NET 8 自包含） | `WordEasy.exe`（单文件，无需运行时） |

> 项目最初来自一个 Windows 安装包（.NET 安装器 + PyInstaller/Python 的 `mouseTranslate.exe`）。
> 由于 Windows PE 程序无法在 macOS 上运行，本项目按原产品的功能与交互重新实现，并在此基础上
> 增加了语境义、历史合并、浮窗模式等能力。

## 功能

- **划词翻译**：鼠标侧键 / 自定义快捷键；拖选或双击自动翻译（可关闭）。
- **语境义**：读取选中文字所在句子，短语窗口推断语境含义（如 `bank on me to → 指望我`），
  最终结果一次性显示，不闪中间译文。
- **词典与音标**：英文词性/释义/例句与音标，法语维基音标；多语种词性与候选译词。
- **浮窗**：卡片 / 气泡（指向选区、透明度可调）/ 固定四角；可拖拽缩放、限高滚动、折叠。
- **历史记录**：同词条合并，累计次数、更新最近时间，新释义追加不覆盖。
- **单词本**：收藏、朗读、删除；支持导出 **CSV / Anki APKG / PDF**。
  - CSV：UTF-8 BOM + CRLF，字段含 `entry_id`、例句、原始语境、来源、掌握度、标签，
    并做公式注入防护；
  - APKG：可直接导入 Anki；
  - PDF：A4 排版词汇表。
- **多翻译源**（Windows 1.1.2）：Google（三个接口）/ Bing / MyMemory，首次启动自动测速、按最快线路优先，失败自动切换；设置中可手动固定翻译源。
- **系统集成**：macOS 菜单栏 + Dock；Windows 托盘 + 开机自启 + 全屏暂停 + `Ctrl+Alt+Q` 退出。

![翻译浮窗](docs/screenshot-popup-1.3.png)
![设置](docs/screenshot-settings-1.3.png)
![单词本与导出](docs/screenshot-wordbook-1.3.png)

## 下载

> **Windows 当前版本：1.1.2（修复版）**。1.1.0 存在启动即崩溃等缺陷，已从 Release 移除；1.1.2 修复 40+ 问题，并新增多翻译源自动测速选路（Google×3 / Bing / MyMemory）与中文句内英文单词的语境修复。详见 [Releases](https://github.com/wuton9/wordEasy/releases/latest)。

前往 [Releases](https://github.com/wuton9/wordEasy/releases/latest) 下载：

- `沃得易-macOS.dmg`：拖入 Applications，首次右键 → 打开，并在
  「系统设置 → 隐私与安全性 → 辅助功能」中授权；
- `沃得易-Windows-x64.zip`：解压后运行 `WordEasy.exe`，首次运行可选安装或便携运行。

## 目录

```
mac/      Swift 源码、多语言资源、构建脚本（build.sh）
windows/  C# WinForms 源码（dotnet publish 交叉编译）
docs/     截图
```

## 构建

**macOS**（需要 Xcode Command Line Tools）：

```bash
cd mac
./build.sh                  # 生成 dist/沃得易.app（arm64 + x86_64）
./scripts/make_dmg.sh       # 生成 dist/沃得易-macOS.dmg
```

**Windows**（可在 macOS/Linux 上交叉编译，需要 .NET 8 SDK）：

```bash
cd windows/WordEasy
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o dist
```

## 数据目录

- macOS：`~/Library/Application Support/WordEasy/`
  （`--portable` 时写入 app 同级的 `WordEasyData/`）
- Windows：`%APPDATA%\WordEasy\`（`--portable` 时写入 exe 同级 `WordEasyData\`）

包含 `config.json`、`history.json`、`wordbook.json`、`app.log`。

## 隐私

翻译、词典、音标均为在线接口（Google / Bing / MyMemory / dictionaryapi.dev / Wiktionary），
选中文字会发送到对应服务；单词本、历史、配置仅保存在本机。

## 许可证

MIT
