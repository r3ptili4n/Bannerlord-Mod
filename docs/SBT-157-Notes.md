# 部队行为微调 1.5.7 开发笔记

[工程说明](../README.md)　 [编译与版本记录](../SOURCE_NOTES.md)

本版沿用 1.4.8 的玩法、MCM 配置标识和按键。分析以实际游戏 v1.5.7.125802、MCM 5.13.1 及本目录 src 为准。源码行号从 1 开始。本版用具名枚举表示装备槽、武器种类、攻城命令和按键。索引内嵌 15 个源码文件的快照，运行 `tools\index.ps1` 在本地生成 `docs\SBT-157-API.html`。

## 任务生命周期与数据流

1. SubModule.cs 10–32 在加载时记日志，在游戏初始化结束和任务行为初始化前尝试修正共享的 human 对象。
2. SubModule.cs 35–53 开始本场日志，依次注册标记、旗手保护、拾旗、换武器、可选蹲伏、攻城。全部返回 MissionBehaviorType.Other。其他主功能关闭时，行为通常仍会注册。
3. 本机 1.5.7 的 Mission.cs 4688–4718 把行为加到尾部，设置 Mission，再调用 OnCreated。3749–3751 的 OnMissionTick 从尾部遍历。因此在列表未被重排的情况下，本 Mod 内先攻城，之后蹲伏、换武器、拾旗、护旗，最后更新标记。这个顺序仅由本机实现确认。OnAgentBuild 是另一条入口。
4. 退出时，护旗撤销编队事件，标记撤销旗手事件，拾旗释放搜索者，蹲伏恢复暂停和姿势，攻城取消订阅并释放器械，换武器清理各项缓存。各类的 OnEndMission 与 OnRemoveBehavior 覆盖范围不同。原生战斗对象的有效期仍由游戏决定。

### 共享索引与阵营规则

AgentMarkingSystem.cs 68–155、157–242、244–316、481–497。出生立即记录活跃 Agent。加载和部署完成后累计 2 秒全扫，计时器随后是 0，下一次有效 tick 就会开始首次增量扫描，以后约 12 秒一次。名为增量扫描的代码仍遍历全部 mission.Agents，每两次增量清理失效索引。

| 集合 | 内容 | 读取者 |
|---|---|---|
| ActiveAgentsByIndex | 所有已记录的活跃角色，包含玩家，按 Index 查找 | 拾旗分派、蹲伏清理和让步 |
| WeaponRelevantAgentIndices | AI 非主角，装备含投掷、双手剑斧或符合条件的纯刺长杆 | 换武器的第二轮扫描 |
| TwoHandedShieldAgentIndices | 无坐骑，含双手剑斧、盾，以及可用的单手或投掷用途 | 双手优先的第一轮扫描 |
| CavalryAgentIndices | 有坐骑的 AI 非主角 | 双手优先的敌骑距离补充检测 |
| BannerBearerFormations | 经原生 BannerBearerLogic 确认有旗手的编队 | 旗手保护的快速路径 |

队伍、武器或坐骑变化之后，集合可能先于下一次扫描失准。QueueBannerRefresh 在旗手事件或拾旗后立即刷新全部相关编队，没有排队等待下一帧。旗手集合为空时，保护逻辑会回退到遍历各队。标记类的 IsThrustOnlyPolearm 只探测用途 0、1，武器类遍历全部用途。多用途模组武器值得单独验证。

MissionBehaviorHelper.cs 用任务行为完整类型名的 RBM. 或 RBMAI. 前缀检测冲突，缓存依据是 Environment.TickCount 的值。旗手、拾旗、武器、蹲伏各自还缓存首次让步检查结果。攻城会再次调用公共检测。旗手保护排除玩家侧 AI 托管或无队长的编队，拾旗和蹲伏对队长没有相同要求。本机 Team.cs 40–62 的 IsPlayerAlly 按战斗方判定，包含玩家本队。

## 攻城命令与状态迁移

入口为 SiegeOptimizationBehavior.cs 49–175。任务为攻城时订阅玩家队的 PlayerOrderController.OnOrderIssued。玩家或友方、进攻方、有兵、非 AI 托管才有资格。下表来自两套引用的 OrderType 数值及实际分支。

