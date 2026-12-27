# 声路发布、签名与自动更新

本文面向维护者，说明如何用仓库内的脚本和 GitHub Actions 生成、签名、发布并撤回一个 Windows 版本。**私钥、PFX 密码、包含真实设备名的日志和截图都不应提交到仓库。**

## 1. 发布物与信任链

一次正式发行由以下文件组成：

| 文件 | 用途 |
| --- | --- |
| `SoundRoute.exe` | 已签名的程序与命令行客户端，也是更新器下载的唯一可执行文件 |
| `update.json` | 应用内更新器读取的清单：版本、标签、下载地址、大小、SHA-256、发布时间、更新说明 |
| `SHA256SUMS.txt` | 供人工核对的 `SoundRoute.exe` 与 `update.json` 的 SHA-256 |
| `release-notes.md` | 本次 `CHANGELOG.md` 对应版本的说明 |
| `release-info.json` | 构建来源、证书指纹、原始文件哈希等发布记录 |

`release.ps1` 不会生成或保存私钥。它读取维护者提供的 PFX，对编译产物签名，并在检查结束后把发布元数据写到输出目录。

自动更新信任三条独立约束：

1. **来源固定**：更新清单必须是 `https://github.com/<owner>/<repo>/...`；二进制只能来自 `github.com` 或 `*.githubusercontent.com` 的 HTTPS 地址，禁止嵌入凭据或非默认端口。
2. **内容固定**：清单版本必须高于当前版本；可执行文件必须位于不可变的 Release 标签资产路径，文件大小与清单 SHA-256 必须一致。清单只接受 schema 1，大小和字段长度有上限。
3. **签发者固定**：下载到 `.tmp` 的文件先用 WinVerifyTrust 验证 Authenticode；只有**叶证书原始 DER 的 SHA-256** 与编译进程序的指纹一致，且签名链有效时才通过。当前项目使用项目自签名证书：仅在指纹一致且证书为自签发、WinVerifyTrust 唯一错误为 `CERT_E_UNTRUSTEDROOT (0x800B0109)` 时，把该固定证书视为项目信任锚。摘要错误、有效期/时间戳失败、吊销、显式不信任、EKU 不符或其他链错误都仍然拒绝。

固定证书指纹的目的，是让 GitHub 账户或 Release 被冒用时仍不足以让已安装的客户端接受另一张证书签出的程序。它**不能**替代私钥保护：能同时控制仓库发布和私钥的人仍能发行客户端接受的新版本。项目自签证书在用户机器上可能显示「未知发布者」，不等同于公共 CA 对发布者身份的背书。

## 2. 一次性配置 GitHub

### 2.1 推送源码

在 GitHub 创建空的私有或公开仓库，然后把本地 `main` 和标签推送到你自己的远端：

```powershell
git -C soundroute remote add origin https://github.com/<owner>/<repo>.git
git -C soundroute push -u origin main
git -C soundroute push origin --tags
```

仓库的 **Settings → Actions → General** 应允许使用 Actions。建议为 `main` 设置分支保护，要求 CI 通过并禁止直接强推标签；正式发布标签只由维护者创建。

`.github/workflows/release.yml` 使用的官方 Action 为 GitHub 的 `actions/checkout@v4`、`actions/upload-artifact@v4`，发布使用 runner 预装的 `gh`。如需组织级最少权限，可在仓库设置中把 Actions 默认令牌设为只读；Release 工作流已自行声明 `contents: write`。

### 2.2 准备正式代码签名证书

可选两种模式：

- **公共 CA／企业受信任证书（推荐用于面向公众的正式发行）**：由受信任 CA 签发并具备代码签名 EKU，最好存放在受访问控制的 HSM/云签名服务中，PFX 仅作为加密 secret 的输入。用户可看到受信任发布者，但尚无此类证书时不影响应用内固定指纹机制。
- **项目专用自签证书（当前已配置）**：`CN=SoundRoute Open Source Project`，RSA-3072/SHA-256，仅代码签名 EKU，有效期至 `2029-12-26T23:46:18Z`；DER 的 SHA-256 固定指纹为 `a826848c5ae137e9fbf28372c00488a1e0d247369e480f35cde9073372c4e2c9`。它可作为应用内固定的项目信任锚，但 Windows 默认不会把它列为受信任发布者。公钥证书本身不是秘密；**带私钥的 PFX 与密码绝不得进入仓库、Release、截图或聊天记录**。

