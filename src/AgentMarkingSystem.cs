using System;
using System.Collections.Generic;
using MCM.Abstractions.Base.Global;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SoldierBehaviorTweaks;

public class AgentMarkingSystem : MissionBehavior
{
	private const int MarkBatchSize = 48;
	private readonly PeriodicCheck _refresh = new(2f, 12f);
	private readonly List<Agent> _pending = new();
	private int _cursor;
	private BannerBearerLogic? _subscribedBannerLogic;

	[Flags]
	private enum WeaponTraits
	{
		None = 0, Shield = 1, TwoHanded = 2, Throwing = 4, OneHanded = 8,
		Ranged = 16, ThrustOnly = 32
	}

	internal BattleTiming? Timing { get; set; }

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
			using var sample = Timing?.Measure(BattleWork.Spawn);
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
		Timing?.Advance(dt);
		Mission mission = base.Mission;
		if (mission == null || !mission.IsLoadingFinished || !mission.IsDeploymentFinished ||
			mission.IsMissionEnding || mission.MissionEnded || dt <= 0f)
			return;

		EnsureBannerLogicEvents(mission);
		bool due = _refresh.Due(dt);
		if (_pending.Count == 0 && !due)
			return;

		using var sample = Timing?.Measure(BattleWork.Marks);
		try
		{
			if (_pending.Count == 0)
			{
				// Preserve live indexes for other behaviors while the snapshot is refreshed.
				_pending.AddRange(mission.Agents);
				_cursor = 0;
				RefreshBannerBearerFormations(mission);
			}

			int end = BatchEnd(_pending.Count, _cursor);
			while (_cursor < end)
			{
				var agent = _pending[_cursor++];
				// The native index can be reused between frames. Do not touch a deleted agent.
				if (!ReferenceEquals(mission.FindAgentWithIndex(agent.Index), agent) || !agent.IsActive())
				{
					Untrack(agent);
					continue;
				}
				TrackAgent(agent);
			}
			if (_cursor == _pending.Count)
			{
				_pending.Clear();
				if (DiagnosticLog.CanWrite)
					DiagnosticLog.Write("MARK_SCAN", $"scanned={_cursor} active={ActiveAgentsByIndex.Count} weaponRelevant={WeaponRelevantAgentIndices.Count} twoHandedShield={TwoHandedShieldAgentIndices.Count} cavalry={CavalryAgentIndices.Count} bannerFormations={BannerBearerFormations.Count}");
			}
		}
		catch (Exception ex)
		{
			DiagnosticLog.Exception("MARK_SCAN", ex);
		}
	}

	internal static int BatchEnd(int count, int cursor) => Math.Min(count, cursor + MarkBatchSize);

	private void TrackAgent(Agent agent)
	{
		if (agent == null || !agent.IsActive())
		{
			return;
		}
		ActiveAgentsByIndex[agent.Index] = agent;
		if (!agent.IsAIControlled || agent.IsMainAgent || !agent.IsHuman)
		{
			WeaponRelevantAgentIndices.Remove(agent.Index);
			TwoHandedShieldAgentIndices.Remove(agent.Index);
			CavalryAgentIndices.Remove(agent.Index);
			return;
		}
		bool mounted = agent.HasMount;
		if (mounted)
			CavalryAgentIndices.Add(agent.Index);
		else
			CavalryAgentIndices.Remove(agent.Index);

		InspectEquipment(agent.Equipment, out bool relevant, out bool hasKit);
		if (relevant)
			WeaponRelevantAgentIndices.Add(agent.Index);
		else
			WeaponRelevantAgentIndices.Remove(agent.Index);

		bool candidate = !mounted && hasKit;
		bool changed = candidate ? TwoHandedShieldAgentIndices.Add(agent.Index) : TwoHandedShieldAgentIndices.Remove(agent.Index);
		if (changed && DiagnosticLog.CanWrite)
			DiagnosticLog.AgentEvent("MARK_TARGET", base.Mission, agent, candidate ? "two-handed-shield target added" : "two-handed-shield target removed");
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

	private static void InspectEquipment(MissionEquipment? equipment, out bool relevant, out bool hasKit)
	{
		WeaponTraits traits = WeaponTraits.None;
		bool sidearm = false;
		if (equipment != null)
		{
			for (var slot = EquipmentIndex.Weapon0; slot <= EquipmentIndex.Weapon3; slot++)
			{
				var weapon = equipment[slot];
				// IsEmpty reads CurrentUsageItem. Guard the index before that can happen.
				if (weapon.Item == null || (uint)weapon.CurrentUsageIndex >= (uint)weapon.WeaponsCount)
					continue;
				var item = Classify(weapon);
				traits |= item;
				if ((item & (WeaponTraits.Shield | WeaponTraits.Ranged)) == 0 &&
					(item & (WeaponTraits.OneHanded | WeaponTraits.Throwing)) != 0)
					sidearm = true;
			}
		}
		relevant = (traits & (WeaponTraits.Throwing | WeaponTraits.TwoHanded | WeaponTraits.ThrustOnly)) != 0;
		const WeaponTraits required = WeaponTraits.TwoHanded | WeaponTraits.Shield;
		hasKit = sidearm && (traits & required) == required;
	}

	// Called only for populated equipment slots. Each usage contributes to both indexes.
	private static WeaponTraits Classify(MissionWeapon weapon)
	{
		var result = WeaponTraits.None;
		bool polearm = false, canSwing = false;
		int count = weapon.WeaponsCount;
		for (int i = 0; i < count; i++)
		{
			var usage = weapon.GetWeaponComponentDataForUsage(i);
			if (usage == null)
				continue;
			var kind = usage.WeaponClass;
			result |= kind switch
			{
				WeaponClass.SmallShield or WeaponClass.LargeShield => WeaponTraits.Shield,
				WeaponClass.TwoHandedSword or WeaponClass.TwoHandedAxe => WeaponTraits.TwoHanded,
				WeaponClass.ThrowingAxe or WeaponClass.Javelin or WeaponClass.ThrowingKnife => WeaponTraits.Throwing,
				WeaponClass.OneHandedSword or WeaponClass.OneHandedAxe or WeaponClass.Mace or
					WeaponClass.OneHandedPolearm => WeaponTraits.OneHanded,
				WeaponClass.Bow or WeaponClass.Crossbow => WeaponTraits.Ranged,
				_ => WeaponTraits.None
			};
			if (kind is WeaponClass.OneHandedPolearm or WeaponClass.TwoHandedPolearm)
			{
				polearm = true;
				canSwing |= usage.SwingDamage > 0;
			}
		}
		return polearm && !canSwing ? result | WeaponTraits.ThrustOnly : result;
	}

	internal static bool IsThrustOnlyPolearm(MissionWeapon weapon)
		=> (Classify(weapon) & WeaponTraits.ThrustOnly) != 0;

	protected override void OnEndMission()
	{
		Timing?.Flush();
		base.OnEndMission();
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
		_pending.Clear();
		Timing?.Flush();
		base.OnRemoveBehavior();
	}
}
