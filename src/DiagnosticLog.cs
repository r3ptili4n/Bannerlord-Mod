using System;
using System.IO;
using System.Text;
using MCM.Abstractions.Base.Global;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SoldierBehaviorTweaks;

internal static class DiagnosticLog
{
	private static readonly object SyncRoot = new object();

	private static string _filePath = string.Empty;

	private static bool _writeFailed;

	private static int _missionSerial;

	public static string FilePath => _filePath;

	public static bool CanWrite => !_writeFailed && IsEnabled;

	public static bool IsEnabled
	{
		get
		{
			try
			{
				return GlobalSettings<SoldierBehaviorTweaksSettings>.Instance?.EnableDiagnosticLogging ?? false;
			}
			catch
			{
				return false;
			}
		}
	}

	public static void StartMission(Mission mission, string reason)
	{
		if (!IsEnabled)
		{
			return;
		}
		lock (SyncRoot)
		{
			_missionSerial++;
			_writeFailed = false;
			Write("MISSION", "start#" + _missionSerial + " reason=" + reason + " mission=" + DescribeMission(mission));
		}
	}

	public static void Write(string category, string message)
	{
		if (CanWrite)
			Append(category, message);
	}

	internal static void WritePerformance(string message)
	{
		if (!_writeFailed)
			Append("PERF", message);
	}

