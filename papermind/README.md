# PaperMind 4.2.1 · Windows x64

## 从 4.2.0 升级

两种 4.2.0 的程序和更新地址不同。4.2.1 是过渡版，只提供完整更新。程序安装后，默认从 SpiderboyZH/Tools 的正式 GitHub Releases 检查新版。已经选过本地清单的用户可在「软件更新」里选择「恢复 GitHub」。关闭了自动更新的用户需要手动点「检查更新」。

4.1.3 及更早的版本需要先手动运行一次安装程序。请先保存工作并退出旧版。程序文件与当前 Windows 用户的文献库分开保存。应用不会自动重启，下载完成后需点击「重启并更新」。使用临时会话时，请先保存不能跨重启保留的内容。

## 标签与发行

- 仅向 main 推送代码不会启动 PaperMind 发行流程，也不会自动创建标签。
- 在 SpiderboyZH/Tools 新推送稳定版标签（例如 v4.2.1）会触发仓库根目录下的 PaperMind Windows release 工作流。版本来自标签，构建只改临时副本。标签必须指向包含工作流、脚本和完整源码的提交。
- 首次发行 v4.2.1 在 Tools 生成完整过渡包。发布任务只使用本仓库的 GitHub 令牌，先创建草稿，逐个校验上传附件的文件名、大小和 SHA-256，再发布正式版。失败时先检查是否留下草稿。
- 正式发布后，需将 Tools **实际发布**的以下三个附件原样镜像到旧发布仓库 PaperMind-Releases 的同名正式版，文件名和字节均保持一致。不能分别编译，也不要混用本地试包与线上重建包。该镜像步骤不在工作流内。保留旧仓库及该过渡版，方便尚未升级的客户端使用。

| 4.2.1 附件 | 用途 |
| --- | --- |
| PaperMind-4.2.1-Setup.exe | 安装程序 |
| PaperMind.Desktop-4.2.1-full.nupkg | 完整更新包 |
| releases.win.json | 只引用本次完整包的清单 |

从 v4.2.2 起仅在 Tools 发布。工作流查找上一个正式版，验证已发布的完整包，再生成增量。构建会实际应用增量并逐项对照完整包。缺少可用基线时停止。不能用任一 4.2.0 生成 4.2.1 增量。

## 本地验证

在仓库根目录使用 PowerShell 7.4 或更新版本、.NET Framework 4.8 编译器、.NET 8 或 10 运行时及已核验的 vpk 1.2.161 NuGet 包。每次使用新的工作目录。以下命令不联网、不发布，不创建 Git 标签。

```powershell
$work = Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
$tool = 'D:\vpk.1.2.161.nupkg'
.\.github\papermind\Build.ps1 -Tag v4.2.1 -VpkPackage $tool -WorkingDirectory "$work\bridge"
.\.github\papermind\Build.ps1 -Tag v4.2.2 -VpkPackage $tool -WorkingDirectory "$work\next" -PreviousDirectory "$work\bridge\dist"
```

以上第二条构建命令只用于离线测试。正式增量必须以上一版线上完整包为准。发行产物在各自工作目录的 dist 子目录。程序提供源码导出，发布前请审查源码、样例、内嵌资源和第三方许可。完整性哈希无法证明发布者身份，当前未配置 Windows 代码签名。