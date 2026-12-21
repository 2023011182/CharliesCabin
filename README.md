# 查理的甜品工坊 · Charlie’s Cabin

在工坊里把海绵蛋糕压成椅垫、将翻糖弯成扶手，用巧克力拼桌面。六项挑战可以自由选择，完成的作品会保存在本机。

**Unity 2021.3.45f2** · **Windows x64** · **OpenXR** · **Quest Link / Air Link**

## 参与开发

1. [Fork 到自己的 GitHub 账号](https://github.com/2023011182/CharliesCabin/fork)，克隆自己的 Fork 并新建任务分支。
2. 用 Unity Hub 打开仓库根目录。在 Unity 里选择 **Tools → Charlie's Cabin → Open Workshop**，按 Play 进入工坊。
3. 停止 Play 后用 **Tools → Charlie's Cabin → Run Offline Checks** 验证，推送到自己的分支，向 `2023011182/CharliesCabin:main` 提交 PR。

[协作开发指南](CONTRIBUTING.md) 包含克隆命令、脚本分工、测试步骤和同步方法。下载 ZIP 后改过文件的同学也可以按指南把改动迁移到自己的分支。

## 下载和试玩

| 想做的事 | 从哪里开始 |
| --- | --- |
| 只下载最新工程 | [下载 main 分支源码](https://github.com/2023011182/CharliesCabin/archive/refs/heads/main.zip)，解压后用 Unity Hub 选择包含 `Assets`、`Packages`、`ProjectSettings` 的目录。 |
| 下载完整交接包 | 到 [Releases](https://github.com/2023011182/CharliesCabin/releases/latest) 的 Assets 下载带 `PCVR-Unity` 的 ZIP，全部解压。里面的 `UnityProject` 就是工程。 |
| 直接戴头显试玩 | 先启动 Link，再打开交接包里的 `PCVR/CharliesCabin.exe`。保留同目录的所有文件和文件夹。 |

## 连接头显并从 Unity 运行

1. 在 Windows 上打开 Meta Horizon Link。在「设置 → 常规」确认当前 OpenXR 运行时是 Meta Horizon Link。若出现“未知来源”提示，确认是自己信任的工程后，再按提示允许它运行。
2. 戴上 Quest，启动有线 Link 或 Air Link。等到头显里出现 Link 电脑界面。能在里面看到桌面、移动手柄后，再启动游戏。
3. 用 Unity Hub 添加工程，以 **2021.3.45f2** 打开。首次导入会生成 Library，需能访问 Unity 包注册表或已有相应缓存。保留 `Packages/xr-hands-1.4.3.tgz` 和所有 `.meta` 文件。
4. 在 **File → Build Settings** 确认平台为 **PC, Mac & Linux Standalone → Windows → x86_64**。如果上次使用 Android，先切回 Windows。
5. 双击 [Assets/Scenes/CharliesCabin.unity](Assets/Scenes/CharliesCabin.unity)，点击 **Play**。房间和材料在运行时生成。戴好头显，先松开所有按键，再用手柄操作。

**验收**　转头时视角跟随，手柄移动时虚拟手跟随。靠近左侧蛋糕，按住侧握键抬起。保持侧握并轻扣食指扳机将蛋糕压薄。靠近右侧椅子，看到绿色预览后按 A 安装。左手 Y 可查看当前工位的详细说明。

## 操作速查

| 动作 | Quest 手柄 | 键盘鼠标 |
| --- | --- | --- |
| 移动、转向 | 左摇杆移动，右摇杆连续转向 | WASD 移动，右键锁定鼠标后环顾 |
| 拿起、放下 | 按住侧握键，松开放下 | 按住左键，滚轮调整距离 |
| 压蛋糕、捏巧克力 | 保持握住，扣扳机 | 拿住后按 Q |
| 调整翻糖 | 双手拉伸或压短，单手扣扳机弯曲 | E 加滚轮调整长度，F 加鼠标移动调整弯曲 |
| 安装或固定、还原 | 手册关闭时按 A、B | Enter、Z |
| 查看说明、返回操作台 | Y、X | H、Home |
| 撤销、重做 | 空手打开手册后按 A、B | Ctrl+Z、Ctrl+Y |
| 蛋糕打靶 | 向前挥手时松开侧握键 | 按住左键时按空格 |

更多玩法、地面拾取、存档与重置见[操作说明](Docs/操作说明.txt)。退出前先放下手里的材料。存档只保存在本机，仓库不包含个人进度。

## 确认 PC VR 已启动

- **只看到 WASD 提示**　停止 Play 或退出 EXE，检查头显是否已进入 Link 电脑界面。戴好头显后重新启动。F2 切换键鼠和自动检测，无法启动 Link。不要附加 `-cabin-desktop` 参数。
- **检查 Unity 配置**　打开 **Edit → Project Settings → XR Plug-in Management**，选显示器图标下的 Windows 选项卡，确认 OpenXR 和 Initialize XR on Startup 均已勾选。OpenXR 页面应列出 Oculus Touch、Meta Quest Touch Plus 和 Meta Quest Touch Pro。
- **检查运行时**　Unity 的 Play Mode OpenXR Runtime 使用系统默认运行时，或选择本机安装的 Meta 运行时。Unity Play 和独立程序一次只运行一个。
- **独立版日志**　查看 `%USERPROFILE%\AppData\LocalLow\DefaultCompany\CharliesCabin\Player.log`，查找 OpenXR 初始化、运行时和会话状态。Unity 编辑器中看 Console。仅有显示器上的镜像不能证明头部和手柄追踪成功。

## 再次构建

在 Windows 的 Build Settings 中确认勾选 `Assets/Scenes/CharliesCabin.unity`，选择 **Build**，输出到工程外的新文件夹。保留整个输出目录。游戏脚本在 [Assets/Scripts/CharliesCabin](Assets/Scripts/CharliesCabin)，已固定依赖版本，XR Interaction Toolkit 为 2.6.5，OpenXR 为 1.13.2。

参考 [Meta 的 Link 开发说明](https://developers.meta.com/vr/documentation/unity/unity-link/) 与 [Unity OpenXR 配置](https://docs.unity3d.com/Packages/com.unity.xr.openxr@1.13/manual/project-configuration.html)。字体及手部资源的许可随文件保存在 `Assets/Resources` 中。
