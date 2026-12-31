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

	private const float MeleeRange = 2f;

	private const float TwoHandedSwitchRange = 3.5f;

	private const float TwoHandedReleaseRange = 8f;

	private const float CavalryDetectionRange = 5f;

	private bool? _isCombatMission;

	private bool? _conflictModDetected;

	private readonly Dictionary<int, EquipmentIndex> _throwNoMeleeFixed = new Dictionary<int, EquipmentIndex>();

	private readonly List<(Vec2 Position, Team Team)> _cavalryCache = new List<(Vec2, Team)>();

	private readonly Dictionary<int, float> _lastSwitchTime = new Dictionary<int, float>();

	private readonly Dictionary<int, float> _lastPreferTwoHandedSwitchTime = new Dictionary<int, float>();

	private readonly Dictionary<int, TwoHandedPreferenceState> _twoHandedPreferenceStates = new Dictionary<int, TwoHandedPreferenceState>();

	private sealed class TwoHandedPreferenceState
	{
		public bool Active;

		public bool LockedUntilExit;
	}

	private const float SwitchCooldown = 12f;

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
		WeaponClass.OneHandedPolearm
	};

	private static readonly HashSet<WeaponClass> PreferTwoHandedClasses = new HashSet<WeaponClass>
	{
		WeaponClass.TwoHandedSword,
		WeaponClass.TwoHandedAxe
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
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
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
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		return HasAnyUsageClass(weapon, TwoHandedClasses);
	}

	private static bool IsThrowingWeapon(MissionWeapon weapon)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		return HasAnyUsageClass(weapon, ThrowingClasses);
	}

	private static bool IsRangedWeapon(MissionWeapon weapon)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		return HasAnyUsageClass(weapon, RangedClasses);
	}

	private static bool IsShield(MissionWeapon weapon)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		return HasAnyUsageClass(weapon, ShieldClasses);
	}

	public override void OnAgentBuild(Agent agent, Banner banner)
	{
		if (agent == null || !agent.IsAIControlled || agent.IsMainAgent || agent.HasMount)
		{
			return;
		}
		SoldierBehaviorTweaksSettings? instance = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
		if (instance != null && instance.DiscourageThrustPolearm && (!instance.FriendOnlyDiscourageThrustPolearm || agent.Team == null || agent.Team.IsPlayerAlly))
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
		//IL_027a: Unknown result type (might be due to invalid IL or missing references)
		//IL_027f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0283: Unknown result type (might be due to invalid IL or missing references)
		//IL_0156: Unknown result type (might be due to invalid IL or missing references)
		//IL_015b: Unknown result type (might be due to invalid IL or missing references)
		//IL_015f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0291: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0386: Unknown result type (might be due to invalid IL or missing references)
		//IL_038b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0391: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f2: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f4: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_03b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_03b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_03b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_03bb: Invalid comparison between Unknown and I4
		//IL_02fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_03bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_03cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_046c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0312: Unknown result type (might be due to invalid IL or missing references)
		//IL_032d: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_04b0: Invalid comparison between Unknown and I4
		//IL_04b4: Unknown result type (might be due to invalid IL or missing references)
		Mission mission = base.Mission;
		if (mission == null || mission.MissionEnded || !mission.IsLoadingFinished || !IsCombatMission())
		{
			return;
		}
		_elapsed += dt;
		if (_elapsed < 0.75f)
		{
			return;
		}
		_elapsed = 0f;
		SoldierBehaviorTweaksSettings? instance = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
		if (instance != null && instance.ConflictStrategy == ConflictStrategy.Yield)
		{
			if (!_conflictModDetected.HasValue)
			{
				_conflictModDetected = MissionBehaviorHelper.IsConflictModActive(mission);
			}
			if (_conflictModDetected.Value)
			{
				return;
			}
		}
		AgentMarkingSystem missionBehavior = mission.GetMissionBehavior<AgentMarkingSystem>();
		if (missionBehavior == null)
		{
			return;
		}
		try
		{
			bool flag = instance?.PreferTwoHanded ?? false;
			bool flag2 = instance?.DiscourageThrustPolearm ?? false;
			bool flag3 = instance?.EnableThrowNoMelee ?? true;
			bool flag4 = instance?.FriendOnlyThrowNoMelee ?? false;
			bool friendOnlyPreferTwoHanded = instance?.FriendOnlyPreferTwoHanded ?? false;
			bool flag5 = instance?.FriendOnlyDiscourageThrustPolearm ?? false;
			_cavalryCache.Clear();
			Vec3 position;
			if (flag && missionBehavior.TwoHandedShieldAgentIndices.Count > 0)
			{
				int num = 0;
				foreach (int cavalryAgentIndex in missionBehavior.CavalryAgentIndices)
				{
					Agent val = mission.FindAgentWithIndex(cavalryAgentIndex);
					if (val != null && val.IsActive() && val.Team != null && val.HasMount)
					{
						List<(Vec2 Position, Team Team)> cavalryCache = _cavalryCache;
						position = val.Position;
						cavalryCache.Add((position.AsVec2, val.Team));
					}
				}
				foreach (int twoHandedShieldAgentIndex in missionBehavior.TwoHandedShieldAgentIndices)
				{
					Agent val2 = mission.FindAgentWithIndex(twoHandedShieldAgentIndex);
					if (val2 != null && val2.IsAIControlled && val2.IsActive() && !val2.IsMainAgent && !val2.HasMount)
					{
						MissionEquipment equipment = val2.Equipment;
						if (equipment != null && num < 8 && TryMaintainPreferTwoHandedState(mission, val2, equipment, friendOnlyPreferTwoHanded))
						{
							num++;
						}
					}
				}
			}
			foreach (int weaponRelevantAgentIndex in missionBehavior.WeaponRelevantAgentIndices)
			{
				Agent val3 = mission.FindAgentWithIndex(weaponRelevantAgentIndex);
				if (val3 == null || !val3.IsAIControlled || !val3.IsActive() || val3.IsMainAgent)
				{
					continue;
				}
				MissionEquipment equipment2 = val3.Equipment;
				if (equipment2 == null)
				{
					continue;
				}
				EquipmentIndex val4 = val3.GetPrimaryWieldedItemIndex();
				if (!TryGetWeapon(equipment2, val4, out var weapon))
				{
					continue;
				}
				if (IsThrowingWeapon(weapon))
				{
					bool flag6 = flag3;
					if (flag4 && val3.Team != null && !val3.Team.IsPlayerAlly)
					{
						flag6 = false;
					}
					if (flag6)
					{
						int num2 = FindUsageIndex(weapon, ThrowingClasses);
						if (num2 >= 0)
						{
							bool num3 = _throwNoMeleeFixed.TryGetValue(val3.Index, out var value) && value == val4;
							bool flag7 = IsCurrentUsageIndex(weapon, num2);
							if (!num3 || !flag7)
							{
								bool flag8 = flag7 || SetMainHandUsage(val3, val4, num2);
								_throwNoMeleeFixed[val3.Index] = val4;
								if (!flag7 & flag8)
								{
									DiagnosticLog.AgentEvent("THROW_NO_MELEE", mission, val3, "force throwing ranged usage slot=" + ((object)val4/*cast due to constrained. prefix*/).ToString() + " usage=" + num2);
								}
							}
						}
					}
					// Native AI decides when to switch from a throwing weapon to a melee slot.
					// SBT only keeps the throwing weapon in ranged usage instead of forcing slot swaps.
				}
				else if (!IsThrowingWeapon(weapon))
				{
					_throwNoMeleeFixed.Remove(val3.Index);
				}
				if (!flag2 || val3.HasMount || (flag5 && val3.Team != null && !val3.Team.IsPlayerAlly))
				{
					continue;
				}
				bool flag10 = HasThrustOnlyPolearm(equipment2) && HasBetterThanThrustPolearm(equipment2);
				if (flag10)
				{
					SuppressPolearmSelection(val3);
				}
				if (!IsThrustOnlyPolearm(weapon) || (_lastSwitchTime.TryGetValue(val3.Index, out var value2) && !(mission.CurrentTime - value2 >= 3f)) || !flag10)
				{
					continue;
				}
				EquipmentIndex val6 = FindBetterThanThrustPolearm(equipment2, val4);
				if ((int)val6 != -1)
				{
					bool flag11 = SwitchToSlot(val3, val6);
					SuppressPolearmSelection(val3);
					_lastSwitchTime[val3.Index] = mission.CurrentTime;
					if (flag11)
					{
						DiagnosticLog.AgentEvent("POLEARM", mission, val3, "switched away from thrust-only polearm to slot=" + ((object)val6/*cast due to constrained. prefix*/).ToString());
					}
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

	private bool CanSwitchPreferTwoHandedNow(Mission mission, Agent agent)
	{
		if (mission == null || agent == null)
		{
			return false;
		}
		if (_lastPreferTwoHandedSwitchTime.TryGetValue(agent.Index, out var value) && mission.CurrentTime - value < SwitchCooldown)
		{
			return false;
		}
		return true;
	}

	private void MarkPreferTwoHandedSwitch(Mission mission, Agent agent)
	{
		if (mission != null && agent != null)
		{
			_lastPreferTwoHandedSwitchTime[agent.Index] = mission.CurrentTime;
		}
	}

	private bool TryMaintainPreferTwoHandedState(Mission mission, Agent agent, MissionEquipment equipment, bool friendOnlyPreferTwoHanded)
	{
		if (mission == null || agent == null || equipment == null)
		{
			return false;
		}
		if (agent.HasMount || (friendOnlyPreferTwoHanded && agent.Team != null && !agent.Team.IsPlayerAlly))
		{
			_twoHandedPreferenceStates.Remove(agent.Index);
			return false;
		}
		try
		{
			bool near = HasEnemyInsideRange(mission, agent, TwoHandedSwitchRange);
			bool withinRelease = near || HasEnemyInsideRange(mission, agent, TwoHandedReleaseRange);
			_twoHandedPreferenceStates.TryGetValue(agent.Index, out var state);
			if (state != null && state.Active)
			{
				bool stillTwoHanded = false;
				EquipmentIndex currentSlot = agent.GetPrimaryWieldedItemIndex();
				if (TryGetWeapon(equipment, currentSlot, out var currentWeapon))
				{
					int currentUsage = FindUsageIndex(currentWeapon, PreferTwoHandedClasses);
					stillTwoHanded = currentUsage >= 0 && IsCurrentUsageIndex(currentWeapon, currentUsage);
				}
				if (!stillTwoHanded)
				{
					state.Active = false;
					state.LockedUntilExit = true;
					_twoHandedPreferenceStates[agent.Index] = state;
					return false;
				}
				if (!withinRelease)
				{
					_twoHandedPreferenceStates.Remove(agent.Index);
				}
				return false;
			}
			if (state != null && state.LockedUntilExit)
			{
				if (!withinRelease)
				{
					_twoHandedPreferenceStates.Remove(agent.Index);
				}
				return false;
			}
			if (!near || !CanSwitchPreferTwoHandedNow(mission, agent))
			{
				return false;
			}
			EquipmentIndex primaryWieldedItemIndex = agent.GetPrimaryWieldedItemIndex();
			if (!TryGetWeapon(equipment, primaryWieldedItemIndex, out var weapon))
			{
				return false;
			}
			int num = FindUsageIndex(weapon, PreferTwoHandedClasses);
			if (num >= 0)
			{
				if (IsCurrentUsageIndex(weapon, num))
				{
					_twoHandedPreferenceStates[agent.Index] = new TwoHandedPreferenceState
					{
						Active = true
					};
					return false;
				}
				agent.EnforceShieldUsage(UsageDirection.None);
				bool flag = SwitchToSlot(agent, primaryWieldedItemIndex, num);
				if (flag)
				{
					MarkPreferTwoHandedSwitch(mission, agent);
					_twoHandedPreferenceStates[agent.Index] = new TwoHandedPreferenceState
					{
						Active = true
					};
					DiagnosticLog.AgentEvent("PREFER2H_TWOHANDED", mission, agent, "near enemy, set current slot two-handed usage slot=" + ((object)primaryWieldedItemIndex).ToString() + " usage=" + num);
				}
				return flag;
			}
			EquipmentIndex val = FindTwoHandedUpgrade(equipment, primaryWieldedItemIndex);
			if ((int)val != -1 && TryGetWeapon(equipment, val, out var weapon2))
			{
				int num2 = FindUsageIndex(weapon2, PreferTwoHandedClasses);
				if (num2 >= 0)
				{
					agent.EnforceShieldUsage(UsageDirection.None);
					bool flag2 = SwitchToSlot(agent, val, num2);
					if (flag2)
					{
						MarkPreferTwoHandedSwitch(mission, agent);
						_twoHandedPreferenceStates[agent.Index] = new TwoHandedPreferenceState
						{
							Active = true
						};
						DiagnosticLog.AgentEvent("PREFER2H_TWOHANDED", mission, agent, "near enemy, switch slot=" + ((object)val).ToString() + " usage=" + num2);
					}
					return flag2;
				}
			}
			return false;
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Prefer two-handed maintain error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Exception("PREFER2H", ex);
			return false;
		}
	}
private bool HasEnemyInsideRange(Mission mission, Agent agent, float range)
	{
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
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
		return HasNearbyEnemyCavalry(agent, Math.Max(range, 5f));
	}

	private static void RefreshAgentAiAfterStateChange(Agent agent)
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Formation formation = agent.Formation;
			if (formation != null)
			{
				AgentComponentExtensions.RefreshBehaviorValues(agent, formation.GetReadonlyMovementOrderReference().OrderEnum, formation.ArrangementOrder.OrderEnum);
			}
		}
		catch
		{
		}
	}

	private static EquipmentIndex FindBestMeleeSlot(MissionEquipment eq, EquipmentIndex excludeSlot, bool preferTwoHanded, bool discourageThrust)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0003: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		//IL_0056: Invalid comparison between Unknown and I4
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Invalid comparison between Unknown and I4
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		EquipmentIndex val = EquipmentIndex.None;
		for (EquipmentIndex val2 = EquipmentIndex.Weapon0; (int)val2 <= 3; val2 = (EquipmentIndex)(val2 + 1))
		{
			if (val2 != excludeSlot && TryGetWeapon(eq, val2, out var weapon) && !IsThrowingWeapon(weapon) && !IsRangedWeapon(weapon) && !IsShield(weapon) && (!discourageThrust || !IsThrustOnlyPolearm(weapon)))
			{
				if (preferTwoHanded && HasAnyUsageClass(weapon, PreferTwoHandedClasses))
				{
					return val2;
				}
				if ((int)val == -1)
				{
					val = val2;
				}
			}
		}
		return val;
	}

	private static EquipmentIndex FindTwoHandedUpgrade(MissionEquipment eq, EquipmentIndex currentSlot)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Invalid comparison between Unknown and I4
		//IL_0004: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		for (EquipmentIndex val = EquipmentIndex.Weapon0; (int)val <= 3; val = (EquipmentIndex)(val + 1))
		{
			if (val != currentSlot && TryGetWeapon(eq, val, out var weapon) && HasAnyUsageClass(weapon, PreferTwoHandedClasses))
			{
				return val;
			}
		}
		return EquipmentIndex.None;
	}

	private static int FindUsageIndex(MissionWeapon weapon, HashSet<WeaponClass> classes)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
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
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Invalid comparison between Unknown and I4
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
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
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Invalid comparison between Unknown and I4
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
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
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Invalid comparison between Unknown and I4
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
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
		//IL_0004: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Invalid comparison between Unknown and I4
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Invalid comparison between Unknown and I4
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
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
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
		agent.SetWieldedItemIndexAsClient(HandIndex.MainHand, slot, true, false, num);
		return true;
	}

	private static bool SetMainHandUsage(Agent agent, EquipmentIndex slot, int usageIndex)
	{
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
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
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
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

	private static bool IsUsageIndexValid(MissionWeapon weapon, int usageIndex)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		if (usageIndex >= 0)
		{
			return usageIndex < GetUsageCountSafe(weapon);
		}
		return false;
	}

	private static WeaponComponentData? GetUsageSafe(MissionWeapon weapon, int usageIndex)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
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
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		WeaponComponentData? usageSafe = GetUsageSafe(weapon, usageIndex);
		if (usageSafe != null)
		{
			return classes.Contains(usageSafe.WeaponClass);
		}
		return false;
	}

	private static bool IsCurrentUsageIndex(MissionWeapon weapon, int usageIndex)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		if (IsUsageIndexValid(weapon, usageIndex))
		{
			return weapon.CurrentUsageIndex == usageIndex;
		}
		return false;
	}

	private static void SuppressPolearmSelection(Agent agent)
	{
		if (agent != null && agent.IsActive() && agent.IsAIControlled && !agent.IsMainAgent)
		{
			AgentDrivenProperties agentDrivenProperties = agent.AgentDrivenProperties;
			if (agentDrivenProperties != null && !(agentDrivenProperties.AiWeaponFavorMultiplierPolearm <= 0f))
			{
				agentDrivenProperties.AiWeaponFavorMultiplierPolearm = 0f;
				agent.UpdateCustomDrivenProperties();
				agent.InvalidateAIWeaponSelections();
			}
		}
	}

	private bool HasNearbyEnemyCavalry(Agent agent, float range)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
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
		if (_isCombatMission.HasValue)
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
			foreach (KeyValuePair<int, EquipmentIndex> item in _throwNoMeleeFixed)
			{
				Agent val = mission.FindAgentWithIndex(item.Key);
				if (val == null || !val.IsActive())
				{
					list.Add(item.Key);
				}
			}
			foreach (int item2 in list)
			{
				_throwNoMeleeFixed.Remove(item2);
			}
			list.Clear();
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
			list.Clear();
			foreach (KeyValuePair<int, float> item5 in _lastPreferTwoHandedSwitchTime)
			{
				Agent val3 = mission.FindAgentWithIndex(item5.Key);
				if (val3 == null || !val3.IsActive())
				{
					list.Add(item5.Key);
				}
			}
			foreach (int item6 in list)
			{
				_lastPreferTwoHandedSwitchTime.Remove(item6);
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] AutoMeleeWeaponSwitch cleanup error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			DiagnosticLog.Exception("AUTO_CLEAN", ex);
		}
	}

	public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
	{
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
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
			_throwNoMeleeFixed.Remove(agent.Index);
			_lastSwitchTime.Remove(agent.Index);
			_lastPreferTwoHandedSwitchTime.Remove(agent.Index);
			_twoHandedPreferenceStates.Remove(agent.Index);
		}
	}

	public override void OnRemoveBehavior()
	{
		_throwNoMeleeFixed.Clear();
		_lastSwitchTime.Clear();
		_lastPreferTwoHandedSwitchTime.Clear();
		_twoHandedPreferenceStates.Clear();
		_cavalryCache.Clear();
		DiagnosticLog.Write("MISSION", "AutoMeleeWeaponSwitch removed; state cleared");
		base.OnRemoveBehavior();
	}
}
