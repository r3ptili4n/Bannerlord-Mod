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
		if (IsCrouchToggleEnabled())
		{
			mission.AddMissionBehavior(new CrouchToggleBehavior());
		}
		else
		{
			Debug.Print("[SoldierBehaviorTweaks] CrouchToggleBehavior disabled by setting", 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Write("SUBMODULE", "CrouchToggleBehavior disabled by setting");
		}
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

	private static bool IsCrouchToggleEnabled()
	{
		return Settings?.EnableCrouchToggle ?? true;
	}
}
