using MCM.Abstractions.Attributes;
using MCM.Abstractions.Attributes.v2;
using MCM.Abstractions.Base.Global;

namespace SoldierBehaviorTweaks;

internal sealed class SoldierBehaviorTweaksSettings : AttributeGlobalSettings<SoldierBehaviorTweaksSettings>
{
	private bool _enableBannerBearerDefense = true;

	private bool _enableBannerPickup = true;

	private bool _enableThrowNoMelee = true;

	private bool _preferTwoHanded = true;

	private bool _discourageThrustPolearm;

	private bool _friendOnlyBannerBearer;

	private bool _friendOnlyBannerPickup = true;

	private bool _friendOnlyThrowNoMelee;

	private bool _friendOnlyPreferTwoHanded;

	private bool _friendOnlyDiscourageThrustPolearm;

	private bool _enableSiegeOptimization = true;

	private bool _enableDiagnosticLogging;

	private bool _enablePerformanceStats;

	private bool _enableCrouchToggle = true;

	private bool _enableCrouchedCapsuleTweaker = true;

	private int _conflictStrategyInt;

	public override string Id => "SoldierBehaviorTweaks";

	public override string DisplayName => "部队行为微调";

	public override string FolderName => "SoldierBehaviorTweaks";

	public override string FormatType => "json";

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyInteger("Mod 冲突策略", 0, 2, "0", Order = 0, RequireRestart = false, HintText = "检测到 RBM 或 RBMAI 任务行为时，0 默认共存，1 覆盖会定期纠正武器和蹲伏，2 让步会暂停护旗、拾旗、换武器、蹲伏和攻城引导。")]
	public int ConflictStrategySlider
	{
		get
		{
			return _conflictStrategyInt;
		}
		set
		{
			if (_conflictStrategyInt != value)
			{
				_conflictStrategyInt = value;
				OnPropertyChanged("ConflictStrategySlider");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("旗手保护", Order = 1, RequireRestart = false, HintText = "旗手会待在编队后排，保持防御姿态。（仅步兵与弓箭手；骑兵除外）")]
	public bool EnableBannerBearerDefense
	{
		get
		{
			return _enableBannerBearerDefense;
		}
		set
		{
			if (_enableBannerBearerDefense != value)
			{
				_enableBannerBearerDefense = value;
				OnPropertyChanged("EnableBannerBearerDefense");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("旗帜拾取", Order = 2, RequireRestart = false, HintText = "旗帜死亡且掉落时，附近同编队士兵会前往捡取旗帜。")]
	public bool EnableBannerPickup
	{
		get
		{
			return _enableBannerPickup;
		}
		set
		{
			if (_enableBannerPickup != value)
			{
				_enableBannerPickup = value;
				OnPropertyChanged("EnableBannerPickup");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("投掷武器 — 禁用近战", Order = 3, RequireRestart = false, HintText = "允许射击时尝试用原生改握动作恢复投掷用途。停射待命时由 AI 选武器。敌人进入 3.5 米时，持近战握法投掷物的配盾步兵可尝试一次换单手武器。玩家不受影响。")]
	public bool EnableThrowNoMelee
	{
		get
		{
			return _enableThrowNoMelee;
		}
		set
		{
			if (_enableThrowNoMelee != value)
			{
				_enableThrowNoMelee = value;
				OnPropertyChanged("EnableThrowNoMelee");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("双手武器优先", Order = 4, RequireRestart = false, HintText = "步行 AI 在敌人接近 3.5 米（敌骑 5 米）时换双手剑或斧。8 米内无敌人时尝试换回盾牌和投掷或单手武器。停射待命时由 AI 选武器。进入近身范围后，等 8 米内无敌人再尝试回盾。换装使用原生动画。")]
	public bool PreferTwoHanded
	{
		get
		{
			return _preferTwoHanded;
		}
		set
		{
			if (_preferTwoHanded != value)
			{
				_preferTwoHanded = value;
				OnPropertyChanged("PreferTwoHanded");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("强制避用纯戳刺长杆", Order = 5, RequireRestart = false, HintText = "开启后，步兵在有可挥砍武器时会尽量不用纯戳刺长杆；关闭后交由游戏 AI 选择。（骑兵除外）")]
	public bool DiscourageThrustPolearm
	{
		get
		{
			return _discourageThrustPolearm;
		}
		set
		{
			if (_discourageThrustPolearm != value)
			{
				_discourageThrustPolearm = value;
				OnPropertyChanged("DiscourageThrustPolearm");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("→ 仅友军：旗手保护", Order = 6, RequireRestart = false, HintText = "旗手保护仅对玩家及友方部队生效。")]
	public bool FriendOnlyBannerBearer
	{
		get
		{
			return _friendOnlyBannerBearer;
		}
		set
		{
			if (_friendOnlyBannerBearer != value)
			{
				_friendOnlyBannerBearer = value;
				OnPropertyChanged("FriendOnlyBannerBearer");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("→ 仅友军：旗帜拾取", Order = 7, RequireRestart = false, HintText = "旗帜拾取仅对玩家及友方部队生效。")]
	public bool FriendOnlyBannerPickup
	{
		get
		{
			return _friendOnlyBannerPickup;
		}
		set
		{
			if (_friendOnlyBannerPickup != value)
			{
				_friendOnlyBannerPickup = value;
				OnPropertyChanged("FriendOnlyBannerPickup");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("→ 仅友军：投掷禁用近战", Order = 8, RequireRestart = false, HintText = "投掷武器近战限制仅对玩家及友方部队生效。")]
	public bool FriendOnlyThrowNoMelee
	{
		get
		{
			return _friendOnlyThrowNoMelee;
		}
		set
		{
			if (_friendOnlyThrowNoMelee != value)
			{
				_friendOnlyThrowNoMelee = value;
				OnPropertyChanged("FriendOnlyThrowNoMelee");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("→ 仅友军：双手优先", Order = 9, RequireRestart = false, HintText = "双手武器优先仅对玩家及友方部队生效。")]
	public bool FriendOnlyPreferTwoHanded
	{
		get
		{
			return _friendOnlyPreferTwoHanded;
		}
		set
		{
			if (_friendOnlyPreferTwoHanded != value)
			{
				_friendOnlyPreferTwoHanded = value;
				OnPropertyChanged("FriendOnlyPreferTwoHanded");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("→ 仅友军：避用纯戳刺长杆", Order = 10, RequireRestart = false, HintText = "强制避用纯戳刺长杆仅对玩家及友方部队生效。")]
	public bool FriendOnlyDiscourageThrustPolearm
	{
		get
		{
			return _friendOnlyDiscourageThrustPolearm;
		}
		set
		{
			if (_friendOnlyDiscourageThrustPolearm != value)
			{
				_friendOnlyDiscourageThrustPolearm = value;
				OnPropertyChanged("FriendOnlyDiscourageThrustPolearm");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("攻城入口优化", Order = 11, RequireRestart = false, HintText = "攻城时，如果玩家已打开或打破城门，玩家侧进攻编队执行冲锋会优先从城门进入，减少继续跑去架梯子的情况。")]
	public bool EnableSiegeOptimization
	{
		get
		{
			return _enableSiegeOptimization;
		}
		set
		{
			if (_enableSiegeOptimization != value)
			{
				_enableSiegeOptimization = value;
				OnPropertyChanged("EnableSiegeOptimization");
			}
		}
	}

	[SettingPropertyGroup("调试")]
	[SettingPropertyBool("性能耗时统计", Order = 101, RequireRestart = false, HintText = "默认关闭，可单独开启。每 10 秒汇总各行为的执行次数、平均耗时和峰值。结果写入 %LOCALAPPDATA%\\SoldierBehaviorTweaks\\Logs 的 PERF 行。")]
	public bool EnablePerformanceStats
	{
		get => _enablePerformanceStats;
		set
		{
			if (_enablePerformanceStats == value)
				return;
			_enablePerformanceStats = value;
			OnPropertyChanged(nameof(EnablePerformanceStats));
		}
	}

	[SettingPropertyGroup("调试")]
	[SettingPropertyBool("诊断日志", Order = 100, RequireRestart = false, HintText = "默认关闭。开启后，诊断日志写入 %LOCALAPPDATA%\\SoldierBehaviorTweaks\\Logs。排查完成后可关闭。")]
	public bool EnableDiagnosticLogging
	{
		get
		{
			return _enableDiagnosticLogging;
		}
		set
		{
			if (_enableDiagnosticLogging != value)
			{
				_enableDiagnosticLogging = value;
				OnPropertyChanged("EnableDiagnosticLogging");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("蹲伏控制", Order = 13, RequireRestart = false, HintText = "可在战斗中切换。关闭后清除蹲伏命令，解除本 Mod 施加的蹲伏，重新开启后需重新下令。")]
	public bool EnableCrouchToggle
	{
		get
		{
			return _enableCrouchToggle;
		}
		set
		{
			if (_enableCrouchToggle != value)
			{
				_enableCrouchToggle = value;
				OnPropertyChanged("EnableCrouchToggle");
			}
		}
	}

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyBool("蹲伏胶囊修正", Order = 14, RequireRestart = false, HintText = "修正原版 human 怪物的蹲伏碰撞胶囊。关闭后不修改任何怪物数据。")]
	public bool EnableCrouchedCapsuleTweaker
	{
		get
		{
			return _enableCrouchedCapsuleTweaker;
		}
		set
		{
			if (_enableCrouchedCapsuleTweaker != value)
			{
				_enableCrouchedCapsuleTweaker = value;
				OnPropertyChanged("EnableCrouchedCapsuleTweaker");
			}
		}
	}

	public ConflictStrategy ConflictStrategy => (ConflictStrategy)_conflictStrategyInt;
}