维护者在受限的 Windows 账户下生成项目证书后，将加密的 PFX 与随机高熵密码分别保存到 `%LOCALAPPDATA%\SoundRoute-Signing`：PFX 由密码保护，密码另以当前用户的 DPAPI 加密；目录禁用继承并仅授予当前用户与 SYSTEM。该备份是本机灾难恢复材料，不是发行资产。GitHub 侧只保存加密的 Actions secrets。若需面向普通用户默认显示受信任发布者，应由维护者购买公共 CA 证书，沿用相同的 secret 名称和发布流程；客户端固定指纹会随证书变化，需按 §7.1 规划一次手动安装的桥接版本。

### 2.3 配置受保护的 `release` Environment

在仓库 **Settings → Environments** 新建名为 `release` 的环境。建议设置：

- 至少一名维护者审批，只有受信任的分支和 `v*.*.*` 标签可部署；
- 禁止未审批的分支访问环境 secret；
- 如可用，限制允许的部署标签或工作流文件。

在 `release` 环境中添加两项 **Actions secrets**：

| 名称 | 内容 |
| --- | --- |
| `WINDOWS_SIGNING_PFX_BASE64` | PFX 文件的 Base64（单行，不含换行） |
| `WINDOWS_SIGNING_PFX_PASSWORD` | 导出 PFX 时设置的密码 |

可选地添加环境变量 `SOUNDROUTE_TIMESTAMP_URL`，值是 CA 支持的 RFC 3161 HTTP(S) 时间戳地址。未设置时使用 `http://timestamp.digicert.com`；如果该服务不可达，正式发布应失败而不是发布未加时间戳的包。

上传 secret 可在 GitHub 网页手工录入。若用 `gh`，不要让命令历史保存密码；Base64 可通过标准输入传递，例如：

```powershell
$encoded = [Convert]::ToBase64String([IO.File]::ReadAllBytes('D:\secure\soundroute-codesign.pfx'))
$encoded | gh secret set WINDOWS_SIGNING_PFX_BASE64 --repo <owner>/<repo> --env release
```

随后按提示把密码单独写入 `WINDOWS_SIGNING_PFX_PASSWORD`。不要把真实 PFX、密码、Base64 文本或命令输出贴到 issue、截图或提交里。`.gitignore` 对常见证书/私钥扩展名的屏蔽只是防止误提交的辅助手段，不能替代人工审查。

## 3. 准备一个版本

