# 声路 · SoundRoute

一款轻量的 Windows 桌面声音输出切换工具：在外放扬声器、耳机及其他播放设备之间快速切换，并用全局快捷键、常用输出、场景预设和命令行减少重复操作。

> 声路切换的是 **Windows 系统默认播放设备**。它不会改变各软件内部单独选择的输出，也不会复制、混合或处理音频流。

![声路 v1.4.0 运行界面预览](preview.png)

*预览基于 v1.4.0 的实际运行界面；为保护隐私，截图中的设备名已替换为通用示例。*

## 功能亮点

- **外放 / 耳机一键切换**：两张角色卡片，点击即切换；支持自定义外放和耳机角色。
- **全局快捷键**：切换、循环常用输出、音量加减 2%、静音／取消静音；音量与静音操作带不抢焦点的屏幕提示条（OSD）。
- **常用输出**：最多收藏 8 台设备，每台可设直达快捷键，或按收藏顺序循环切换，不可用的设备自动跳过。
- **场景预设**：最多保存 8 个场景。一个快捷键即可应用目标输出、可选音量、静音策略和通信设备策略。
- **通信设备独立控制**：默认让通信默认设备跟随播放输出；也可以保持通信设备不变，或在场景中指定固定通信设备。例如游戏时外放，会议软件仍使用耳机。
- **原生体验**：自绘界面支持高 DPI 和多显示器缩放；提供清晰的键盘焦点与 Windows UI Automation 语义。
- **可靠的切换与恢复**：后台线程调用 Core Audio；响应设备变化并合并刷新；切换结束后回读确认，失败时提示并同步真实状态。
- **诊断与日志**：可查看进程资源、音频轮询/切换耗时和最近日志；日志按天保存。
- **命令行控制**：同一个可执行文件也可作为 CLI 客户端，通过当前用户的本地命名管道控制正在运行的实例。
- **可验证的自动更新**：正式发行版可检查 GitHub Releases，下载后核对大小、SHA-256、Authenticode 摘要及项目固定的签名证书指纹；安装前询问，旧版自动保留备份。本地开发构建不启用网络更新。
- **自动化与签名发布**：内置 12 项自动化测试、GitHub Actions CI、项目代码签名与发布脚本。默认不联网、无遥测、无需管理员权限、无第三方运行时或驱动依赖。

## 快速开始

1. 从本仓库的 **Releases** 下载 `SoundRoute.exe` 与随附的 `SHA256SUMS.txt`。**v1.3.0 没有内置更新器，请先退出旧版并手动安装一次 v1.4.1；**之后正式发行版的更新由应用内更新器处理。请核对 SHA-256 与数字签名，只运行可信来源的文件。
2. 运行 `SoundRoute.exe`。程序使用 Windows 自带的 .NET Framework 4.x，不需要另外安装 .NET SDK。应用内更新需要当前程序目录可写；从 v1.3.0 升级时请退出旧实例再运行新版。
3. 点击「外放扬声器」或「耳机」卡片切换输出；按 `Ctrl + Alt + S` 可在当前输出与另一角色之间切换。
4. 右键托盘图标可切换设备、打开收藏／场景或退出。窗口右上角有诊断、设置、最小化和关闭按钮；是否关闭到托盘可在设置中调整。

> 安装包／发行包仅用于方便使用。也可以克隆源码后按下方步骤自行构建。

## 默认全局快捷键

| 组合键 | 操作 |
| --- | --- |
| `Ctrl + Alt + S` | 在当前输出与另一角色之间切换 |
| `Ctrl + Alt + D` | 按顺序循环已收藏的常用输出 |
| `Ctrl + Alt + ↑` | 当前输出音量提高 2% |
| `Ctrl + Alt + ↓` | 当前输出音量降低 2% |
| `Ctrl + Alt + M` | 当前输出静音 / 取消静音 |

以上快捷键可由用户修改或清除。收藏设备与场景也可各自绑定直达快捷键；键位被其他程序占用时会提示。快捷键在声路处于后台时仍然有效。

## 音量与设备列表

