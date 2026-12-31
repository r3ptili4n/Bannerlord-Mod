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
		mission.AddMissionBehavior(new AgentMarkingSystem());
		mission.AddMissionBehavior(new BannerBearerDefenseGuard());
		mission.AddMissionBehavior(new BannerPickupBehavior());
		mission.AddMissionBehavior(new AutoMeleeWeaponSwitch());
		// Keep the listener alive so MCM can enable crouching during this battle.
		mission.AddMissionBehavior(new CrouchToggleBehavior());
		mission.AddMissionBehavior(new SiegeOptimizationBehavior());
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