| 玩家命令 | 实际处理 |
|---|---|
| 4 Charge，5 ChargeWithTarget | 取消攻门状态，尝试寻找城门路线。若改为移动引导，原指定目标没有被另存 |
| 40 AttackEntity | 从参数中提取 CastleGate，只有目标为该队内门、外门可通行、内门仍可攻击且未打开时，接手攻击。否则只遗忘跟踪，避免拆掉新命令 |
| 12 Advance 及其他命令 | 对收到命令的编队取消两种跟踪。因此推进、变阵或射击指令都可能终止引导。移植版按 1.5.7 的枚举名称判断，已修正原注释 |

- **通行**。250–325、436–497。外门必须可用且打开。优先从外门朝内门推 10 米，单门或方向无效时尝试按门的前后轴选择离队伍中点更远的一侧。无效目标会拒绝引导。有效路线下发 MovementOrderMove，登记到 _guidedFormations。
- **攻门**。345–434。外开内闭时，保留目标门及攻击分队，停用其他门和梯子，转入 _gateAttackFormations。通过弱实体构造攻击命令。攻击分队丢失时重发。开门后重试通行，不能引导时恢复普通冲锋。显式攻击内门入口没有先检查 88% 进城条件。
- **监测**。177–248、629–651。0.25 秒先检查攻门再检查通行。正常通行每秒检查城内人数，条件为向上取整的 88% 或原生 IsFormationInsideCastle 返回真。90 秒超时只约束移动引导。攻门状态没有同一超时。引导期间会重复下达移动命令。
- **结束与取消**。515–627。FinishGuidance 会清理器械并在有兵时冲锋。CancelGateAttack 只清理和移除跟踪。目标门失效时走取消分支，代码没有保证再次下达冲锋。Forget 仅移除记录。文档对失效城门的描述过于笼统。
- **本机实现**。OrderController.cs 1010–1096 先执行物件命令，再把目标传给事件。CastleGate.cs 151–162 将门打开或被摧毁判为 IsGateOpen，Mod 又要求未停用且实体有效。不能把摧毁、停用和开门视作同一分支。Formation.cs 705–713 会先通知 OnBeforeMovementOrderApplied，再比较是否为相同命令。因此重复引导也可能触发护旗待释放队列。

## 武器决策

AutoMeleeWeaponSwitch.cs 134–335 每 0.75 秒检查，先处理双手优先，再处理投掷与长杆。IsCombatMission 922–956 会缓存第一次玩家队及敌对队判定，初次为假后没有重试路径。蹲伏也有同类缓存。

| 分支 | 进入与退出条件 | 写入接口 |
|---|---|---|
| 双手优先 337–495 | 双手剑或双手斧，须满足标记组合。目标或附近敌人 3.5 米内触发，敌骑缓存补充至至少 5 米。离开 8 米清状态。12 秒个人冷却，每轮成功切换最多 8 人，达到上限后其余人的维护也跳过 | 先尝试当前槽换用途，再找 0–3 的其他槽。EnforceShieldUsage(None)，再调用 SetUsageIndexOfWeaponInSlotAsClient 和 SetWieldedItemIndexAsClient(MainHand, slot, true, false, usage) |
| 禁投掷近战 267–298 | 投斧、飞刀、标枪。主手仍是投掷物时纠正为投掷用途，记录已处理槽位。未排除骑乘 AI | 只写 usage，原生 AI 决定何时换槽 |
| 避用纯刺长杆 134–149、299–322、596–704、881–893 | 无坐骑，单手或双手长杆的相应用途均无正挥砍伤害，并有合适替代。替代优先双手剑斧。切换尝试间隔 3 秒 | 将 AiWeaponFavorMultiplierPolearm 置零并刷新选择，必要时换槽。未看到关闭开关时恢复原倍率的代码 |