- 拖动音量滑块调整当前默认输出音量；每个播放设备由 Windows 独立保存自己的音量。
- 「律动电平」显示当前输出真实峰值电平；静音或无声时回到基线。
- 播放设备列表默认优先显示常用物理设备并收起虚拟声卡；点击设备行切换，点击行末「外放」或「耳机」可手动指定角色。
- 「显示全部 N 台」可展开所有端点；列表放不下时可用鼠标滚轮浏览。
- 首次运行根据设备名称/类型自动猜测两个角色，手动指定后会记住设备 ID 或稳定 ID。

## 设置中心

点击主窗口右上角齿轮打开。更改即时生效并持久化；旧版本设置自动迁移。

1. **通用与通信**：登录后自启动、启动时仅显示托盘、关闭窗口时留在托盘、Windows 通知、详细诊断日志，以及切换播放设备时是否同步切换通信默认设备（默认开启）。
2. **全局快捷键**：查看、修改或清除五个全局键并显示注册状态。
3. **常用输出**：添加最多 8 台收藏、为其录入直达热键、调整循环顺序或移除。
4. **场景预设**：新建／编辑／删除场景，设置目标输出、可选音量、静音策略、通信设备策略和场景热键，并可立即运行测试。
5. **更新与关于**：显示当前版本、更新状态、检查／下载／重启安装按钮、更新说明，以及源码仓库和许可证入口。自动更新默认开启且每 24 小时最多检查一次，可关闭为仅手动检查。

场景中如果目标输出已断开，声路会提示并跳过，不会把失败显示为成功。

## 自动更新与代码签名

- **仅配置的发行版联网。** `build.ps1` 默认不注入更新源，所以本地构建在设置页明确显示「自动更新未启用」，不会向 GitHub 或其他服务发请求。正式 Release 由 `tools/release.ps1` 从 `VERSION`、仓库地址和实际签名证书指纹构建。
- **先验证，后询问。** 更新器只接受 `github.com` 的 HTTPS 清单与 GitHub 托管的安装包，拒绝不高于当前版本的包、格式异常的清单、大小或 SHA-256 不匹配的文件。可执行文件须通过 WinVerifyTrust 的 Authenticode 摘要检查，且叶证书 DER 的 SHA-256 与编译时固定指纹一致。项目证书为自签发时，仅额外豁免「本机根存储未信任该固定证书」这一链错误；其他任何链错误仍会拒绝。
- **不静默替换。** 检出更新后可以自动下载验证，但必须在界面确认「重启并安装」。已验证的更新助手等待旧进程退出，原子替换当前程序，旧版本保存为 `SoundRoute.exe.update-backup`，不修改音频设置、收藏、场景或热键。
- **当前发行使用项目专用自签名证书。** GitHub `release` Environment 保存加密的证书 secret；一次性 runner 不安装或信任该证书，只在签名后按给定 PFX 的固定指纹验证自签链。**这意味着 Windows 可能提示「未知发布者」，并不表示 Microsoft 或公共 CA 已验证发布者身份**；应用内更新的信任来自源码固定指纹，以及受保护环境中的私钥。若需要 Windows 默认显示受信任发布者，应改用受公共 CA／云签名服务保护的真实代码签名证书。

完整操作手册见 **[docs/RELEASING.md](docs/RELEASING.md)**：GitHub 环境与 secret、签名和轮换、撤回坏版本、安装重建与核查。不要把 PFX、密码或任何 Base64 私钥内容提交到仓库。

## 命令行控制

`SoundRoute.exe` 同时是 CLI 客户端。主程序运行时，下列命令由已运行实例执行，不会创建第二个界面进程：

```powershell
$sr = "$env:LOCALAPPDATA\Programs\SoundRoute\SoundRoute.exe"

& $sr help                         # 本地帮助（不要求主程序正在运行）
& $sr status                       # 当前输出、音量、角色、通信策略、已注册快捷键数
& $sr list                         # 全部播放设备
& $sr switch speaker               # 切换到已指定的外放角色
& $sr switch headphone             # 切换到已指定的耳机角色
& $sr switch "你的设备名称或 ID"     # 也可按当前设备的名称/ID 切换
& $sr favorite "收藏的设备名称"      # 切换到某台已收藏设备
& $sr scenes                       # 列出场景和当前可用性
& $sr scene "办公耳机"              # 应用场景：输出、音量、静音、通信策略
& $sr volume 65                    # 设置 0–100；也支持 +N、-N、up、down
& $sr mute toggle                  # on / off / toggle
& $sr policy keep                  # follow：通信随播放；keep：保留通信设备
& $sr status --json                # 上列实例命令均可追加 --json
```

