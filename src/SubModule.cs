using MCM.Abstractions.Base.Global;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SoldierBehaviorTweaks;

public class SubModule : MBSubModuleBase
{
	protected override void OnSubModuleLoad()
	{
		base.OnSubModuleLoad();
		Debug.Print("[SoldierBehaviorTweaks] loaded", 0, (DebugColor)12, 17592186044416uL);
		DiagnosticLog.Write("SUBMODULE", "loaded");
	}

	public override void OnGameInitializationFinished(Game game)
	{
		base.OnGameInitializationFinished(game);
		if (IsCrouchedCapsuleTweakerEnabled())
		{
			CrouchedCapsuleTweaker.TryApply("game-initialized");
		}
	}

	public override void OnBeforeMissionBehaviorInitialize(Mission mission)
	{
		base.OnBeforeMissionBehaviorInitialize(mission);
		if (IsCrouchedCapsuleTweakerEnabled())
		{
			CrouchedCapsuleTweaker.TryApply("before-mission-behaviors");
		}
	}

	public override void OnMissionBehaviorInitialize(Mission mission)
	{
		base.OnMissionBehaviorInitialize(mission);
		DiagnosticLog.StartMission(mission, "OnMissionBehaviorInitialize");
		var timing = new BattleTiming(Settings?.EnablePerformanceStats == true);
		mission.AddMissionBehavior(new AgentMarkingSystem { Timing = timing });
		mission.AddMissionBehavior(new BannerBearerDefenseGuard { Timing = timing });
		mission.AddMissionBehavior(new BannerPickupBehavior { Timing = timing });
		mission.AddMissionBehavior(new AutoMeleeWeaponSwitch { Timing = timing });
		// Keep the listener alive so MCM can enable crouching during this battle.
		mission.AddMissionBehavior(new CrouchToggleBehavior { Timing = timing });
		mission.AddMissionBehavior(new SiegeOptimizationBehavior { Timing = timing });
	}

	private static SoldierBehaviorTweaksSettings? Settings
	{
		get
		{
			try
			{
				return GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
			}
			catch
			{
				return null;
			}
		}
	}

	private static bool IsCrouchedCapsuleTweakerEnabled()
	{
		return Settings?.EnableCrouchedCapsuleTweaker ?? true;
	}
}
