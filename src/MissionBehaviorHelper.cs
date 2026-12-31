using System;
using System.Runtime.CompilerServices;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SoldierBehaviorTweaks;

internal static class MissionBehaviorHelper
{
	// Behaviors can be added after mission initialization. Never share detection across battles.
	private sealed class ConflictCache
	{
		public int Count = -1;
		public float NextScan;
		public bool Detected;
	}

	private static readonly ConditionalWeakTable<Mission, ConflictCache> Conflicts = new();

	internal static ConflictStrategy ResolveStrategy(ConflictStrategy requested, bool detected)
	{
		return detected && (requested == ConflictStrategy.Override || requested == ConflictStrategy.Yield)
			? requested : ConflictStrategy.Default;
	}

	internal static ConflictStrategy Strategy(Mission? mission, SoldierBehaviorTweaksSettings? settings)
	{
		var requested = settings?.ConflictStrategy ?? ConflictStrategy.Default;
		if (mission == null || requested == ConflictStrategy.Default)
			return ConflictStrategy.Default;

		var cache = Conflicts.GetOrCreateValue(mission);
		int count = mission.MissionBehaviors.Count;
		if (count != cache.Count || mission.CurrentTime >= cache.NextScan)
		{
			cache.Detected = ScanForConflictMods(mission);
			cache.Count = count;
			cache.NextScan = mission.CurrentTime + 1f;
		}
		return ResolveStrategy(requested, cache.Detected);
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
				string text = missionBehavior?.GetType().FullName ?? "";
				if (text.StartsWith("RBM.", StringComparison.Ordinal) || text.StartsWith("RBMAI.", StringComparison.Ordinal))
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