- 控制命令加 `--json` 后只输出一个 JSON 对象：`{"ok":true|false,"code":0,"message":"…","data":…}`。成功退出码为 `0`，失败为非零。
- 切换类命令会等待后台切换和确认完成；超时或失败返回非零退出码。
- `status`、`switch`、`volume` 等控制的是**已经运行**的声路实例。主程序未运行时返回非零并提示先启动；`help` 可离线使用。
- CLI 只访问当前用户可见的本机播放设备，不监听网络端口，也不需要管理员权限。

## 数据、日志与隐私

| 内容 | 位置 |
| --- | --- |
| 程序文件 | `%LOCALAPPDATA%\Programs\SoundRoute\`（发行包解压目录可自定） |
| 用户配置 | `%APPDATA%\SoundRoute\settings.json`，可能同时保留 `settings.json.bak` |
| 运行日志 | `%LOCALAPPDATA%\SoundRoute\logs\soundroute-YYYYMMDD.log` |
| 待安装更新 | `%LOCALAPPDATA%\SoundRoute\updates\<version>\`，仅在已配置更新的正式版下载后出现 |

- 设置通过临时文件写入并原子替换；替换前保留备份，写入失败不会破坏旧配置。
- 日志默认记录启动、切换、音量、默认设备变化及错误；开启详细日志会增加计时与调试信息。日志保留约 14 天，并在下次启动时轮转较大的当天日志。
- 日志和配置可能包含本机设备名称、路径等信息。**提 issue 或截图前请先脱敏**，不要上传真实配置、完整日志或含个人设备名的截图。
- 项目不需要账号，不含统计、广告或遥测；只有使用正式配置的发行版更新器时才会访问 GitHub Releases。可在设置中关闭自动检查，改用浏览器手动下载。

## 从源码构建

环境：Windows 10/11 x64、PowerShell、.NET Framework 4.x（包含系统自带的 C# 编译器 `csc.exe` 和 WPF UIAutomation 程序集）。无需 Visual Studio、NuGet 或联网。

```powershell
# 在仓库根目录
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

构建结果位于 `dist\`（版本取自 `VERSION`）：

- `SoundRoute.exe`：主程序和 CLI；
- `SoundRoute.exe.config`：UIAutomation 客户端程序集绑定配置，需要与可执行文件一起分发。

`build.ps1` 使用 `/optimize+` 编译全部源码并通过 `/win32manifest`、`/resource` 嵌入清单和图标；它生成 `obj\BuildInfo.g.cs` 注入版本与更新配置。默认本地构建不联网。构建输出已被 `.gitignore` 排除，不提交到源码版本库。

## 自动化测试、CI 与签名发布

```powershell
# 运行自动化测试（仅使用临时目录，不改真实声卡和用户配置）
powershell -NoProfile -ExecutionPolicy Bypass -File tests\run-tests.ps1

# 用发布证书（或隔离测试证书）在本机验证“测试 → 构建 → 签名 → 清单”全流程
powershell -NoProfile -ExecutionPolicy Bypass -File tools\release.ps1 `
  -Tag v1.4.1 -Repository 1990wang1990/-SoundRoute `
  -PfxPath D:\secure\test.pfx -PfxPassword '<local-test-password>' `
  -OutputDir D:\temp\soundroute-release
```

