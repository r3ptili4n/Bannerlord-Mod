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

	private bool _enableCrouchToggle = true;

	private bool _enableCrouchedCapsuleTweaker = true;

	private int _conflictStrategyInt;

	public override string Id => "SoldierBehaviorTweaks";

	public override string DisplayName => "部队行为微调";

	public override string FolderName => "SoldierBehaviorTweaks";

	public override string FormatType => "json";

	[SettingPropertyGroup("部队行为微调")]
	[SettingPropertyInteger("Mod 冲突策略", 0, 2, "0", Order = 0, RequireRestart = false, HintText = "0 = 默认（两者均运行）  1 = 覆盖（本 Mod 优先）  2 = 让步（其他 Mod 优先）")]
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
	[SettingPropertyBool("投掷武器 — 禁用近战", Order = 3, RequireRestart = false, HintText = "士兵无法将投掷武器（斧/标枪/飞刀）切换到近战模式。（玩家不受影响）")]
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
	[SettingPropertyBool("双手武器优先", Order = 4, RequireRestart = false, HintText = "敌人约 5 米外时保持单手/投掷配盾防御；停止射击时优先投掷/单手配盾，近身后再切双手武器攻击。（骑兵除外）")]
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
	[SettingPropertyBool("强制避用纯戳刺长杆", Order = 5, RequireRestart = false, HintText = "开启后，步兵在有可挥砍武器时会尽量不用纯戳刺长杆；关闭后保留遇骑兵用长杆、遇步兵换挥砍的自动切换。（骑兵除外）")]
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
	[SettingPropertyBool("蹲伏控制", Order = 13, RequireRestart = false, HintText = "允许使用编队蹲伏快捷键。关闭后不再对任何士兵应用蹲伏状态。")]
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
