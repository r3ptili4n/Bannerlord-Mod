using System;
using System.Collections.Generic;
using MCM.Abstractions.Base.Global;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SoldierBehaviorTweaks;

public class AutoMeleeWeaponSwitch : MissionBehavior
{
	private readonly PeriodicCheck _weaponCheck = new(0.75f, 0.75f);
	private const int WeaponBatchSize = 128;
	private int _cursor;
	private int _preferenceCount;
	private bool _checkCavalry;

	private const float TwoHandedSwitchRange = 3.5f;

	private const float TwoHandedReleaseRange = 8f;

	private const float CavalryDetectionRange = 5f;

	private bool? _isCombatMission;

	private readonly Dictionary<Agent, float> _suppressedPolearms = new();
	private readonly List<int> _candidates = new();
	private int _nextCandidate;

	private readonly MBList<Agent> _nearbyEnemies = new();

	private readonly Dictionary<Agent, float> _lastSwitchTime = new();

	private readonly Dictionary<Agent, WeaponPreference> _preferences = new();
	private readonly HashSet<int> _changedThisRound = new();

	private const int MaxPreferTwoHandedSwitchesPerRound = 8;

	private const float ThrustPolearmFavorMultiplier = 0f;

	private static readonly HashSet<WeaponClass> ThrowingClasses = new HashSet<WeaponClass>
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

	internal BattleTiming? Timing { get; set; }

	public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;