1. 把 `VERSION` 改为三段语义版本，例如 `1.4.1`。`build.ps1` 会校验范围（每段不超过 65534）并生成程序集/界面版本；不要再手工改多个源码里的版本常量。
2. 在 `CHANGELOG.md` 顶部添加 `## [1.4.1] - YYYY-MM-DD` 段落。`release.ps1` 会抽取该段作为 GitHub Release 说明和 `update.json` 的 `notes`；找不到章节会中止发布。
3. 确认更新日志明确说明升级影响、已知边界和人工回退方式。
4. 本地构建、测试并检查差异：

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File soundroute\tests\run-tests.ps1
   powershell -NoProfile -ExecutionPolicy Bypass -File soundroute\build.ps1
   git -C soundroute diff --check
   git -C soundroute status --short
   ```

   本地默认构建不注入更新源，因此设置中会自动更新禁用，也不会访问网络。这是预期行为，不是签名发行版的缺陷。
5. 提交版本号、代码、测试和文档，创建并推送标签：

   ```powershell
   git -C soundroute add VERSION CHANGELOG.md src tests tools .github docs README.md ...
   git -C soundroute commit -m "release: v1.4.1"
   git -C soundroute tag -a v1.4.1 -m "SoundRoute v1.4.1"
   git -C soundroute push origin main v1.4.1
   ```

`release.yml` 只接受 `vMAJOR.MINOR.PATCH` 且与 `VERSION` 完全对应的标签。也可以在 Actions 页面手动运行 Release 工作流并提供已存在的标签；工作流会显式检出该标签，而不是当前默认分支。

## 4. 工作流做什么

### 4.1 CI（`.github/workflows/ci.yml`）

- 在 `windows-latest` 上检出代码；
- 检查空白/冲突标记、`VERSION` 格式及 `dist/` 未意外提交；
- 运行 `tests/` 中的自动化测试（当前 12 项）；
- 以 `--json --version` 验证构建产物版本与 `VERSION` 一致。

CI 只读仓库内容，不需要签名 secret。测试源码位于 `tests/SoundRoute.Tests.cs`，由 `tests/run-tests.ps1` 用系统 .NET Framework 的 csc 编译并执行；它们不访问真实 GitHub 或内置测试传输，不修改真实声卡。

### 4.2 Release（`.github/workflows/release.yml`）

1. 校验标签、`VERSION` 和 PFX secret 是否存在；把 Base64 解码到 runner 临时目录。
2. 为来源记录从 PFX 导出公钥证书文件，不把公钥或私钥证书导入任何 Windows 信任存储；这样也不会在 runner 上触发根证书确认对话框而阻塞发布。
3. 调用 `tools/release.ps1`：
   - 重新运行自动化测试；
   - 从当前源码编译，注入 `https://github.com/<owner>/<repo>/releases/latest/download/update.json`、项目 Releases 页地址和**实际 PFX 叶证书的 SHA-256 指纹**；
   - 用 `tools/sign-windows.ps1` 对成品做 SHA-256 Authenticode 签名并加 RFC 3161 时间戳；
   - 回读并核对 Authenticode 签名、固定指纹、时间戳、文件大小与 SHA-256。受系统信任的证书须为 `Valid`；项目自签模式只接受叶证书与给定 PFX 一致、自签发且证书链唯一错误为 `UntrustedRoot` 的结果，与更新器执行相同的固定指纹边界；
   - 生成更新清单、校验和、发行说明与来源记录。
4. 检查五个产物都存在后上传为工作流 artifact（保留 14 天）。
5. 若该标签还没有 Release，则创建 Release；已有草稿或 Release 时上传并覆盖同名资产。`update.json` 与签名的 `SoundRoute.exe` 在同一条发布任务中更新。
6. 无论成功失败都尝试删除 runner 临时 PFX、导出的公钥证书文件和临时指纹记录；托管 runner 本身也是一次性的。整个过程不写入系统证书存储。私钥应使用环境审批和 GitHub 的加密 secret，不应放在自托管 runner 的持久磁盘上。

## 5. 本地验证签名流程

当前项目的签名证书本身就是自签发并以固定指纹作为应用内信任锚，因此可在维护者的隔离测试机上用同一受限备份验证发布脚本。`sign-windows.ps1` 的默认 `Set-AuthenticodeSignature` 路径和脚本自身的固定指纹回读都不要求 Windows 预先信任项目证书：仅当叶证书的 DER SHA-256 与给定 PFX 一致、证书自签发且证书链唯一错误为 `UntrustedRoot` 时，才接受该自签链；其他状态、链错误或指纹不符都会中止。发布流程不调用 `Import-Certificate`，不修改当前用户或本机的根存储。

以下示例也可改为生成完全独立的临时测试证书，避免把项目正式私钥用于日常实验：

