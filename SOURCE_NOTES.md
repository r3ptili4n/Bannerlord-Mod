# 1.5.7 移植记录

## 基线和边界

源工程为同一开发工作区的 SoldierBehaviorTweaks - 1.4.8。移植采用 15 个手写或重建的 C# 文件、模块描述和蹲伏弹窗。没有复制旧版 DLL、PDB、obj、旧图谱或私有 MCM。本版索引可从工程源码重新生成。

目标是本机 Bannerlord v1.5.7.125802，使用安装目录中 1.5.7 配置的 MCMv5 5.13.1.0。项目标识 SoldierBehaviorTweaks、入口 SoldierBehaviorTweaks.SubModule、DLL 名、MCM 配置目录均保留。SubModule.xml 标为 v1.5.7，程序集与文件版本为 1.5.7.0。

## 适配内容

- 新工程根据位置解析游戏路径。编译引用游戏 Win64_Shipping_Client 下的 TaleWorlds 程序集，排除 TaleWorlds.Native。游戏和 MCM 引用设为不复制。
- 攻城分支明确使用 OrderType.Charge、ChargeWithTarget、AttackEntity。原注释将数字 5 错标为 Advance，实际推进是 12。保留原有分支，避免改动战术行为。战斗方使用 BattleSideEnum.Attacker。
- 1.5.7 的 WeakGameEntity.IsValid 判断指针非零。原先的 GameEntity 空值比较与后续 IsValid 重复，保留后者。对可能为空的编队增加明确判定。对 MCM、武器用途、队伍、旗帜候选人和反射返回值使用可空标注。ApplyActionOnEachUnit 使用默认的空 ignoreAgent。
- 任务类型、装备槽、武器类别、脚本移动标志、主手、盾牌指令和热键使用游戏枚举名称，保留旧数值语义。没有改变武器距离、冷却、拾旗优先级或进城阈值。
- 诊断日志默认关闭。启用后使用当前用户的本地应用数据目录。已保存的 MCM 配置继续生效。

## 验证范围

Release、x64、net472，开启可空检查及编译警告转错误。验证入口、依赖 ID、8 个游戏程序集引用、6 个任务行为、15 个可写 MCM 选项、界面 7 个属性和 6 个命令、弹窗切换与事件、独立构造的 human 对象和胶囊属性。发布文件由构建脚本按清单打包。没有启动游戏、修改启动器选项或写入存档。

[开发笔记中的实机检查清单](docs/SBT-157-Notes.md) 包括冲锋与推进、连续掉旗、AI 换武器、援军与上下马等场景。