	private static void Append(string category, string message)
	{
		lock (SyncRoot)
		{
			try
			{
				EnsureFilePath();
				WriteLineUnsafe(category, message);
			}
			catch (Exception ex)
			{
				_writeFailed = true;
				Debug.Print("[SoldierBehaviorTweaks] DiagnosticLog write failed: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			}
		}
	}

	public static void Exception(string category, Exception ex)
	{
		if (ex != null && CanWrite)
		{
			Write(category, "EXCEPTION " + ex.GetType().Name + ": " + Flatten(ex.ToString()));
		}
	}

	public static void AgentEvent(string category, Mission mission, Agent agent, string message)
	{
		if (!CanWrite)
		{
			return;
		}
		Write(category, message + " | " + DescribeAgent(mission, agent));
	}

	public static string DescribeAgent(Mission mission, Agent agent)
	{
		//IL_0096: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		if (agent == null)
		{
			return "agent=null";
		}
		StringBuilder stringBuilder = new StringBuilder(256);
		stringBuilder.Append("agent=").Append(agent.Index);
		stringBuilder.Append(" active=").Append(SafeBool(() => agent.IsActive()));
		stringBuilder.Append(" ai=").Append(agent.IsAIControlled);
		stringBuilder.Append(" main=").Append(DescribeSlot(agent, agent.GetPrimaryWieldedItemIndex()));
		stringBuilder.Append(" off=").Append(DescribeSlot(agent, agent.GetOffhandWieldedItemIndex()));
		stringBuilder.Append(" team=").Append(DescribeTeam(agent));
		stringBuilder.Append(" formation=").Append(DescribeFormation(agent));
		stringBuilder.Append(" firing=").Append(DescribeFiringOrder(agent));
		stringBuilder.Append(" target=").Append(DescribeTarget(agent));
		stringBuilder.Append(" enemies5m=").Append(CountNearbyEnemies(mission, agent, 5f));
		stringBuilder.Append(" enemies6_5m=").Append(CountNearbyEnemies(mission, agent, 6.5f));
		stringBuilder.Append(" meleeFavor=").Append(DescribeMeleeFavor(agent));
		return stringBuilder.ToString();
	}

	public static string DescribeSlot(Agent agent, EquipmentIndex slot)
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		if (agent == null)
		{
			return ((object)slot/*cast due to constrained. prefix*/).ToString() + ":agent-null";
		}
		try
		{
			MissionEquipment equipment = agent.Equipment;
			if (equipment == null || !TryGetWeapon(equipment, slot, out var weapon))
			{
				return ((object)slot/*cast due to constrained. prefix*/).ToString() + ":empty";
			}
			return ((object)slot/*cast due to constrained. prefix*/).ToString() + ":" + DescribeWeapon(weapon);
		}
		catch (Exception ex)
		{
			return ((object)slot/*cast due to constrained. prefix*/).ToString() + ":slot-error(" + ex.GetType().Name + ")";
		}
	}

	public static string DescribeWeapon(MissionWeapon weapon)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if (!IsWeaponPresent(weapon))
			{
				return "empty";
			}
			string text = ((weapon.Item != null) ? ((MBObjectBase)weapon.Item).StringId : "no-item");
			int currentUsageIndex = weapon.CurrentUsageIndex;
			int usageCountSafe = GetUsageCountSafe(weapon);
			StringBuilder stringBuilder = new StringBuilder();
			for (int i = 0; i < usageCountSafe; i++)
			{
				WeaponComponentData? usageSafe = GetUsageSafe(weapon, i);
				if (usageSafe != null)
				{
					if (stringBuilder.Length > 0)
					{
						stringBuilder.Append(',');
					}
					if (i == currentUsageIndex)
					{
						stringBuilder.Append('*');
					}
					stringBuilder.Append(i).Append(':').Append(usageSafe.WeaponClass);
				}
			}
			return text + " cur=" + currentUsageIndex + " count=" + usageCountSafe + " classes=[" + stringBuilder?.ToString() + "]";
		}
		catch (Exception ex)
		{
			return "weapon-error(" + ex.GetType().Name + ")";
		}
	}

	private static string GetLogDirectory()
	{
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		if (string.IsNullOrEmpty(local))
		{
			throw new DirectoryNotFoundException("Local application data folder is unavailable.");
		}
		return Path.Combine(local, "SoldierBehaviorTweaks", "Logs");
	}

	private static void EnsureFilePath()
	{
		if (!string.IsNullOrEmpty(_filePath))
		{
			return;
		}
		try
		{
			string directory = GetLogDirectory();
			Directory.CreateDirectory(directory);
			_filePath = Path.Combine(directory, "SoldierBehaviorTweaks_Diagnostic_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
			File.AppendAllText(_filePath, "# SoldierBehaviorTweaks diagnostic log" + Environment.NewLine + "# Created=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + Environment.NewLine, Encoding.UTF8);
			Debug.Print("[SoldierBehaviorTweaks] Diagnostic log: " + _filePath, 0, (DebugColor)12, 17592186044416uL);
		}
		catch (Exception ex)
		{
			_writeFailed = true;
			Debug.Print("[SoldierBehaviorTweaks] DiagnosticLog init failed: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	private static void WriteLineUnsafe(string category, string message)
	{
		if (!_writeFailed)
		{
			File.AppendAllText(_filePath, DateTime.Now.ToString("HH:mm:ss.fff") + " | " + category + " | " + message + Environment.NewLine, Encoding.UTF8);
		}
	}

	private static string DescribeMission(Mission mission)
	{
		if (mission == null)
		{
			return "null";
		}
		try
		{
			return "time=" + mission.CurrentTime.ToString("0.00") + " ended=" + mission.MissionEnded + " loadingFinished=" + mission.IsLoadingFinished + " deploymentFinished=" + mission.IsDeploymentFinished;
		}
		catch (Exception ex)
		{
			return "mission-error(" + ex.GetType().Name + ")";
		}
	}

	private static string DescribeTeam(Agent agent)
	{
		try
		{
			if (agent.Team == null)
			{
				return "none";
			}
			if (agent.Team.IsPlayerTeam)
			{
				return "player";
			}
			if (agent.Team.IsPlayerAlly)
			{
				return "ally";
			}
			return "other";
		}
		catch (Exception ex)
		{
			return "team-error(" + ex.GetType().Name + ")";
		}
	}

	private static string DescribeFormation(Agent agent)
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Formation formation = agent.Formation;
			if (formation == null)
			{
				return "none";
			}
			return ((object)formation.PhysicalClass/*cast due to constrained. prefix*/).ToString() + "/count=" + formation.CountOfUnits;
		}
		catch (Exception ex)
		{
			return "formation-error(" + ex.GetType().Name + ")";
		}
	}

	private static string DescribeFiringOrder(Agent agent)
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Formation formation = agent.Formation;
			string result;
			if (formation == null)
			{
				result = "none";
			}
			else
			{
				RangedWeaponUsageOrderEnum orderEnum = formation.FiringOrder.OrderEnum;
				result = ((object)orderEnum/*cast due to constrained. prefix*/).ToString();
			}
			return result;
		}
		catch (Exception ex)
		{
			return "firing-error(" + ex.GetType().Name + ")";
		}
	}

	private static string DescribeTarget(Agent agent)
	{
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Agent targetAgent = agent.GetTargetAgent();
			if (targetAgent == null || !targetAgent.IsActive())
			{
				return "none";
			}
			Vec3 position = agent.Position;
			float num = position.Distance(targetAgent.Position);
			string text = (targetAgent.HasMount ? "mounted" : "foot");
			return targetAgent.Index + "/" + text + "/dist=" + num.ToString("0.00");
		}
		catch (Exception ex)
		{
			return "target-error(" + ex.GetType().Name + ")";
		}
	}

	private static string CountNearbyEnemies(Mission mission, Agent agent, float range)
	{
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if (mission == null || agent == null || agent.Team == null)
			{
				return "n/a";
			}
			Team team = agent.Team;
			Vec3 position = agent.Position;
			return mission.GetNearbyEnemyAgentCount(team, position.AsVec2, range).ToString();
		}
		catch (Exception ex)
		{
			return "enemy-count-error(" + ex.GetType().Name + ")";
		}
	}

	private static string DescribeMeleeFavor(Agent agent)
	{
		try
		{
			AgentDrivenProperties agentDrivenProperties = agent.AgentDrivenProperties;
			return (agentDrivenProperties != null) ? agentDrivenProperties.AiWeaponFavorMultiplierMelee.ToString("0.000") : "n/a";
		}
		catch (Exception ex)
		{
			return "melee-favor-error(" + ex.GetType().Name + ")";
		}
	}

	private static bool SafeBool(Func<bool> getter)
	{
		try
		{
			return getter();
		}
		catch
		{
			return false;
		}
	}

	private static string Flatten(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}
		return text.Replace("\r", " ").Replace("\n", " | ");
	}

	private static bool TryGetWeapon(MissionEquipment equipment, EquipmentIndex slot, out MissionWeapon weapon)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Invalid comparison between Unknown and I4
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Invalid comparison between Unknown and I4
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		weapon = MissionWeapon.Invalid;
		if (equipment == null || (int)slot < 0 || (int)slot > 3)
		{
			return false;
		}
		try
		{
			weapon = equipment[slot];
			return IsWeaponPresent(weapon);
		}
		catch
		{
			weapon = MissionWeapon.Invalid;
			return false;
		}
	}

	private static bool IsWeaponPresent(MissionWeapon weapon)
	{
		try
		{
			return weapon.Item != null && weapon.WeaponsCount > 0;
		}
		catch
		{
			return false;
		}
	}

	private static int GetUsageCountSafe(MissionWeapon weapon)
	{
		try
		{
			return (weapon.Item != null) ? weapon.WeaponsCount : 0;
		}
		catch
		{
			return 0;
		}
	}

	private static WeaponComponentData? GetUsageSafe(MissionWeapon weapon, int usageIndex)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		if (usageIndex < 0 || usageIndex >= GetUsageCountSafe(weapon))
		{
			return null;
		}
		try
		{
			return weapon.GetWeaponComponentDataForUsage(usageIndex);
		}
		catch
		{
			return null;
		}
	}
}
