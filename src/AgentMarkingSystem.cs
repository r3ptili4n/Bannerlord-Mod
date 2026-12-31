using System;
using System.Collections.Generic;
using MCM.Abstractions.Base.Global;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SoldierBehaviorTweaks;

public class AgentMarkingSystem : MissionBehavior
{
	private float _scanTimer;

	private bool _initialized;

	private int _cleanupCounter;

	private BannerBearerLogic? _subscribedBannerLogic;

	private const float InitialDelay = 2f;

	private const float RefreshInterval = 12f;

	private static readonly HashSet<WeaponClass> ThrowClasses = new HashSet<WeaponClass>
	{
		WeaponClass.ThrowingAxe,
		WeaponClass.Javelin,
		WeaponClass.ThrowingKnife
	};

	private static readonly HashSet<WeaponClass> TwoHandedClasses = new HashSet<WeaponClass>
	{
		WeaponClass.TwoHandedSword,
		WeaponClass.TwoHandedAxe
	};

	private static readonly HashSet<WeaponClass> OneHandedClasses = new HashSet<WeaponClass>
	{
		WeaponClass.OneHandedSword,
		WeaponClass.OneHandedAxe,
		WeaponClass.Mace,
		WeaponClass.OneHandedPolearm
	};

	private static readonly HashSet<WeaponClass> ShieldClasses = new HashSet<WeaponClass>
	{
		WeaponClass.SmallShield,
		WeaponClass.LargeShield
	};

	private static readonly HashSet<WeaponClass> RangedClasses = new HashSet<WeaponClass>
	{
		WeaponClass.Bow,
		WeaponClass.Crossbow
	};

	public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;

	public Dictionary<int, Agent> ActiveAgentsByIndex { get; } = new Dictionary<int, Agent>();

	public HashSet<int> WeaponRelevantAgentIndices { get; } = new HashSet<int>();

	public HashSet<int> TwoHandedShieldAgentIndices { get; } = new HashSet<int>();

	public HashSet<int> CavalryAgentIndices { get; } = new HashSet<int>();

	public HashSet<Formation> BannerBearerFormations { get; } = new HashSet<Formation>();

