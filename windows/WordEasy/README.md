# Windows 版（C# / WinForms）· 1.1.2 修复版

与 macOS 版功能对齐的 Windows 重写实现，编译为自包含单文件 exe。

> **1.1.2 修复版说明**：1.1.0 因 `PopupForm` 构造顺序问题在真实 Windows 上启动即崩溃（NullReferenceException），且另有多处功能缺陷。本版本由反编译源码重建并修复（启动崩溃、浮窗尺寸/折叠/定位、无选区取词、词典音标、APKG/PDF 导出、中文快捷方式安装等 40 余项），并恢复多翻译源与自动测速选路（Google×3 / Bing / MyMemory，不再因单一源限流而报"请求频繁/额度用尽"），修复中文句中英文单词的语境重复/误译问题；通过 51 项自动化回归测试（49 通过、2 项环境性跳过）、4 项真实网络用例与导出文件独立校验（35/35）。详见包内 `验证报告.md`。详见包内 `验证报告.md`。

## 构建

需要 .NET 8 SDK（可在 macOS / Linux 上交叉编译）：

```bash
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -o dist
```

产物：`dist/WordEasy.exe`（约 64 MB，自包含 .NET 运行时）。

> 注：1.1.2 的修复源码见发行包 `源码\`，可直接 `dotnet publish` 重建。

## 结构

| 文件 | 说明 |
| --- | --- |
| `Program.cs` | 入口、单实例、首次安装引导 |
| `AppContext.cs` | 托盘、鼠标钩子、热键、取词编排、窗口管理 |
| `Native.cs` | Win32 互操作（鼠标钩子、SendInput、剪贴板、SAPI） |
| `ContextUIA.cs` | UI Automation 读取选区与所在段落 |
| `Translation.cs` | Google / MyMemory 翻译、词典、短语语境义 |
| `PopupForm.cs` | 浮窗：卡片/气泡/固定、缩放、折叠、滚动、语言切换 |
| `SettingsForm.cs` / `HistoryForm.cs` / `WordbookForm.cs` | 设置/历史/单词本 |
| `Installer.cs` | 安装/卸载：复制自身、快捷方式、自启项 |
| `Exporter.cs` | 单词本导出：CSV / APKG（Microsoft.Data.Sqlite）/ PDF |

## 说明

- 已实现：全屏暂停、英/法音标、翻译源测速、卸载器与便携模式、Ctrl+Alt+Q 退出、单词本 CSV/APKG/PDF 导出。
- 该产物为跨平台交叉编译结果，未在 Windows 实机完整回归；
  如遇到问题请提供 `%APPDATA%\WordEasy\app.log`。