双手状态分 Active 和 LockedUntilExit。AI 自行切离后锁定到离开范围，避免持续争抢武器。离开范围不会强制换回盾。射击命令在 DiagnosticLog 中被读取，双手决策里没有按停止射击切盾的分支。关闭强制避用后，当前代码也没有独立的“遇骑换长杆”命令。FindBestMeleeSlot、RefreshAgentAiAfterStateChange、IsUsageClass 未找到实际调用。958–1043 负责周期清理和角色移除、删除、任务卸载。写接口为 void，辅助函数返回 true 表示命令已发出，无法证明原生 AI 下一刻仍保持该武器。

## 旗手保护与拾旗

**保护**。BannerBearerDefenseGuard.cs 34–153、155–208、233–271、345–397。初始计时为 −0.3 秒，加载后约 1.3 秒首次检查，随后每秒一次。步行 AI 旗手的 Defensiveness 设为 1，后排目标为编队中点沿反向退半个纵深再退 1 米。松散阵型向右偏 1.2–3 米。偏差不足 0.5 米时跳过。SetMaximumSpeedLimit(1, true) 的第二参数名为 isMultiplier，不能读成固定限速 1 米每秒。移动命令回调只把编队加入待释放集合，下一次有效检查才释放脚本移动、取消限速，然后可能再次施加保护。保护关闭时提前返回，未显式还原防御值。

ShieldBearerForward 在冲锋且 10 米内有敌方编队中点时，尝试把本编队位置向其推 3 米并把 unitSpacing 传为 1。这里调用的是 Formation.SetPositioning，作用范围是整队。个体筛选没有用明确的步兵或弓兵编队白名单。

**拾旗**。BannerPickupBehavior.cs 30–179、181–322、324–433。每 0.75 秒扫描 ActiveMissionObjects，过滤已移除、停用、非旗帜实体。用 WeakGameEntity.Pointer 关联搜索者 Index。先验证旗帜所属编队和资格，再尝试沿用搜索者。新候选为 35 米内的同场同编队活跃 AI，排除主角和已有旗者。原生模型还要同时允许拾取和担任旗手。优先级须为正且越高越优先，同分才取最近。

- 已指派者距离超过 41 米时释放，在 2.2–41 米之间使用脚本移动。2.2 米内先检查 CanQuickPickUp。结果为假时保留指派，下一轮重试。
- 成功进入拾取调用时传 EquipmentIndex.ExtraWeaponSlot（4），调用 OnItemPickup 后请求刷新，finally 释放。旗帜消失、角色无效、功能关闭、冲突让步或结束任务也会触发相应清理。
- 本机 Agent.cs 3469–3572 经过槽位判断、装备、组件通知，再触发 Mission 的拾取事件。BannerBearerLogic.cs 646、689 起消费事件。SpawnedItemEntity.cs 509–528 的原生使用流程还会处理 out removeWeapon，Mod 直接调用后未消费这个值。需要在连续掉旗场景观察实体清理，不能仅据此断定会复制旗帜。

## 蹲伏、弹窗与碰撞

CrouchToggleBehavior.cs 94–225 处理左右 Ctrl 加 B 和主键盘 1–8。Ctrl 加数字命中非空编队时单独切换。命中空编号会切换全部非空常规编队，任一已启用则全部站起，否则全部下蹲。弹窗选择空编号则只保存该编号意图。委托给 AI 的编队可能收到状态提示但跳过实际动作。

- 226–396 创建优先级 5000 的 GauntletLayer，加载 FormationCrouchPopup，设置输入限制与焦点，保存并暂停任务。确认更新所选编队，取消放弃弹窗选择。关闭时撤销订阅、终结 VM、移除层并恢复原暂停状态。弹窗初始化异常路径只走 SafeCleanupPopup，已加层后异常时需要关注残留层。
- FormationCrouchPopupVM.cs 把内部编号限制在 0–7，显示加一。切换编号重新读取该队的已保存状态。GUI/Prefabs/FormationCrouchPopup.xml 绑定 7 个显示属性与 6 个操作。
- 398–479 和 523–689 管理创建、生成、上下马、换队、控制权、移除及删除。只有主角同队、AI 控制、步行、非托管编队成员会被设置蹲伏。_crouchFormations 是意图，_agentCrouchState 是本 Mod 的已施加记录。维护先初始化一次，之后每 2 秒计时，有记录时首次及每五轮清理失效对象。没有每 2 秒重放全队姿势。本机 Agent.SetCrouchMode 修改 AIScriptedFrameFlags.Crouch 位。
- CrouchedCapsuleTweaker.cs 26–103 只处理 MonsterUsage 和 StringId 都是 human 的共享对象。半径偏离 0.37 超过 0.001，或任一端点高出目标超过 0.01 时触发。反射依次写半径、上端 Z=1.10、下端 Z=0.45，XY 都为 0。仅端点偏低且半径合格时不改。部分写入失败无回滚，关闭也没有原值恢复逻辑。