- **测试**：`tests/` 覆盖版本解析、GitHub HTTPS 来源限制、清单字段和大小约束、SHA-256 固定时间比较、更新检查、下载与暂存、原子替换/备份、证书固定及调用系统 WinVerifyTrust 的签名校验。测试不依赖网络。
- **CI**：`.github/workflows/ci.yml` 在 Windows runner 上运行测试，并用 `--json --version` 校验构建产物；详情见 [docs/RELEASING.md §4](docs/RELEASING.md#4-工作流做什么)。
- **正式签名发布**：`tools/release.ps1` 运行测试、构建、签名，生成 `update.json`、`SHA256SUMS.txt`、发行说明和来源记录。`.github/workflows/release.yml` 由 `v*.*.*` 标签或手动指定已有标签触发，使用 `release` Environment 与两项签名 secret，验证全部产物后才创建／更新 GitHub Release。
- **首个正式 Release**：`v1.4.1` 由 GitHub Actions 从带标签源码构建，使用项目专用自签名证书与时间戳。资产内置同一证书 SHA-256 指纹与更新源，不适用于 Windows 默认受信任发布者身份；Windows 可能提示未知发布者。旧 `v1.4.0` 标签仅保留为开发历史，未发布签名资产。

## 项目结构

```text
soundroute/
├─ assets/                         应用图标资源
├─ src/
│  ├─ Audio.cs                     Core Audio 定义、设备分类、策略接口
│  ├─ AudioRuntime.cs              端点缓存、通知、后台切换、确认与回滚
│  ├─ Settings.cs                  设置模型、迁移、原子持久化
│  ├─ Theme.cs / Diagnostics.cs    颜色字体主题、绘制辅助、日志和遥测
│  ├─ MainForm*.cs                 主窗口自绘、缓存、特性、热键、无障碍、UIA
│  ├─ SettingsCenterForm.cs        五页设置中心
│  ├─ HotkeyCaptureDialog.cs       全局热键录入对话框
│  ├─ VolumeOsd.cs                 音量／静音屏幕提示条
│  ├─ AutomationServer.cs          CLI 参数、命名管道服务与客户端
│  ├─ Updates.cs                   更新协议、清单与下载校验、签名固定
│  ├─ UpdateInstaller.cs           更新助手、原子替换、备份与重启
│  ├─ MainForm.Updates.cs          更新状态机、定时检查与确认安装
│  ├─ SettingsCenterForm.Updates.cs 更新与关于页
│  ├─ Program.cs                   单实例、CLI 入口、版本信息
│  └─ app.config / app.manifest    UIAutomation 开关与 PerMonitorV2 声明
├─ tests/                          自动化测试源码与运行脚本
├─ tools/
│  ├─ sign-windows.ps1             Authenticode 签名、时间戳、回读验证
│  └─ release.ps1                  测试、构建、签名、更新清单与发行记录
├─ .github/workflows/
│  ├─ ci.yml                       构建与自动化测试
│  └─ release.yml                  受保护环境中的签名与 GitHub Release
├─ docs/RELEASING.md               GitHub 配置、签名轮换、撤回与发布手册
├─ VERSION                         唯一源码版本号
├─ build.ps1                       一键构建（.NET Framework csc）
├─ preview.png                     脱敏后的真实运行界面截图
├─ CHANGELOG.md                    版本变更记录
├─ CONTRIBUTING.md                 参与开发与发布流程
└─ LICENSE                         MIT 许可证
```

## 兼容性与已知边界

- 面向 Windows 10/11 x64。不同 Windows 版本、音频驱动或蓝牙栈的具体表现可能有差异。
- 默认播放设备切换依赖 Windows Core Audio 的策略接口；Windows 更新后若行为变化，请提交带版本和复现步骤的 issue。请附脱敏日志。
- 仅控制系统默认播放设备及其音量，不提供实时音频路由、混音、变声、降噪、蓝牙配对或虚拟声卡驱动。
- 部分游戏、会议软件或播放器会锁定自己的音频输出；切换系统默认后仍需在这些软件内选择「系统默认」。
- 蓝牙设备重连或物理热插拔由 Windows 和驱动决定。声路会响应端点变化并刷新，但不会代替系统完成蓝牙配对。
- 本仓库提供的本地或自建产物不会自动成为签名发行版；请使用正式 Release 工作流签名的资产。v1.3.0 无内置更新器，首次升级至 v1.4.1 需手动安装。项目自签证书不等同于公共 CA 背书，Windows 可能显示未知发布者；更新只替换程序，不适用于由 MSI/MSIX 或其他包管理器托管的安装。

## 参与贡献

欢迎提交问题、兼容性反馈和改进。请先阅读 [CONTRIBUTING.md](CONTRIBUTING.md)，并确保示例、日志、截图和提交中不包含个人设备名或其他隐私信息。

查看 [CHANGELOG.md](CHANGELOG.md) 了解各版本的变化。

## 许可证

本项目采用 [MIT License](LICENSE)。你可以使用、修改、分发和再发布，包括商业用途；请保留版权和许可声明。项目按“现状”提供，不附带任何明示或默示担保。
