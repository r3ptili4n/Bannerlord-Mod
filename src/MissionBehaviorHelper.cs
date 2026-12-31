using System;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SoldierBehaviorTweaks;

internal static class MissionBehaviorHelper
{
	private static int _lastConflictCheckFrame;

	private static bool _lastConflictResult;

	private static bool _conflictCheckedThisFrame
	{
		get
		{
			int tickCount = Environment.TickCount;
			if (tickCount == _lastConflictCheckFrame)
			{
				return true;
			}
			_lastConflictCheckFrame = tickCount;
			return false;
		}
	}

	public static bool IsConflictModActive(Mission mission)
	{
		if (!_conflictCheckedThisFrame)
		{
			_lastConflictResult = ScanForConflictMods(mission);
			_lastConflictCheckFrame = Environment.TickCount;
		}
		return _lastConflictResult;
	}

	public static bool IsStablePlayerControlledFormation(Formation formation)
	{
		if (formation != null && formation.CountOfUnits > 0 && formation.Captain != null)
		{
			return !formation.IsAIControlled;
		}
		return false;
	}

	public static bool IsPlayerSideFormationDelegated(Formation formation)
	{
		if (formation == null || formation.CountOfUnits <= 0)
		{
			return false;
		}
		Team team = formation.Team;
		if (team == null)
		{
			return false;
		}
		if (!team.IsPlayerTeam && !team.IsPlayerAlly)
		{
			return false;
		}
		if (!formation.IsAIControlled)
		{
			return formation.Captain == null;
		}
		return true;
	}

	private static bool ScanForConflictMods(Mission mission)
	{
		try
		{
			foreach (MissionBehavior missionBehavior in mission.MissionBehaviors)
			{
				string text = ((object)missionBehavior).GetType().FullName ?? "";
				if (text.StartsWith("RBM.") || text.StartsWith("RBMAI."))
				{
					return true;
				}
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] IsConflictModActive error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
		return false;
	}
}
