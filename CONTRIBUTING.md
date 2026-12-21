# 一起开发查理的甜品工坊

**首次参与开发**　先用自己的 GitHub 账号 [Fork 工程](https://github.com/2023011182/CharliesCabin/fork)。改动推送到自己的分支，再向 `2023011182/CharliesCabin` 的 `main` 提交 Pull Request（PR）。

## 1. 将自己的 Fork 克隆到电脑

在自己仓库的 **Code → HTTPS** 复制地址。在希望保存工程的目录打开 PowerShell。把下面的 `YOUR_USERNAME` 换成自己的 GitHub 用户名，示例分支名也可按任务修改。

```powershell
git clone https://github.com/YOUR_USERNAME/CharliesCabin.git
cd CharliesCabin
git remote add upstream https://github.com/2023011182/CharliesCabin.git
git switch -c fix/cake-pickup
```

运行 `git remote -v` 可检查地址。日常开发往自己的 `origin` 推送，原仓库 `upstream` 用于同步最新版本。如果用的是 GitHub Desktop，也可以克隆自己的 Fork，再用 **New Branch** 建分支。

如果已在微信收到的 ZIP 里修改过文件，先保留那份工程。完成克隆后，关闭 Unity，把改过的脚本、资源和配套的 `.meta` 复制进新分支，再检查差异。不要在旧 ZIP 上直接覆盖新代码。

## 2. 打开工坊

1. Unity Hub 添加 **CharliesCabin** 根目录，选择 **Unity 2021.3.45f2**。首次导入需要访问 Unity 包注册表或具备本机缓存。`Packages/xr-hands-1.4.3.tgz` 是工程用到的本地依赖。
2. 确认 Build Settings 为 **Windows / x86_64**。选择 **Tools → Charlie's Cabin → Open Workshop** 打开主场景，按 Play。房间、家具、工位和材料会在运行时生成。
3. 键鼠调试时在 Game 视图内点右键，按 H 看操作。真机调试时先用 Quest Link 进入电脑界面，再点击 Play。更多细节见 [运行说明](README.md)。

## 3. 从哪里改起

主要脚本位于 [Assets/Scripts/CharliesCabin](Assets/Scripts/CharliesCabin)。

| 任务 | 可以先看的文件 |
| --- | --- |
| 头显检测、手柄输入、键鼠操作 | `CabinPlayer.cs` |
| 虚拟手、边界、平滑移动和转向 | `CabinHand.cs`、`CabinPlayArea.cs`、`CabinContinuousMove.cs`、`CabinContinuousTurn.cs` |
| 抓取、投掷、安装、挑战进度 | `CabinGame.cs` |
| 材料形变和网格 | `CabinMaterial.cs`、`CabinMesh.cs` |
| 工位、中文操作提示和音效 | `CabinRoom.cs`、`CabinAudio.cs` |
| 撤销、重做和存档 | `CabinHistory.cs`、`CabinStorage.cs` |
| 离线回归检查 | `CabinOfflineVerification.cs`、`CabinHandAuditChecks.cs` |

在 Unity 的 Project 面板内移动或重命名资源，让 `.meta` 跟随。多人要改同一个场景或预制体时，先商量好顺序。脚本修改通常不需要重新保存主场景。

## 4. 验证并提交

停止 Play 后，在 **Tools → Charlie's Cabin → Run Offline Checks** 运行工程自带检查。检查通过后会退出 Play，Console 中可见 `[Cabin Verify] ALL OFFLINE CHECKS PASSED.`。输入或追踪改动还应记录头显上的实测结果，没拿到设备就注明待测。

下面以只改了抓取脚本为例。先看状态，按实际改动替换文件和提交说明。新资源及其 `.meta` 要一起加入。留意本机生成的设置、账号标识、密钥和构建输出，避免混入提交。

```powershell
git status --short
git add -- Assets/Scripts/CharliesCabin/CabinGame.cs
git diff --cached
git commit -m "调整地面蛋糕的拾取判定"
git push -u origin HEAD
```

在自己的 Fork 页面点击 **Compare & pull request**。目标仓库和分支选 **2023011182/CharliesCabin → main**，来源选自己的任务分支。写明改了什么、如何复现、在哪些设备上验证过。继续向同一分支推送会更新该 PR。

## 5. 开始下一项任务

当前工作提交并保存好后，从原仓库的最新版本新建任务分支。示例中的 `feature/workshop-audio` 可改为本次任务的名字。

```powershell
git fetch upstream
git switch -c feature/workshop-audio --no-track upstream/main
```