	public override void OnAgentBuild(Agent agent, Banner banner)
	{
		try
		{
			TrackAgent(agent);
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] OnAgentBuild track error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Exception("MARK_BUILD", ex);
		}
	}

	private void Untrack(Agent agent)
	{
		int index = agent.Index;
		// A delayed delete from a previous occupant must not erase a reinforcement's marks.
		if (!ActiveAgentsByIndex.TryGetValue(index, out var marked) || !ReferenceEquals(marked, agent))
			return;
		ActiveAgentsByIndex.Remove(index);
		WeaponRelevantAgentIndices.Remove(index);
		TwoHandedShieldAgentIndices.Remove(index);
		CavalryAgentIndices.Remove(index);
	}

	public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
	{
		Untrack(affectedAgent);
		base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
	}

	public override void OnAgentDeleted(Agent affectedAgent)
	{
		Untrack(affectedAgent);
		base.OnAgentDeleted(affectedAgent);
	}

	public override void OnMissionTick(float dt)
	{
		Mission mission = base.Mission;
		if (mission == null || !mission.IsLoadingFinished || !mission.IsDeploymentFinished)
		{
			return;
		}
		if (!_initialized)
		{
			_scanTimer += dt;
			if (!(_scanTimer < 2f))
			{
				FullScan(mission);
				EnsureBannerLogicEvents(mission);
				_initialized = true;
				_scanTimer = 0f;
			}
		}
		else
		{
			EnsureBannerLogicEvents(mission);
			_scanTimer -= dt;
			if (!(_scanTimer > 0f))
			{
				_scanTimer = 12f;
				IncrementalScan(mission);
			}
		}
	}

	private void FullScan(Mission mission)
	{
		try
		{
			ActiveAgentsByIndex.Clear();
			WeaponRelevantAgentIndices.Clear();
			TwoHandedShieldAgentIndices.Clear();
			CavalryAgentIndices.Clear();
			BannerBearerFormations.Clear();
			foreach (Agent item in (List<Agent>)(object)mission.Agents)
			{
				TrackAgent(item);
			}
			RefreshBannerBearerFormations(mission);
			if (DiagnosticLog.CanWrite)
				DiagnosticLog.Write("MARK_SCAN", "full active=" + ActiveAgentsByIndex.Count + " weaponRelevant=" + WeaponRelevantAgentIndices.Count + " twoHandedShield=" + TwoHandedShieldAgentIndices.Count + " cavalry=" + CavalryAgentIndices.Count + " bannerFormations=" + BannerBearerFormations.Count);
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] FullScan error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Exception("MARK_SCAN", ex);
		}
	}

	private void IncrementalScan(Mission mission)
	{
		try
		{
			foreach (Agent item in (List<Agent>)(object)mission.Agents)
			{
				TrackAgent(item);
			}
			RefreshBannerBearerFormations(mission);
			_cleanupCounter++;
			if (_cleanupCounter % 2 == 0)
			{
				CleanDeadAgents(mission);
			}
			if (DiagnosticLog.CanWrite)
				DiagnosticLog.Write("MARK_SCAN", "incremental active=" + ActiveAgentsByIndex.Count + " weaponRelevant=" + WeaponRelevantAgentIndices.Count + " twoHandedShield=" + TwoHandedShieldAgentIndices.Count + " cavalry=" + CavalryAgentIndices.Count + " bannerFormations=" + BannerBearerFormations.Count);
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] IncrementalScan error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Exception("MARK_SCAN", ex);
		}
	}

	private void TrackAgent(Agent agent)
	{
		if (agent == null || !agent.IsActive())
		{
			return;
		}
		ActiveAgentsByIndex[agent.Index] = agent;
		if (!agent.IsAIControlled || agent.IsMainAgent)
		{
			return;
		}
		if (agent.HasMount)
		{
			CavalryAgentIndices.Add(agent.Index);
			TwoHandedShieldAgentIndices.Remove(agent.Index);
		}
		else
		{
			CavalryAgentIndices.Remove(agent.Index);
		}
		if (HasRelevantWeapons(agent))
		{
			WeaponRelevantAgentIndices.Add(agent.Index);
		}
		else
		{
			WeaponRelevantAgentIndices.Remove(agent.Index);
		}
		bool flag = TwoHandedShieldAgentIndices.Contains(agent.Index);
		if (!agent.HasMount && HasTwoHandedShieldKit(agent))
		{
			TwoHandedShieldAgentIndices.Add(agent.Index);
			if (!flag)
			{
				DiagnosticLog.AgentEvent("MARK_TARGET", base.Mission, agent, "two-handed-shield target added");
			}
		}
		else
		{
			TwoHandedShieldAgentIndices.Remove(agent.Index);
			if (flag)
			{
				DiagnosticLog.AgentEvent("MARK_TARGET", base.Mission, agent, "two-handed-shield target removed");
			}
		}
	}

	private void CleanDeadAgents(Mission mission)
	{
		try
		{
			WeaponRelevantAgentIndices.RemoveWhere((int idx) =>
			{
				Agent val = mission.FindAgentWithIndex(idx);
				return val == null || !val.IsActive();
			});
			TwoHandedShieldAgentIndices.RemoveWhere((int idx) =>
			{
				Agent val = mission.FindAgentWithIndex(idx);
				return val == null || !val.IsActive() || val.HasMount || !val.IsAIControlled || val.IsMainAgent;
			});
			CavalryAgentIndices.RemoveWhere((int idx) =>
			{
				Agent val = mission.FindAgentWithIndex(idx);
				return val == null || !val.IsActive() || !val.HasMount;
			});
			List<int> list = new List<int>();
			foreach (KeyValuePair<int, Agent> item in ActiveAgentsByIndex)
			{
				Agent value = item.Value;
				if (value == null || !value.IsActive())
				{
					list.Add(item.Key);
				}
			}
			foreach (int item2 in list)
			{
				ActiveAgentsByIndex.Remove(item2);
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] CleanDeadAgents error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Exception("MARK_CLEAN", ex);
		}
	}

	private void RefreshBannerBearerFormations(Mission mission)
	{
		try
		{
			BannerBearerFormations.Clear();
			SoldierBehaviorTweaksSettings? instance = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
			if (instance == null || !instance.EnableBannerBearerDefense)
			{
				return;
			}
			BannerBearerLogic missionBehavior = mission.GetMissionBehavior<BannerBearerLogic>();
			if (missionBehavior == null)
			{
				return;
			}
			foreach (Team item in (List<Team>)(object)mission.Teams)
			{
				if (item == null || (instance.FriendOnlyBannerBearer && !item.IsPlayerAlly))
				{
					continue;
				}
				foreach (Formation item2 in (List<Formation>)(object)item.FormationsIncludingSpecialAndEmpty)
				{
					if (item2 != null && item2.CountOfUnits > 0)
					{
						List<Agent> formationBannerBearers = missionBehavior.GetFormationBannerBearers(item2);
						if (formationBannerBearers != null && formationBannerBearers.Count > 0)
						{
							BannerBearerFormations.Add(item2);
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] RefreshBannerBearerFormations error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Exception("MARK_BANNER", ex);
		}
	}

	public void QueueBannerRefresh(Formation? formation)
	{
		Mission mission = base.Mission;
		if (mission != null && formation != null)
		{
			RefreshBannerBearerFormations(mission);
		}
	}

	private void EnsureBannerLogicEvents(Mission mission)
	{
		BannerBearerLogic missionBehavior = mission.GetMissionBehavior<BannerBearerLogic>();
		if (missionBehavior != null && _subscribedBannerLogic != missionBehavior)
		{
			if (_subscribedBannerLogic != null)
			{
				_subscribedBannerLogic.OnBannerBearersUpdated -= QueueBannerRefresh;
				_subscribedBannerLogic.OnBannerBearerAgentUpdated -= OnBannerBearerAgentUpdated;
			}
			_subscribedBannerLogic = missionBehavior;
			missionBehavior.OnBannerBearersUpdated += QueueBannerRefresh;
			missionBehavior.OnBannerBearerAgentUpdated += OnBannerBearerAgentUpdated;
		}
	}

	private void OnBannerBearerAgentUpdated(Agent agent, bool willBecomeBannerBearer)
	{
		if (agent != null)
		{
			QueueBannerRefresh(agent.Formation);
		}
	}

	private static bool HasRelevantWeapons(Agent agent)
	{
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Invalid comparison between Unknown and I4
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			MissionEquipment equipment = agent.Equipment;
			if (equipment == null)
			{
				return false;
			}
			for (EquipmentIndex val = EquipmentIndex.Weapon0; (int)val <= 3; val = (EquipmentIndex)(val + 1))
			{
				MissionWeapon weapon = equipment[val];
				if (!weapon.IsEmpty)
				{
					if (HasAnyUsageClass(weapon, ThrowClasses))
					{
						return true;
					}
					if (HasAnyUsageClass(weapon, TwoHandedClasses))
					{
						return true;
					}
					if (IsThrustOnlyPolearm(weapon))
					{
						return true;
					}
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private static bool HasTwoHandedShieldKit(Agent agent)
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_008c: Invalid comparison between Unknown and I4
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			MissionEquipment equipment = agent.Equipment;
			if (equipment == null)
			{
				return false;
			}
			bool flag = false;
			bool flag2 = false;
			bool flag3 = false;
			for (EquipmentIndex val = EquipmentIndex.Weapon0; (int)val <= 3; val = (EquipmentIndex)(val + 1))
			{
				MissionWeapon weapon = equipment[val];
				if (!weapon.IsEmpty)
				{
					bool flag4 = HasAnyUsageClass(weapon, ShieldClasses);
					bool flag5 = HasAnyUsageClass(weapon, RangedClasses);
					if (HasAnyUsageClass(weapon, TwoHandedClasses))
					{
						flag = true;
					}
					if (flag4)
					{
						flag2 = true;
					}
					if (!flag4 && !flag5 && (HasAnyUsageClass(weapon, OneHandedClasses) || HasAnyUsageClass(weapon, ThrowClasses)))
					{
						flag3 = true;
					}
				}
			}
			return flag & flag2 & flag3;
		}
		catch
		{
			return false;
		}
	}

	private static bool HasAnyUsageClass(MissionWeapon weapon, HashSet<WeaponClass> classes)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		foreach (WeaponClass @class in classes)
		{
			if (weapon.HasAnyUsageWithWeaponClass(@class))
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsThrustOnlyPolearm(MissionWeapon weapon)
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Invalid comparison between Unknown and I4
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Invalid comparison between Unknown and I4
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Invalid comparison between Unknown and I4
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Invalid comparison between Unknown and I4
		try
		{
			bool flag = false;
			bool flag2 = false;
			WeaponComponentData weaponComponentDataForUsage = weapon.GetWeaponComponentDataForUsage(0);
			if (weaponComponentDataForUsage != null && (weaponComponentDataForUsage.WeaponClass == WeaponClass.TwoHandedPolearm || weaponComponentDataForUsage.WeaponClass == WeaponClass.OneHandedPolearm))
			{
				flag = true;
				if (weaponComponentDataForUsage.SwingDamage > 0)
				{
					flag2 = true;
				}
			}
			try
			{
				WeaponComponentData weaponComponentDataForUsage2 = weapon.GetWeaponComponentDataForUsage(1);
				if (weaponComponentDataForUsage2 != null && (weaponComponentDataForUsage2.WeaponClass == WeaponClass.TwoHandedPolearm || weaponComponentDataForUsage2.WeaponClass == WeaponClass.OneHandedPolearm))
				{
					flag = true;
					if (weaponComponentDataForUsage2.SwingDamage > 0)
					{
						flag2 = true;
					}
				}
			}
			catch
			{
			}
			return flag && !flag2;
		}
		catch
		{
			return false;
		}
	}

	public override void OnRemoveBehavior()
	{
		if (_subscribedBannerLogic != null)
		{
			_subscribedBannerLogic.OnBannerBearersUpdated -= QueueBannerRefresh;
			_subscribedBannerLogic.OnBannerBearerAgentUpdated -= OnBannerBearerAgentUpdated;
			_subscribedBannerLogic = null;
		}
		ActiveAgentsByIndex.Clear();
		WeaponRelevantAgentIndices.Clear();
		TwoHandedShieldAgentIndices.Clear();
		CavalryAgentIndices.Clear();
		BannerBearerFormations.Clear();
		_initialized = false;
		base.OnRemoveBehavior();
	}
}
