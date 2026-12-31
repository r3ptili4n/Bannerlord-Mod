# 部队行为微调 · Bannerlord 1.5.7

[阅读开发笔记](docs/SBT-157-Notes.md)　 [查看移植记录](SOURCE_NOTES.md)

本工程用于单人模式。提供旗手保护、自动拾旗、投掷武器用途控制、双手武器优先、纯刺长杆避用、编队蹲伏、蹲伏胶囊修正、攻城入口引导和诊断日志。设置 ID 和弹窗沿用 1.4.8。

## 安装与使用

将 `SoldierBehaviorTweaks-1.5.7.zip` 解压到游戏的 `Modules` 目录，确保 `SoldierBehaviorTweaks\SubModule.xml` 直接位于模块文件夹内。使用分版本管理时，把同一个文件夹放入 1.5.7 对应目录并激活。启用 MCM 和所需依赖，避免同时加载多个同 ID 副本。

发布包内只有模块 XML、DLL 和 GUI 预制体。它不含游戏程序集或 MCM。已验证的外部依赖为 MCM 5.13.1。MCM 依赖 Harmony、ButterLib 和 UIExtenderEx。

- Ctrl + B 打开蹲伏设置，Ctrl + 1 至 8 切换对应编队。按空编号会切换全部非空常规编队。
- 攻城引导响应冲锋和指定目标冲锋。推进或其他命令会取消当前引导。
- 诊断日志默认关闭。可在 MCM 中开启，日志保存在 `%LOCALAPPDATA%\SoldierBehaviorTweaks\Logs`。更新安装会沿用已保存的开关状态。
- 战斗中关闭蹲伏控制后，下一次任务更新会关闭弹窗、清空编队指令，并解除本 Mod 施加的蹲伏。重新开启后可直接下令。蹲伏胶囊是独立选项，已写入的共享数据不会自动回滚。
- 步行 AI 在敌人靠近 3.5 米（敌骑 5 米）时优先双手剑斧。8 米内无敌人时尝试持盾，允许射击时优先选有余量的投掷武器。停止射击时，离开近身距离就优先尝试单手武器配盾。没有可用的盾或匹配用途时跳过换盾。
- 检测到 RBM 或 RBMAI 任务行为时，默认模式尊重 AI 自行换武器的选择。覆盖模式允许每隔 3 秒重试换装，每 2 秒检查已下达的蹲伏命令。让步模式暂停护旗、拾旗、换武器、蹲伏与攻城引导。

## 本地构建

在此工程根目录使用 Windows PowerShell。主工程使用 .NET SDK 8 或 10、.NET Framework 4.7.2 引用程序集及 C# 10。脚本会检查游戏版本，打包前加载 DLL 做托管验证。

```powershell
# 编译、检查并生成发布 ZIP
.\tools\build.ps1

# 编译、检查、打包并更新 1.5.7 版本目录，已有文件先备份至工程内 backups
.\tools\build.ps1 -Deploy

# 只测试当前编译产物
.\tools\verify.ps1

# 可选，使用 .NET SDK 10 从当前源码重新生成本地 HTML
.\tools\index.ps1
```

脚本优先使用 `-ReleaseDir` 指定的目录。也可以在工程根目录新建 UTF-8 编码的 `release-dir.local.txt`，写入一行发布目录的绝对路径，无需引号。两者都未设置时，ZIP 输出到 `dist`。本机路径、编译产物、备份和生成的 `docs/SBT-157-API.html` 均由 Git 忽略。仓库提供源码，安装时使用构建生成的 ZIP。

工程默认根据 src 的相对位置定位游戏目录。先查找 Modules 下 1.5.7 目录中的 MCM，再查找 Modules 直属的 MCM。迁移工程时可向 build.ps1 显式传入 -GameFolder 和 -McmDll 两个绝对路径。