	private static bool HasAnyUsageClass(MissionWeapon weapon, HashSet<WeaponClass> classes)
	{
		int usageCountSafe = GetUsageCountSafe(weapon);
		for (int i = 0; i < usageCountSafe; i++)
		{
			WeaponComponentData? usageSafe = GetUsageSafe(weapon, i);
			if (usageSafe != null && classes.Contains(usageSafe.WeaponClass))
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsTwoHandedWeapon(MissionWeapon weapon)
	{
		return HasAnyUsageClass(weapon, TwoHandedClasses);
	}

	private static bool IsThrowingWeapon(MissionWeapon weapon)
	{
		return HasAnyUsageClass(weapon, ThrowingClasses);
	}

	private static bool IsRangedWeapon(MissionWeapon weapon)
	{
		return HasAnyUsageClass(weapon, RangedClasses);
	}

	private static bool IsShield(MissionWeapon weapon)
	{
		return HasAnyUsageClass(weapon, ShieldClasses);
	}

	public override void OnAgentBuild(Agent agent, Banner banner)
	{
		if (agent == null || !agent.IsAIControlled || agent.IsMainAgent || agent.HasMount)
		{
			return;
		}
		SoldierBehaviorTweaksSettings? instance = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
		if (instance?.DiscourageThrustPolearm == true &&
			MissionBehaviorHelper.Strategy(Mission, instance) != ConflictStrategy.Yield &&
			(!instance.FriendOnlyDiscourageThrustPolearm || agent.Team?.IsPlayerAlly == true))
		{
			MissionEquipment equipment = agent.Equipment;
			if (equipment != null && HasThrustOnlyPolearm(equipment) && HasBetterThanThrustPolearm(equipment))
			{
				SuppressPolearmSelection(agent);
			}
		}
	}

	public override void OnMissionTick(float dt)
	{
		Mission mission = base.Mission;
		if (mission == null || mission.MissionEnded || mission.IsMissionEnding || !mission.IsLoadingFinished || !IsCombatMission())
		{
			return;
		}
		bool due = _weaponCheck.Due(dt);
		if (dt <= 0f || (!due && _candidates.Count == 0))
			return;

		using var sample = Timing?.Measure(BattleWork.Weapons);
		var instance = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
		var strategy = MissionBehaviorHelper.Strategy(mission, instance);
		if (strategy == ConflictStrategy.Yield || (instance?.PreferTwoHanded != true && instance?.EnableThrowNoMelee == false))
			_preferences.Clear();
		if ((due || strategy == ConflictStrategy.Yield) && _suppressedPolearms.Count > 0)
		{
			try { RestorePolearms(instance, strategy); }
			catch (Exception ex) { DiagnosticLog.Exception("RESTORE_POLEARM", ex); }
		}
		if (strategy == ConflictStrategy.Yield)
		{
			_candidates.Clear();
			_lastSwitchTime.Clear();
			return;
		}

		var marks = mission.GetMissionBehavior<AgentMarkingSystem>();
		if (marks == null)
		{
			_candidates.Clear();
			return;
		}
		try
		{
			// Never restart a slow round mid-snapshot. Both passes share one switch budget.
			if (_candidates.Count == 0)
				BeginRound(marks, instance);
			ProcessBatch(mission, marks, instance, strategy);
		}
		catch (Exception ex)
		{
			DiagnosticLog.Exception("AUTO_TICK", ex);
		}
	}

	private void ProcessBatch(Mission mission, AgentMarkingSystem marks, SoldierBehaviorTweaksSettings? instance,
		ConflictStrategy strategy)
	{
		_checkCavalry = marks.CavalryAgentIndices.Count != 0;
		int end = Math.Min(_candidates.Count, _cursor + WeaponBatchSize);
		while (_cursor < end)
		{
			if (_cursor < _preferenceCount)
			{
				if (instance?.PreferTwoHanded != true || _changedThisRound.Count >= MaxPreferTwoHandedSwitchesPerRound)
				{
					_cursor = _preferenceCount;
					continue;
				}
				_cursor++;
				int index = _candidates[_nextCandidate % _preferenceCount];
				_nextCandidate = (_nextCandidate + 1) % _preferenceCount;
				if (marks.TwoHandedShieldAgentIndices.Contains(index))
					CheckPreference(mission, index, instance, strategy);
			}
			else
			{
				int index = _candidates[_cursor++];
				if (marks.WeaponRelevantAgentIndices.Contains(index))
					CheckOtherWeapon(mission, marks, instance, index);
			}
		}
		if (_cursor >= _candidates.Count)
			_candidates.Clear();
	}

	private void BeginRound(AgentMarkingSystem marks, SoldierBehaviorTweaksSettings? settings)
	{
		_cursor = 0;
		_changedThisRound.Clear();
		if (settings?.PreferTwoHanded == true)
			_candidates.AddRange(marks.TwoHandedShieldAgentIndices);
		_preferenceCount = _candidates.Count;
		if (settings?.EnableThrowNoMelee != false || settings.DiscourageThrustPolearm)
			_candidates.AddRange(marks.WeaponRelevantAgentIndices);
	}

	private void CheckOtherWeapon(Mission mission, AgentMarkingSystem marks,
		SoldierBehaviorTweaksSettings? instance, int index)
	{
		if (_changedThisRound.Contains(index))
			return;
		Agent agent = mission.FindAgentWithIndex(index);
		if (agent == null || !agent.IsActive() || !agent.IsHuman || !agent.IsAIControlled ||
			agent.IsMainAgent || agent.Banner != null || agent.IsUsingGameObject)
			return;

		bool hold = IsHoldingFire(agent);
		_preferences.TryGetValue(agent, out var state);
		state?.ObserveOrder(hold);
		if (state?.WaitingForShield(false, mission.CurrentTime) == true)
			return;
		var equipment = agent.Equipment;
		var slot = agent.GetPrimaryWieldedItemIndex();
		if (equipment == null || !TryGetWeapon(equipment, slot, out var weapon))
			return;
		if (IsThrowingWeapon(weapon) && instance?.EnableThrowNoMelee != false &&
			(instance?.FriendOnlyThrowNoMelee != true || agent.Team?.IsPlayerAlly == true))
		{
			HandleThrowingWeapon(mission, marks, instance, agent, slot, weapon, hold, state);
			return;
		}
		if (instance?.DiscourageThrustPolearm != true || agent.HasMount ||
			(instance.FriendOnlyDiscourageThrustPolearm && agent.Team?.IsPlayerAlly != true) ||
			!HasThrustOnlyPolearm(equipment) || !HasBetterThanThrustPolearm(equipment))
			return;

		SuppressPolearmSelection(agent);
		if (!IsThrustOnlyPolearm(weapon) || (_lastSwitchTime.TryGetValue(agent, out var last) && mission.CurrentTime - last < 3f))
			return;
		var alternate = FindBetterThanThrustPolearm(equipment, slot);
		if (alternate != EquipmentIndex.None && RequestWeapon(agent, alternate))
		{
			SuppressPolearmSelection(agent);
			_lastSwitchTime[agent] = mission.CurrentTime;
			if (DiagnosticLog.CanWrite)
				DiagnosticLog.AgentEvent("POLEARM", mission, agent, $"switched to slot={alternate}");
		}
	}

	private void HandleThrowingWeapon(Mission mission, AgentMarkingSystem marks,
		SoldierBehaviorTweaksSettings? settings, Agent agent, EquipmentIndex slot, MissionWeapon weapon,
		bool hold, WeaponPreference? state)
	{
		if (weapon.Amount <= 0 || !IsUsageIndexValid(weapon, weapon.CurrentUsageIndex) ||
			IsUsageClass(weapon, weapon.CurrentUsageIndex, ThrowingClasses))
			return;

		if (!hold)
		{
			int usage = FindUsageIndex(weapon, ThrowingClasses);
			if (!CanToggleUsage(weapon.WeaponsCount, weapon.CurrentUsageIndex, usage) || !CanChangeWeapons(agent))
				return;
			if (state == null)
				_preferences.Add(agent, state = new WeaponPreference());
			if (state.TryRequestRanged(mission.CurrentTime) && RequestWeapon(agent, slot, usage) && DiagnosticLog.CanWrite)
				DiagnosticLog.AgentEvent("THROW_NO_MELEE", mission, agent, $"toggle requested slot={slot} usage={weapon.CurrentUsageIndex}->{usage} t={mission.CurrentTime:F2}");
			return;
		}

		// The first pass owns mixed two-handed kits, even when its per-round budget is exhausted.
		if (agent.HasMount || agent.Team == null || _changedThisRound.Count >= MaxPreferTwoHandedSwitchesPerRound)
			return;
		if (settings?.PreferTwoHanded == true && marks.TwoHandedShieldAgentIndices.Contains(agent.Index) &&
			(!settings.FriendOnlyPreferTwoHanded || agent.Team.IsPlayerAlly))
			return;
		bool near = mission.GetNearbyEnemyAgentCount(agent.Team, agent.Position.AsVec2, TwoHandedSwitchRange) > 0;
		if (!near || !CanChangeWeapons(agent))
			return;
		if (state == null)
		{
			_preferences.Add(agent, state = new WeaponPreference());
			state.ObserveOrder(true);
		}
		if (!state.CanRequestSidearm(near))
			return;
		var equipment = agent.Equipment;
		var off = agent.GetOffhandWieldedItemIndex();
		if (equipment == null || (off != EquipmentIndex.None && (!TryGetWeapon(equipment, off, out var other) || !IsShield(other))))
			return;
		bool avoid = settings?.DiscourageThrustPolearm == true &&
			(!settings.FriendOnlyDiscourageThrustPolearm || agent.Team.IsPlayerAlly);
		if (TryEquipShield(agent, equipment, slot, off, true, avoid, null, mission.CurrentTime))
		{
			state.Issued(WeaponAction.Defend, mission.CurrentTime);
			_changedThisRound.Add(agent.Index);
			if (DiagnosticLog.CanWrite)
				DiagnosticLog.AgentEvent("THROW_NO_MELEE", mission, agent, $"hold fire: requested melee sidearm previous={slot}/{off} usage={weapon.CurrentUsageIndex} t={mission.CurrentTime:F2}");
		}
	}

	private static bool IsHoldingFire(Agent agent)
		=> agent.Formation?.FiringOrder.OrderEnum == RangedWeaponUsageOrderEnum.HoldYourFire ||
			agent.GetFiringOrder() == (int)RangedWeaponUsageOrderEnum.HoldYourFire;

	internal static bool AllowsWeaponChange(Agent.ActionCodeType action)
		=> action is Agent.ActionCodeType.Other or Agent.ActionCodeType.Idle;

	private const Agent.EventControlFlag WeaponInputs = Agent.EventControlFlag.Wield0 | Agent.EventControlFlag.Wield1 |
		Agent.EventControlFlag.Wield2 | Agent.EventControlFlag.Wield3 | Agent.EventControlFlag.Sheath0 |
		Agent.EventControlFlag.Sheath1 | Agent.EventControlFlag.ToggleAlternativeWeapon;

	internal static bool HasWeaponInput(Agent.EventControlFlag flags) => (flags & WeaponInputs) != 0;

	private static bool CanChangeWeapons(Agent agent)
		=> !agent.IsInBeingStruckAction && AllowsWeaponChange(agent.GetCurrentActionType(1)) &&
			agent.GetCurrentActionType(0) is not (Agent.ActionCodeType.EquipUnequip or Agent.ActionCodeType.SwitchAlternative) &&
			!HasWeaponInput(agent.EventControlFlags);

	private void CheckPreference(Mission mission, int index, SoldierBehaviorTweaksSettings settings,
		ConflictStrategy strategy)
	{
		Agent? agent = mission.FindAgentWithIndex(index);
		if (agent == null || !agent.IsActive() || !agent.IsHuman || !agent.IsAIControlled || agent.IsMainAgent ||
			agent.HasMount || agent.Team == null || agent.Banner != null || agent.IsUsingGameObject ||
			(settings.FriendOnlyPreferTwoHanded && !agent.Team.IsPlayerAlly))
			return;

		if (MaintainPreference(mission, agent, settings, strategy))
			_changedThisRound.Add(index);
	}

	private bool MaintainPreference(Mission mission, Agent agent, SoldierBehaviorTweaksSettings settings,
		ConflictStrategy strategy)
	{
		var equipment = agent.Equipment;
		var main = agent.GetPrimaryWieldedItemIndex();
		var off = agent.GetOffhandWieldedItemIndex();
		if (equipment == null || !TryGetWeapon(equipment, main, out var current) ||
			!IsUsageIndexValid(current, current.CurrentUsageIndex))
			return false;
		bool shieldEquipped = false;
		if (off != EquipmentIndex.None)
		{
			if (!TryGetWeapon(equipment, off, out var held) || !IsShield(held))
				return false;
			shieldEquipped = held.HitPoints > 0;
		}

		bool twoHanded = IsUsageClass(current, current.CurrentUsageIndex, TwoHandedClasses);
		bool inRange = HasEnemyInsideRange(mission, agent, TwoHandedReleaseRange);
		bool near = inRange && HasEnemyInsideRange(mission, agent, TwoHandedSwitchRange);
		bool hold = IsHoldingFire(agent);
		if (!_preferences.TryGetValue(agent, out var state))
			_preferences.Add(agent, state = new WeaponPreference());
		state.ObserveOrder(hold);
		if (state.WaitingForShield(inRange, mission.CurrentTime))
		{
			if (!CanChangeWeapons(agent))
				return false;
			var shield = state.TakeShield(main, current.CurrentUsageIndex, off);
			var heldUsage = GetUsageSafe(current, current.CurrentUsageIndex);
			if (shield == EquipmentIndex.None || heldUsage == null ||
				(heldUsage.WeaponFlags & WeaponFlags.NotUsableWithOneHand) != 0 ||
				(!OneHandedClasses.Contains(heldUsage.WeaponClass) &&
					(!ThrowingClasses.Contains(heldUsage.WeaponClass) || current.Amount <= 0)))
				return false;
			if (!RequestShield(agent, equipment, shield))
				return false;
			if (DiagnosticLog.CanWrite)
				DiagnosticLog.AgentEvent("PREFER2H", mission, agent, $"shield requested slot={shield} confirmed={main}/{current.CurrentUsageIndex} t={mission.CurrentTime:F2}");
			return true;
		}
		var action = state.Decide(near, inRange, hold, twoHanded, shieldEquipped, strategy, mission.CurrentTime);
		if (action == WeaponAction.Keep || !CanChangeWeapons(agent))
			return false;

		if (action == WeaponAction.Attack)
		{
			int usage = FindUsageIndex(current, TwoHandedClasses);
			var slot = usage >= 0 ? main : FindTwoHandedUpgrade(equipment, main);
			if (!TryGetWeapon(equipment, slot, out var attack))
				return false;
			usage = FindUsageIndex(attack, TwoHandedClasses);
			if (usage < 0)
				return false;
			if (!RequestWeapon(agent, slot, usage))
				return false;
		}
		else
		{
			// Do not interrupt an archer firing at will, or displace a banner or another offhand item.
			if (IsRangedWeapon(current) && !hold)
				return false;
			bool avoidThrust = settings.DiscourageThrustPolearm &&
				(!settings.FriendOnlyDiscourageThrustPolearm || agent.Team.IsPlayerAlly);
			if (!TryEquipShield(agent, equipment, main, off, hold, avoidThrust, state, mission.CurrentTime))
				return false;
		}
		state.Issued(action, mission.CurrentTime);
		if (DiagnosticLog.CanWrite)
			DiagnosticLog.AgentEvent("PREFER2H", mission, agent, $"{action} holdFire={hold} near={near} inside8m={inRange} previous={main}/{off} usage={current.CurrentUsageIndex} t={mission.CurrentTime:F2}");
		return true;
	}

	private static bool TryEquipShield(Agent agent, MissionEquipment equipment, EquipmentIndex main,
		EquipmentIndex off, bool hold, bool avoidThrust, WeaponPreference? followUp, float now)
	{
		EquipmentIndex shield = EquipmentIndex.None, weapon = EquipmentIndex.None;
		int usage = -1, best = -1;
		for (var slot = EquipmentIndex.Weapon0; slot <= EquipmentIndex.Weapon3; slot++)
		{
			if (!TryGetWeapon(equipment, slot, out var candidate))
				continue;
			if (IsShield(candidate))
			{
				if (WeaponPreference.UseShield(candidate.HitPoints, shield != EquipmentIndex.None, slot == off))
					shield = slot;
				continue;
			}
			bool throwable = IsThrowingWeapon(candidate);
			if (IsRangedWeapon(candidate) ||
				(!throwable && avoidThrust && IsThrustOnlyPolearm(candidate)))
				continue;
			var classes = throwable ? ThrowingClasses : OneHandedClasses;
			for (int index = 0; index < candidate.WeaponsCount; index++)
			{
				var data = GetUsageSafe(candidate, index);
				if (data == null || !classes.Contains(data.WeaponClass))
					continue;
				bool oneHanded = (data.WeaponFlags & WeaponFlags.NotUsableWithOneHand) == 0;
				int score = WeaponPreference.DefenseScore(throwable, hold, slot == main, throwable ? candidate.Amount : 1, oneHanded);
				if (score > best)
				{
					best = score;
					weapon = slot;
					usage = index;
				}
			}
		}
		if (weapon == EquipmentIndex.None || shield == EquipmentIndex.None)
			return false;
		if (weapon != main || !IsCurrentUsageIndex(equipment[main], usage))
		{
			if (!RequestWeapon(agent, weapon, usage))
				return false;
			// Never pair a pending draw with a second command in the same tick.
			followUp?.AwaitShield(weapon, usage, shield, now);
			return true;
		}
		return off == EquipmentIndex.None && RequestShield(agent, equipment, shield);
	}

	private static bool RequestShield(Agent agent, MissionEquipment equipment, EquipmentIndex shield)
	{
		if (agent.GetOffhandWieldedItemIndex() != EquipmentIndex.None ||
			!TryGetWeapon(equipment, shield, out var item) || !IsShield(item) || item.HitPoints <= 0)
			return false;
		return RequestWeapon(agent, shield);
	}

	private bool HasEnemyInsideRange(Mission mission, Agent agent, float range)
	{
		if (mission == null || agent == null || agent.Team == null)
		{
			return false;
		}
		Agent targetAgent = agent.GetTargetAgent();
		Vec3 position;
		if (targetAgent != null && targetAgent.IsActive() && targetAgent.Team != null && targetAgent.Team.IsEnemyOf(agent.Team))
		{
			position = agent.Position;
			if (position.Distance(targetAgent.Position) <= range)
			{
				return true;
			}
		}
		Team team = agent.Team;
		position = agent.Position;
		if (mission.GetNearbyEnemyAgentCount(team, position.AsVec2, range) > 0)
		{
			return true;
		}
		// Only the close-range test extends to 5 m for riders. A rider snapshot would
		// be stale across batches and comparing every infantryman to every rider scales poorly.
		if (!_checkCavalry || range >= CavalryDetectionRange)
			return false;
		mission.GetNearbyEnemyAgents(position.AsVec2, CavalryDetectionRange, team, _nearbyEnemies);
		bool found = false;
		foreach (var rider in _nearbyEnemies)
		{
			if (rider.IsActive() && rider.HasMount && rider.IsAIControlled && !rider.IsMainAgent)
			{
				found = true;
				break;
			}
		}
		_nearbyEnemies.Clear();
		return found;
	}

	private static EquipmentIndex FindTwoHandedUpgrade(MissionEquipment eq, EquipmentIndex currentSlot)
	{
		for (EquipmentIndex val = EquipmentIndex.Weapon0; (int)val <= 3; val = (EquipmentIndex)(val + 1))
		{
			if (val != currentSlot && TryGetWeapon(eq, val, out var weapon) && HasAnyUsageClass(weapon, TwoHandedClasses))
			{
				return val;
			}
		}
		return EquipmentIndex.None;
	}

	private static int FindUsageIndex(MissionWeapon weapon, HashSet<WeaponClass> classes)
	{
		int usageCountSafe = GetUsageCountSafe(weapon);
		for (int i = 0; i < usageCountSafe; i++)
		{
			WeaponComponentData? usageSafe = GetUsageSafe(weapon, i);
			if (usageSafe != null && classes.Contains(usageSafe.WeaponClass))
			{
				return i;
			}
		}
		return -1;
	}

	private static EquipmentIndex FindBetterThanThrustPolearm(MissionEquipment eq, EquipmentIndex currentSlot)
	{
		EquipmentIndex result = EquipmentIndex.None;
		int num = -1;
		for (EquipmentIndex val = EquipmentIndex.Weapon0; (int)val <= 3; val = (EquipmentIndex)(val + 1))
		{
			if (val != currentSlot && TryGetWeapon(eq, val, out var weapon) && !IsThrowingWeapon(weapon) && !IsRangedWeapon(weapon) && !IsShield(weapon) && !IsThrustOnlyPolearm(weapon))
			{
				int num2 = ((!IsTwoHandedWeapon(weapon)) ? 1 : 2);
				if (num2 > num)
				{
					num = num2;
					result = val;
				}
			}
		}
		return result;
	}

	private static bool HasBetterThanThrustPolearm(MissionEquipment eq)
	{
		for (EquipmentIndex val = EquipmentIndex.Weapon0; (int)val <= 3; val = (EquipmentIndex)(val + 1))
		{
			if (TryGetWeapon(eq, val, out var weapon) && !IsThrowingWeapon(weapon) && !IsRangedWeapon(weapon) && !IsShield(weapon) && !IsThrustOnlyPolearm(weapon))
			{
				return true;
			}
		}
		return false;
	}

	private static bool HasThrustOnlyPolearm(MissionEquipment eq)
	{
		for (EquipmentIndex val = EquipmentIndex.Weapon0; (int)val <= 3; val = (EquipmentIndex)(val + 1))
		{
			if (TryGetWeapon(eq, val, out var weapon) && IsThrustOnlyPolearm(weapon))
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsThrustOnlyPolearm(MissionWeapon weapon)
		=> AgentMarkingSystem.IsThrustOnlyPolearm(weapon);

	internal static bool CanToggleUsage(int count, int current, int target)
		=> count == 2 && (uint)current < 2 && (uint)target < 2 && current != target;

	private static bool RequestWeapon(Agent agent, EquipmentIndex slot, int usage = -1)
	{
		if (!agent.IsActive() || !agent.IsAIControlled || agent.IsMainAgent || !CanChangeWeapons(agent) ||
			!TryGetWeapon(agent.Equipment, slot, out var weapon) ||
			!IsUsageIndexValid(weapon, weapon.CurrentUsageIndex) ||
			(usage >= 0 && !IsUsageIndexValid(weapon, usage)))
			return false;

		// Let the native equipment action update the model, pose and weapon usage together.
		// A draw chooses its own usage. Never pre-write the destination slot or chain
		// an alternative input while a different weapon is still in the hand.
		if (agent.GetPrimaryWieldedItemIndex() != slot)
		{
			if (agent.GetOffhandWieldedItemIndex() == slot)
				return false;
			agent.TryToWieldWeaponInSlot(slot, Agent.WeaponWieldActionType.WithAnimation, isWieldedOnSpawn: false);
			return true;
		}
		if (!CanToggleUsage(weapon.WeaponsCount, weapon.CurrentUsageIndex, usage))
			return false;
		agent.EventControlFlags |= Agent.EventControlFlag.ToggleAlternativeWeapon;
		return true;
	}

	private static bool TryGetWeapon(MissionEquipment equipment, EquipmentIndex slot, out MissionWeapon weapon)
	{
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

	private static bool IsUsageIndexValid(MissionWeapon weapon, int usageIndex)
	{
		if (usageIndex >= 0)
		{
			return usageIndex < GetUsageCountSafe(weapon);
		}
		return false;
	}

	private static WeaponComponentData? GetUsageSafe(MissionWeapon weapon, int usageIndex)
	{
		if (!IsUsageIndexValid(weapon, usageIndex))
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

	private static bool IsUsageClass(MissionWeapon weapon, int usageIndex, HashSet<WeaponClass> classes)
	{
		WeaponComponentData? usageSafe = GetUsageSafe(weapon, usageIndex);
		if (usageSafe != null)
		{
			return classes.Contains(usageSafe.WeaponClass);
		}
		return false;
	}

	private static bool IsCurrentUsageIndex(MissionWeapon weapon, int usageIndex)
	{
		if (IsUsageIndexValid(weapon, usageIndex))
		{
			return weapon.CurrentUsageIndex == usageIndex;
		}
		return false;
	}

	private void SuppressPolearmSelection(Agent agent)
	{
		if (agent != null && agent.IsActive() && agent.IsAIControlled && !agent.IsMainAgent)
		{
			AgentDrivenProperties agentDrivenProperties = agent.AgentDrivenProperties;
			if (agentDrivenProperties != null && !(agentDrivenProperties.AiWeaponFavorMultiplierPolearm <= 0f))
			{
				_suppressedPolearms[agent] = agentDrivenProperties.AiWeaponFavorMultiplierPolearm;
				agentDrivenProperties.AiWeaponFavorMultiplierPolearm = ThrustPolearmFavorMultiplier;
				agent.UpdateCustomDrivenProperties();
				agent.InvalidateAIWeaponSelections();
			}
		}
	}

	private void RestorePolearms(SoldierBehaviorTweaksSettings? settings, ConflictStrategy strategy)
	{
		List<Agent>? release = null;
		foreach (var pair in _suppressedPolearms)
		{
			Agent agent = pair.Key;
			bool active = agent.IsActive();
			if (active && agent.IsAIControlled && !agent.IsMainAgent && !agent.HasMount && strategy != ConflictStrategy.Yield &&
				settings?.DiscourageThrustPolearm == true &&
				(!settings.FriendOnlyDiscourageThrustPolearm || agent.Team?.IsPlayerAlly == true))
				continue;
			(release ??= new List<Agent>()).Add(agent);
			if (active && agent.AgentDrivenProperties?.AiWeaponFavorMultiplierPolearm == ThrustPolearmFavorMultiplier)
			{
				agent.AgentDrivenProperties.AiWeaponFavorMultiplierPolearm = pair.Value;
				agent.UpdateCustomDrivenProperties();
				agent.InvalidateAIWeaponSelections();
			}
		}
		if (release != null)
			foreach (Agent agent in release)
				_suppressedPolearms.Remove(agent);
	}

	private bool IsCombatMission()
	{
		if (_isCombatMission == true)
		{
			return _isCombatMission.Value;
		}
		_isCombatMission = false;
		Mission mission = base.Mission;
		if (mission == null || mission.Teams == null)
		{
			return false;
		}
		Team? val = null;
		foreach (Team item in (List<Team>)(object)mission.Teams)
		{
			if (item != null && item.IsPlayerTeam)
			{
				val = item;
				break;
			}
		}
		if (val == null)
		{
			return false;
		}
		foreach (Team item2 in (List<Team>)(object)mission.Teams)
		{
			if (item2 != null && item2 != val && item2.IsEnemyOf(val))
			{
				_isCombatMission = true;
				break;
			}
		}
		return _isCombatMission.Value;
	}

	public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
	{
		ClearAgentState(affectedAgent);
		base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
	}

	public override void OnAgentDeleted(Agent affectedAgent)
	{
		ClearAgentState(affectedAgent);
		base.OnAgentDeleted(affectedAgent);
	}

	private void ClearAgentState(Agent agent)
	{
		if (agent != null)
		{
			_lastSwitchTime.Remove(agent);
			_preferences.Remove(agent);
			_suppressedPolearms.Remove(agent);
		}
	}

	public override void OnRemoveBehavior()
	{
		_lastSwitchTime.Clear();
		_preferences.Clear();
		_changedThisRound.Clear();
		_suppressedPolearms.Clear();
		_candidates.Clear();
		_nearbyEnemies.Clear();
		DiagnosticLog.Write("MISSION", "AutoMeleeWeaponSwitch removed; state cleared");
		base.OnRemoveBehavior();
	}
}
