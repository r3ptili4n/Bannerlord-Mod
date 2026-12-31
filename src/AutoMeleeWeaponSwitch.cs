using System;
using System.Collections.Generic;
using MCM.Abstractions.Base.Global;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SoldierBehaviorTweaks;

public class AutoMeleeWeaponSwitch : MissionBehavior
{
	private float _elapsed;

	private const float CheckInterval = 0.75f;

	private int _tickCount;

	private const float TwoHandedSwitchRange = 3.5f;

	private const float TwoHandedReleaseRange = 8f;

	private const float CavalryDetectionRange = 5f;

	private bool? _isCombatMission;

	private readonly Dictionary<Agent, float> _suppressedPolearms = new();
	private readonly List<int> _candidates = new();
	private int _nextCandidate;

	private readonly List<(Vec2 Position, Team Team)> _cavalryCache = new List<(Vec2, Team)>();

	private readonly Dictionary<int, float> _lastSwitchTime = new Dictionary<int, float>();

	private readonly Dictionary<Agent, WeaponPreference> _preferences = new();
	private readonly HashSet<int> _changedThisTick = new();

	private const int MaxPreferTwoHandedSwitchesPerTick = 8;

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
		_elapsed += dt;
		if (_elapsed < CheckInterval)
		{
			return;
		}
		_elapsed = 0f;
		SoldierBehaviorTweaksSettings? instance = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
		var strategy = MissionBehaviorHelper.Strategy(mission, instance);
		if (strategy == ConflictStrategy.Yield || (instance?.PreferTwoHanded != true && instance?.EnableThrowNoMelee == false))
			_preferences.Clear();
		if (_suppressedPolearms.Count > 0)
		{
			try { RestorePolearms(instance, strategy); }
			catch (Exception ex) { DiagnosticLog.Exception("RESTORE_POLEARM", ex); }
		}
		if (strategy == ConflictStrategy.Yield)
		{
			_lastSwitchTime.Clear();
			return;
		}
		AgentMarkingSystem missionBehavior = mission.GetMissionBehavior<AgentMarkingSystem>();
		if (missionBehavior == null)
		{
			return;
		}
		try
		{
			_changedThisTick.Clear();
			if (instance?.PreferTwoHanded == true && missionBehavior.TwoHandedShieldAgentIndices.Count > 0)
				UpdatePreferences(mission, missionBehavior, instance, strategy);
			// Equipment callbacks can change the live marks. Reuse the completed first pass's buffer.
			_candidates.Clear();
			_candidates.AddRange(missionBehavior.WeaponRelevantAgentIndices);
			foreach (int index in _candidates)
			{
				if (_changedThisTick.Contains(index))
					continue;
				Agent agent = mission.FindAgentWithIndex(index);
				if (agent == null || !agent.IsActive() || !agent.IsHuman || !agent.IsAIControlled ||
					agent.IsMainAgent || agent.Banner != null || agent.IsUsingGameObject)
					continue;

				bool hold = IsHoldingFire(agent);
				_preferences.TryGetValue(agent, out var state);
				state?.ObserveOrder(hold);
				var equipment = agent.Equipment;
				var slot = agent.GetPrimaryWieldedItemIndex();
				if (equipment == null || !TryGetWeapon(equipment, slot, out var weapon))
					continue;
				if (IsThrowingWeapon(weapon) && instance?.EnableThrowNoMelee != false &&
					(instance?.FriendOnlyThrowNoMelee != true || agent.Team?.IsPlayerAlly == true))
				{
					HandleThrowingWeapon(mission, missionBehavior, instance, agent, slot, weapon, hold, state);
					continue;
				}
				if (instance?.DiscourageThrustPolearm != true || agent.HasMount ||
					(instance.FriendOnlyDiscourageThrustPolearm && agent.Team?.IsPlayerAlly != true) ||
					!HasThrustOnlyPolearm(equipment) || !HasBetterThanThrustPolearm(equipment))
					continue;

				SuppressPolearmSelection(agent);
				if (!IsThrustOnlyPolearm(weapon) || (_lastSwitchTime.TryGetValue(index, out var last) && mission.CurrentTime - last < 3f))
					continue;
				var alternate = FindBetterThanThrustPolearm(equipment, slot);
				if (alternate != EquipmentIndex.None && CanChangeWeapons(agent) && SwitchToSlot(agent, alternate))
				{
					SuppressPolearmSelection(agent);
					_lastSwitchTime[index] = mission.CurrentTime;
					if (DiagnosticLog.CanWrite)
						DiagnosticLog.AgentEvent("POLEARM", mission, agent, $"switched to slot={alternate}");
				}
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] AutoMeleeWeaponSwitch tick error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Exception("AUTO_TICK", ex);
		}
		_tickCount++;
		if (_tickCount % 5 == 0)
		{
			CleanupStaleState(mission);
		}
	}

	private void HandleThrowingWeapon(Mission mission, AgentMarkingSystem marks,
		SoldierBehaviorTweaksSettings? settings, Agent agent, EquipmentIndex slot, MissionWeapon weapon,
		bool hold, WeaponPreference? state)
	{
		if (weapon.Amount <= 0 || IsUsageClass(weapon, weapon.CurrentUsageIndex, ThrowingClasses) ||
			!IsUsageIndexValid(weapon, weapon.CurrentUsageIndex) || !CanChangeWeapons(agent))
			return;

		if (!hold)
		{
			int usage = FindUsageIndex(weapon, ThrowingClasses);
			if (usage < 0)
				return;
			if (state == null)
				_preferences.Add(agent, state = new WeaponPreference());
			if (state.TryRequestRanged(mission.CurrentTime) && SetMainHandUsage(agent, slot, usage) && DiagnosticLog.CanWrite)
				DiagnosticLog.AgentEvent("THROW_NO_MELEE", mission, agent, $"ranged slot={slot} usage={weapon.CurrentUsageIndex}->{usage} t={mission.CurrentTime:F2}");
			return;
		}

		// The first pass owns mixed two-handed kits, even when its per-tick budget is exhausted.
		if (agent.HasMount || agent.Team == null || _changedThisTick.Count >= MaxPreferTwoHandedSwitchesPerTick)
			return;
		if (settings?.PreferTwoHanded == true && marks.TwoHandedShieldAgentIndices.Contains(agent.Index) &&
			(!settings.FriendOnlyPreferTwoHanded || agent.Team.IsPlayerAlly))
			return;
		if (state == null)
		{
			_preferences.Add(agent, state = new WeaponPreference());
			state.ObserveOrder(true);
		}
		if (!state.CanRequestHoldDefense || mission.GetNearbyEnemyAgentCount(agent.Team, agent.Position.AsVec2, TwoHandedSwitchRange) > 0)
			return;
		var equipment = agent.Equipment;
		var off = agent.GetOffhandWieldedItemIndex();
		if (equipment == null || (off != EquipmentIndex.None && (!TryGetWeapon(equipment, off, out var other) || !IsShield(other))))
			return;
		bool avoid = settings?.DiscourageThrustPolearm == true &&
			(!settings.FriendOnlyDiscourageThrustPolearm || agent.Team.IsPlayerAlly);
		if (TryEquipShield(agent, equipment, slot, off, true, avoid))
		{
			state.Issued(WeaponAction.Defend, mission.CurrentTime);
			_changedThisTick.Add(agent.Index);
			if (DiagnosticLog.CanWrite)
				DiagnosticLog.AgentEvent("THROW_NO_MELEE", mission, agent, $"hold fire: sidearm and shield previous={slot}/{off} usage={weapon.CurrentUsageIndex} t={mission.CurrentTime:F2}");
		}
	}

	private static bool IsHoldingFire(Agent agent)
		=> agent.Formation?.FiringOrder.OrderEnum == RangedWeaponUsageOrderEnum.HoldYourFire;

	internal static bool AllowsWeaponChange(Agent.ActionCodeType action)
		=> action is Agent.ActionCodeType.Other or Agent.ActionCodeType.Idle or
			Agent.ActionCodeType.Guard or Agent.ActionCodeType.DefendShield;

	private static bool CanChangeWeapons(Agent agent)
		=> !agent.IsInBeingStruckAction && AllowsWeaponChange(agent.GetCurrentActionType(1));

	private void UpdatePreferences(Mission mission, AgentMarkingSystem marks,
		SoldierBehaviorTweaksSettings settings, ConflictStrategy strategy)
	{
		_cavalryCache.Clear();
		foreach (int index in marks.CavalryAgentIndices)
		{
			var rider = mission.FindAgentWithIndex(index);
			if (rider != null && rider.IsActive() && rider.Team != null && rider.HasMount)
				_cavalryCache.Add((rider.Position.AsVec2, rider.Team));
		}

		// Resume after the last processed soldier so repeated conflicts cannot starve later units.
		_candidates.Clear();
		_candidates.AddRange(marks.TwoHandedShieldAgentIndices);
		int budget = MaxPreferTwoHandedSwitchesPerTick;
		for (int n = 0; n < _candidates.Count && budget > 0; n++)
		{
			int index = _candidates[_nextCandidate % _candidates.Count];
			_nextCandidate = (_nextCandidate + 1) % _candidates.Count;
			Agent? agent = mission.FindAgentWithIndex(index);
			if (agent == null || !agent.IsActive() || !agent.IsHuman || !agent.IsAIControlled || agent.IsMainAgent ||
				agent.HasMount || agent.Team == null || agent.Banner != null ||
				(settings.FriendOnlyPreferTwoHanded && !agent.Team.IsPlayerAlly))
				continue;
			if (agent.IsUsingGameObject)
				continue;
			try
			{
				if (MaintainPreference(mission, agent, settings, strategy))
				{
					_changedThisTick.Add(index);
					budget--;
				}
			}
			catch (Exception ex)
			{
				DiagnosticLog.Exception("PREFER2H", ex);
			}
		}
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
		bool near = HasEnemyInsideRange(mission, agent, TwoHandedSwitchRange);
		bool inRange = near || HasEnemyInsideRange(mission, agent, TwoHandedReleaseRange);
		bool hold = IsHoldingFire(agent);
		bool needsSidearm = hold && settings.EnableThrowNoMelee &&
			(!settings.FriendOnlyThrowNoMelee || agent.Team.IsPlayerAlly) && IsThrowingWeapon(current) &&
			!IsUsageClass(current, current.CurrentUsageIndex, ThrowingClasses);
		if (!_preferences.TryGetValue(agent, out var state))
			_preferences.Add(agent, state = new WeaponPreference());
		var action = state.Decide(near, inRange, hold, twoHanded, shieldEquipped && !needsSidearm, strategy, mission.CurrentTime);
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
			agent.EnforceShieldUsage(UsageDirection.None);
			if (!SwitchToSlot(agent, slot, usage))
				return false;
		}
		else
		{
			// Do not interrupt an archer firing at will, or displace a banner or another offhand item.
			if (IsRangedWeapon(current) && !hold)
				return false;
			bool avoidThrust = settings.DiscourageThrustPolearm &&
				(!settings.FriendOnlyDiscourageThrustPolearm || agent.Team.IsPlayerAlly);
			if (!TryEquipShield(agent, equipment, main, off, hold, avoidThrust))
				return false;
		}
		state.Issued(action, mission.CurrentTime);
		if (DiagnosticLog.CanWrite)
			DiagnosticLog.AgentEvent("PREFER2H", mission, agent, $"{action} holdFire={hold} near={near} inside8m={inRange} previous={main}/{off} usage={current.CurrentUsageIndex} t={mission.CurrentTime:F2}");
		return true;
	}

	private static bool TryEquipShield(Agent agent, MissionEquipment equipment, EquipmentIndex main,
		EquipmentIndex off, bool hold, bool avoidThrust)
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
			if (!SwitchToSlot(agent, weapon, usage))
				return false;
		}
		// A main-hand request may be pending. Never write an offhand against a different main hand.
		if (!agent.IsActive() || agent.IsMainAgent || !agent.IsAIControlled || agent.GetPrimaryWieldedItemIndex() != weapon ||
			!TryGetWeapon(agent.Equipment, weapon, out var held) || !IsCurrentUsageIndex(held, usage))
			return true;
		var currentOff = agent.GetOffhandWieldedItemIndex();
		if (currentOff != shield && (currentOff == EquipmentIndex.None || currentOff == off) &&
			TryGetWeapon(agent.Equipment, shield, out var shieldItem) && IsShield(shieldItem) && shieldItem.HitPoints > 0)
			agent.SetWieldedItemIndexAsClient(HandIndex.OffHand, shield, true, false, usage);
		return true;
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
		return HasNearbyEnemyCavalry(agent, Math.Max(range, CavalryDetectionRange));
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
	{
		bool flag = false;
		bool flag2 = false;
		int usageCountSafe = GetUsageCountSafe(weapon);
		for (int i = 0; i < usageCountSafe; i++)
		{
			WeaponComponentData? usageSafe = GetUsageSafe(weapon, i);
			if (usageSafe != null && (usageSafe.WeaponClass == WeaponClass.TwoHandedPolearm || usageSafe.WeaponClass == WeaponClass.OneHandedPolearm))
			{
				flag = true;
				if (usageSafe.SwingDamage > 0)
				{
					flag2 = true;
				}
			}
		}
		if (flag)
		{
			return !flag2;
		}
		return false;
	}

	private static bool SwitchToSlot(Agent agent, EquipmentIndex slot, int usageIndex = -1)
	{
		if (agent == null || !agent.IsActive() || !agent.IsAIControlled || agent.IsMainAgent)
		{
			return false;
		}
		MissionEquipment equipment = agent.Equipment;
		if (equipment == null || !TryGetWeapon(equipment, slot, out var weapon))
		{
			return false;
		}
		int num = NormalizeUsageIndex(weapon, usageIndex);
		if (num < 0)
		{
			return false;
		}
		if (weapon.CurrentUsageIndex != num)
			agent.SetUsageIndexOfWeaponInSlotAsClient(slot, num);
		agent.SetWieldedItemIndexAsClient(HandIndex.MainHand, slot, true, false, num);
		return true;
	}

	private static bool SetMainHandUsage(Agent agent, EquipmentIndex slot, int usageIndex)
	{
		if (agent == null || !agent.IsActive() || !agent.IsAIControlled || agent.IsMainAgent)
		{
			return false;
		}
		MissionEquipment equipment = agent.Equipment;
		if (equipment == null || !TryGetWeapon(equipment, slot, out var weapon))
		{
			return false;
		}
		int num = NormalizeUsageIndex(weapon, usageIndex);
		if (num < 0)
		{
			return false;
		}
		agent.SetUsageIndexOfWeaponInSlotAsClient(slot, num);
		return true;
	}

	private static int NormalizeUsageIndex(MissionWeapon weapon, int requestedUsageIndex)
	{
		if (IsUsageIndexValid(weapon, requestedUsageIndex))
		{
			return requestedUsageIndex;
		}
		int currentUsageIndex = weapon.CurrentUsageIndex;
		if (IsUsageIndexValid(weapon, currentUsageIndex))
		{
			return currentUsageIndex;
		}
		if (GetUsageCountSafe(weapon) <= 0)
		{
			return -1;
		}
		return 0;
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

	private bool HasNearbyEnemyCavalry(Agent agent, float range)
	{
		if (agent.Team == null)
		{
			return false;
		}
		Vec3 position = agent.Position;
		Vec2 asVec = position.AsVec2;
		float num = range * range;
		foreach (var item in _cavalryCache)
		{
			var (val, _) = item;
			if (item.Team.IsEnemyOf(agent.Team) && val.DistanceSquared(asVec) <= num)
			{
				return true;
			}
		}
		return false;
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

	private void CleanupStaleState(Mission mission)
	{
		try
		{
			List<int> list = new List<int>();
			foreach (KeyValuePair<int, float> item3 in _lastSwitchTime)
			{
				Agent val2 = mission.FindAgentWithIndex(item3.Key);
				if (val2 == null || !val2.IsActive())
				{
					list.Add(item3.Key);
				}
			}
			foreach (int item4 in list)
			{
				_lastSwitchTime.Remove(item4);
			}
			List<Agent>? stale = null;
			foreach (var agent in _preferences.Keys)
			{
				if (!ReferenceEquals(mission.FindAgentWithIndex(agent.Index), agent) || !agent.IsActive() || !agent.IsAIControlled)
					(stale ??= new List<Agent>()).Add(agent);
			}
			if (stale != null)
				foreach (var agent in stale)
					_preferences.Remove(agent);
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] AutoMeleeWeaponSwitch cleanup error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Exception("AUTO_CLEAN", ex);
		}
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
			_lastSwitchTime.Remove(agent.Index);
			_preferences.Remove(agent);
			_suppressedPolearms.Remove(agent);
		}
	}

	public override void OnRemoveBehavior()
	{
		_lastSwitchTime.Clear();
		_preferences.Clear();
		_changedThisTick.Clear();
		_suppressedPolearms.Clear();
		_candidates.Clear();
		_cavalryCache.Clear();
		DiagnosticLog.Write("MISSION", "AutoMeleeWeaponSwitch removed; state cleared");
		base.OnRemoveBehavior();
	}
}