## MCM 与日志

SoldierBehaviorTweaksSettings.cs 的属性默认值如下，存档格式 JSON。GlobalSettings<T>.Instance 的泛型引用在 Graphify 图谱有遗漏，可在配套索引选 MCM 直接查。设置对象缺失时各行为有单独回退，例如换武器逻辑将双手优先回退为关、投掷禁近战回退为开。

| 选项 | 默认状态 | 生效位置 |
|---|---|---|
| 冲突策略 | 0 默认 | 0 默认、1 覆盖、2 让步。只有 2 存在明确遇冲突让步分支。武器出生压制、蹲伏输入未经过相同让步判断 |
| 保护、拾旗、投掷禁近战、双手优先、避用纯刺长杆 | 开、开、开、开、关 | 各行为按自己的条件读取 |
| 上述五项的仅友军 | 关、开、关、关、关 | 拾旗额外排除玩家侧 AI 托管编队 |
| 诊断日志 | 关 | MCM 已保存的值优先，设置不可用时关闭 |
| 攻城、蹲伏、胶囊修正 | 全开 | 蹲伏开关只决定注册，胶囊开关只在两个生命周期入口读取。即使 UI 标记无需重启，战斗中切换也不会自动卸载行为或恢复已修改的对象 |

`DiagnosticLog.cs` 仅在启用后向 `%LOCALAPPDATA%\SoldierBehaviorTweaks\Logs` 写入日志，按启动时间命名，任务编号区分同一文件中的战斗。MARK_SCAN、MARK_TARGET 查索引，THROW_NO_MELEE、PREFER2H_TWOHANDED、POLEARM 查武器，SIEGE 查引导开始、攻门和结束。部分异常仅走 Debug.Print。关闭诊断时 AgentEvent 跳过角色详情和附近敌人数计算。StartMission 通过 Write 记录任务，统一捕获写入异常。

## 实机复核清单

以下场景需要进入游戏，当前只做了编译和独立托管测试。

| 实机验证场景 | 重点观察 |
|---|---|
| 冲锋、指定目标冲锋、推进，分别在开门、破门、内门关闭时发令 | SIEGE 三类日志、进城后是否回拉、90 秒时限和取消后的原生命令 |
| 旗手冲锋、连续掉旗、拾旗者阵亡、改令 | 后排移动与攻城命令的交叉影响、地上实体、旗帜归属、编队间距 |
| 双手剑斧加盾及副武器、双手锤、骑兵接近、停止射击 | 实际装备槽及用途、3.5/5/8 米边界、12 秒冷却、AI 自行换回后的锁定 |
| 空编队热键、编队托管、援军、上下马、开关 MCM、暂停时弹窗 | 意图与实际姿势、是否恢复暂停、碰撞和站起后的行为 |

## 后续开发

脚本、源码、报告、可视化和备份保留在工程目录中。发布包输出到本地配置指定的目录，运行文件按版本部署。BannerlordSage 查询本版时，workspaceRoot 指向本工程目录，项目记忆使用同一绝对路径作为 workspace。旧版全局默认目录仍可能指向 1.4.8，先核对 mod_source_status 的 source_root。游戏实现用 search_source、read_csharp_type、read_file，文档用 search_bannerlord_api_docs 指定 1.5.7。搜索命中行号从 1 开始，read_file 与 read_mod_file 的 startLine 从 0 开始。