```powershell
$dir = Join-Path $env:TEMP 'soundroute-signing-test'
$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=SoundRoute Local Test' `
  -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -CertStoreLocation Cert:\CurrentUser\My `
  -KeyExportPolicy Exportable -NotAfter (Get-Date).AddDays(2)
$pwd = ConvertTo-SecureString '<local-test-password>' -AsPlainText -Force
Export-PfxCertificate -Cert $cert -FilePath "$dir\test.pfx" -Password $pwd
$pin = -join ([Security.Cryptography.SHA256]::Create().ComputeHash($cert.RawData) | ForEach-Object { $_.ToString('x2') })
powershell -NoProfile -ExecutionPolicy Bypass -File soundroute\tools\release.ps1 `
  -Tag v1.4.1 -Repository 1990wang1990/-SoundRoute `
  -PfxPath "$dir\test.pfx" -PfxPassword '<local-test-password>' `
  -OutputDir "$dir\release"
```

项目自签模式下，`release.ps1` 会用给定 PFX 的 DER SHA-256 固定指纹并签名；若测试用的是独立临时证书，其产物不会被正式客户端接受。测试结束应删除临时 PFX/私钥文件；不需要也不会写入 Windows 信任存储。正式资产由 GitHub `release` 环境和带标签源码的唯一工作流生成，不应把本机试验产物手工上传为正式 Release。

可选的脚本参数：

- `-TimestampUrl <url>`：指定 CA 的 RFC 3161 时间戳地址；
- `-AllowNoTimestamp`：只用于无法联网的离线验证；正式 Release 工作流**不**使用它；
- `-UseSignTool`：显式使用已安装的 SDK `signtool.exe`；默认使用 Windows PowerShell `Set-AuthenticodeSignature`，不依赖可选 SDK；
- `-SkipTests`：仅本地诊断构建使用，正式流程不跳过；
- `-OutputDir <path>`：写到独立目录，避免覆盖本地 `dist`。

不要用 `-AllowNoTimestamp` 或 `-SkipTests` 绕过正式发布失败；工作流当前固定执行完整测试和时间戳检查。

## 6. 用户的更新体验

1. 已配置更新源的正式构建在设置中显示；默认开启「自动检查并下载经过签名的更新（安装前会询问）」。应用启动后约每 24 小时最多检查一次，也可在「设置中心 → 更新与关于」手动检查。本地开发构建显示禁用且完全不联网。
2. 发现更高版本后，开启自动更新的用户会自动下载到 `%LOCALAPPDATA%\SoundRoute\updates\<version>\SoundRoute.exe.tmp`，通过大小、哈希、签名与指纹核对后转为待安装；关闭自动更新的用户手动点击「下载并验证」。
3. **即使下载并验证成功也不会静默安装。** 用户点击「重启并安装」并在确认框选择「是」后，程序才启动已验证的更新助手并退出。
4. 更新助手等待旧进程退出，复制到同目录临时文件并以原子替换方式替换 `SoundRoute.exe`，旧版本保留为 `SoundRoute.exe.update-backup`，然后重启。它不修改设置文件、音频设备或用户收藏。
5. 若安装目录不可写、被安全软件拦截或替换失败，原程序应保持不变，失败会显示在界面/日志中。可手动恢复：退出声路，把 `SoundRoute.exe.update-backup` 复制回 `SoundRoute.exe`。

更新器不会降级、不会从任意 URL 拉取清单、不会接受未签名或由另一张证书签发的程序；更新失败也不影响音频切换和已保存设置。

### 6.1 已知限制

- **v1.3.0 无更新器。** 已有 v1.3.0、v1.4.0 本地开发版用户必须先退出旧版并手动下载运行正式签名的 v1.4.1 一次；后续版本才走应用内自动更新。
- 更新只替换单个可执行文件。它不适用于由企业 MSI/MSIX、应用商店或第三方包管理器管理的安装；这些渠道应由各自机制分发。
- WinVerifyTrust 检查在本机使用缓存/不主动做在线吊销查询，以避免启动或更新时因网络不可达而卡住；因此仓库撤销 Release 与证书私钥保护非常重要。证书到期后的合法旧签名依赖受信任时间戳；更新还必须匹配固定指纹。
- 更新仅在应用运行时检查。若用户关闭「自动检查…」则只手动检查；从不自动强制安装。
- **Windows 默认仍不信任项目自签证书。** Windows 的 Authenticode/智能屏幕界面可能显示未知发布者或提示；应用内更新器只固定该证书的 DER SHA-256，并把「自签发且仅缺少本机根信任」作为有限豁免。要消除操作系统层面的未知发布者提示，应由维护者改用公共 CA 或云签名证书，并按 §7.1 轮换固定指纹。
- 当前发行环境为 GitHub Actions 的 `release`，证书材料只存于维护者受限本地备份与 GitHub 加密 secret；公开源码仓库本身不包含私钥。

## 7. 证书续期、轮换、回滚与密钥泄露

### 7.1 同证书续期

如果新证书的叶证书 DER 不同，它的 SHA-256 指纹也会改变；**仅续期证书不等于可以无痛替换固定指纹**。需要保持旧签名私钥可用，并规划两阶段切换：

1. 先发布一个仍由**旧指纹对应的证书**签名的桥接版本，在该版本中把受信任指纹更新为下一张证书。
2. 后续版本才由新证书签名；旧版本用户需要装到桥接版本或被引导手动升级一次。

本仓库当前每个客户端只固定一个叶证书指纹，不内置多指纹集合；正式启用轮换前需要扩展并测试该能力。

### 7.2 撤回一个已发布版本

- 在 GitHub 尽快把坏版本 Release 标为草稿或删除，并停止使用 `--latest` 指向它；避免把标签移动成别的可执行文件，已经下载的本地包不会自动更新。
- 发布一个**更高的补丁版本**（例如 1.4.2）并更新 `CHANGELOG.md`；客户端只接受更高 SemVer，不会自动降级。
- 如果应用已经下载但尚未启用新版本，删除 `%LOCALAPPDATA%\SoundRoute\updates\<version>\` 中未安装的包并重新检查。
- 已安装且无法启动时，用保留的 `SoundRoute.exe.update-backup` 或上一版正式签名的安装包手动恢复，并保留日志。

### 7.3 私钥疑似泄露或证书被吊销

1. 立即禁用/删除 GitHub 的 `release` secret 并限制仓库写入；删除可疑 Release 和标签，停止自动发布。公共 CA 或企业证书还应立即向签发机构申请吊销；自签证书没有公共吊销入口，因此及时停用 secret 与限制仓库权限尤其重要。
2. 发布安全公告说明受影响版本与人工修复步骤。由于客户端不做在线吊销查询且固定了旧证书指纹，仅靠吊销/删除 Release 无法让客户端主动拒绝旧密钥签出的更高版本；需要用户手动安装新签名的修复版本。
3. 用新密钥签出修复版本，并将它作为新的信任根通过可信渠道分发。旧版本不能被自动覆盖为不同指纹的新包；要由用户确认并手动安装，之后的新更新才受新指纹保护。

## 8. 发布前检查表

- [ ] 版本号、`CHANGELOG.md`、标签一致；发布说明只描述已经完成并验证的改动。
- [ ] `tests/run-tests.ps1` 全部通过；`git diff --check` 无输出。
- [ ] 仓库没有 PFX、密码、Base64 密钥、真实设备名截图或本地日志；`preview.png` 是脱敏示例。
- [ ] `release` Environment 的部署权限受控；只添加两项所需 secret；将签名的证书含代码签名 EKU，公钥或自签模式与固定指纹预期一致。
- [ ] 在测试 tag 或私有 fork 上先跑完整 Release 工作流，核对产物的 Authenticode 状态、时间戳、pin、大小和 SHA-256。
- [ ] 用正式发行版做一次人工更新演练：确认提示、下载进度、校验成功、拒绝安装保持版本不变、确认后替换与备份、设置未丢失。
- [ ] 发布后检查 `releases/latest/download/update.json` 可访问，并与 `SHA256SUMS.txt` 的哈希一致。

如果 CI 或 Release 失败，不要手工上传一个未经脚本核验的可执行文件来「修好」发布页。
