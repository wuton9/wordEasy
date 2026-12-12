# Windows 1.1.2 修复说明（对应 macOS 1.3.0）

Windows 1.1.0 是跨平台交叉编译产物，未在 Windows 实机回归：**启动即崩溃**（`PopupForm.OnLayout` 空引用），
另有浮窗尺寸/折叠/定位、无选区取词、词典音标、导出等 40+ 缺陷。1.1.2 由修复后的源码重新构建。

## 1.1.2 主要修复

- 修复启动崩溃：`MinimumSize` 在构造函数中过早触发 `OnLayout`（空引用）
- 多翻译源：Google（clients5 / translate.googleapis.com / translate.google.com）、Bing（网页接口，无需 Key）、MyMemory；
  「自动」模式首次启动后台测速、按实测延迟最快优先，失败自动切换；失败源 45 秒冷却；设置中可固定翻译源
- 混合语言语境：中文句内英文单词不再被中英混合「短语窗口」覆盖译文；语境句与目标语言相同时不再重复翻译、去重显示
- 浮窗：宽度恢复 430px、折叠 168×44、气泡高度稳定、按选区锚点定位、底部不出屏、加载态限高
- 取词：无选区不再误用剪贴板旧内容；取词后恢复用户剪贴板
- 词典/音标：没有语境句时单词仍显示音标与释义；法语维基词典 UA 修复
- 翻译：MyMemory 自动识别（autodetect）与 500 字符上限；全部失败显示中文友好提示
- 朗读：按语种选择系统语音
- 导出：修复 APKG 必然失败（SQLite 连接池）与 APKG 结构错误（models 缺少模型键）；PDF 动态分页不裁剪
- 安装：中文名快捷方式（ANSI 代码页环境）改用 Unicode IShellLink；修复安装后启动竞态、重装崩溃、便携版误删已装版自启项
- 健壮性：全局异常日志、配置/历史/单词本校验与原子写入、日志轮转、窗口重开崩溃等

## 构建

```bash
cd windows/WordEasy
dotnet publish -c Release -r win-x64 --self-contained true   -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o dist
```

完整修复清单与验证结果见 Release 附件内的 `验证报告.md`。
