using System;
using System.Collections.Generic;
using MCM.Abstractions.Base.Global;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ComponentInterfaces;

namespace SoldierBehaviorTweaks;

public class BannerPickupBehavior : MissionBehavior
{
	private const float CheckInterval = 0.75f;

	private const float SearchRadius = 35f;

	private const float PickupRadius = 2.2f;

	private const float SearcherReassignRadius = 6f;

	private readonly Dictionary<UIntPtr, int> _assignedAgentByBanner = new Dictionary<UIntPtr, int>();

	private float _elapsed;

	private bool? _conflictModDetected;

	public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;

	public override void OnMissionTick(float dt)
	{
		//IL_01b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_01be: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_022b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0230: Unknown result type (might be due to invalid IL or missing references)
		//IL_0234: Unknown result type (might be due to invalid IL or missing references)
		//IL_0239: Unknown result type (might be due to invalid IL or missing references)
		//IL_023d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0207: Unknown result type (might be due to invalid IL or missing references)
		Mission mission = base.Mission;
		if (mission == null)
		{
			return;
		}
		if (mission.MissionEnded)
		{
			ReleaseAllSearchers(mission);
		}
		else
		{
			if (!mission.IsLoadingFinished)
			{
				return;
			}
			SoldierBehaviorTweaksSettings? instance = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
			if (instance != null && !instance.EnableBannerPickup)
			{
				ReleaseAllSearchers(mission);
				return;
			}
			_elapsed += dt;
			if (_elapsed < 0.75f)
			{
				return;
			}
			_elapsed = 0f;
			if (instance != null && instance.ConflictStrategy == ConflictStrategy.Yield)
			{
				if (!_conflictModDetected.HasValue)
				{
					_conflictModDetected = MissionBehaviorHelper.IsConflictModActive(mission);
				}
				if (_conflictModDetected.Value)
				{
					ReleaseAllSearchers(mission);
					return;
				}
			}
			BannerBearerLogic missionBehavior = mission.GetMissionBehavior<BannerBearerLogic>();
			if (missionBehavior == null)
			{
				ReleaseAllSearchers(mission);
				return;
			}
			AgentMarkingSystem missionBehavior2 = mission.GetMissionBehavior<AgentMarkingSystem>();
			if (missionBehavior2 != null)
			{
				try
				{
					PruneAssignments(mission, missionBehavior2);
					List<SpawnedItemEntity> list = new List<SpawnedItemEntity>();
					foreach (MissionObject item in (List<MissionObject>)(object)mission.ActiveMissionObjects)
					{
						SpawnedItemEntity? val = item as SpawnedItemEntity;
						if (val != null && !val.IsRemoved && !((MissionObject)val).IsDisabled && !((UsableMissionObject)val).IsDeactivated && val.IsBanner())
						{
							list.Add(val);
						}
					}
					HashSet<UIntPtr> hashSet = new HashSet<UIntPtr>();
					foreach (SpawnedItemEntity item2 in list)
					{
						if (!mission.MissionEnded && item2 != null && !item2.IsRemoved && !((MissionObject)item2).IsDisabled && !((UsableMissionObject)item2).IsDeactivated && TryGetBannerEntity(item2, out var bannerEntity))
						{
							UIntPtr pointer = bannerEntity.Pointer;
							hashSet.Add(pointer);
							Vec3 val2 = bannerEntity.GlobalPosition;
							Vec2 asVec = val2.AsVec2;
							Formation formationFromBanner = missionBehavior.GetFormationFromBanner(item2);
							if (!IsEligibleFormation(formationFromBanner, instance) || !missionBehavior.IsFormationBanner(formationFromBanner, item2))
							{
								ReleaseAssignedSearcher(mission, pointer);
							}
							else
							{
								Agent? val3 = GetAssignedSearcher(pointer, formationFromBanner, mission, missionBehavior2);
								if (val3 == null)
								{
									val3 = FindBestSearcher(formationFromBanner, asVec, missionBehavior2);
									if (val3 == null)
									{
										continue;
									}
									_assignedAgentByBanner[pointer] = val3.Index;
								}
								val2 = val3.Position;
								Vec2 asVec2 = val2.AsVec2;
								float num = asVec2.Distance(asVec);
								if (num <= 2.2f)
								{
									TryPickUpBanner(val3, mission, item2, pointer);
								}
								else if (num <= 41f)
								{
									SendSearcherToBanner(val3, mission, item2);
								}
								else
								{
									ReleaseSearcher(val3, pointer);
								}
							}
						}
					}
					ReleaseAssignmentsForMissingBanners(mission, hashSet);
					return;
				}
				catch (Exception ex)
				{
					Debug.Print("[SoldierBehaviorTweaks] BannerPickupBehavior tick error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
					return;
				}
			}
			ReleaseAllSearchers(mission);
		}
	}

	private static bool IsEligibleFormation(Formation? formation, SoldierBehaviorTweaksSettings? settings)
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
		if ((settings == null || settings.FriendOnlyBannerPickup) && !team.IsPlayerTeam && !team.IsPlayerAlly)
		{
			return false;
		}
		if ((team.IsPlayerTeam || team.IsPlayerAlly) && formation.IsAIControlled)
		{
			return false;
		}
		return true;
	}

	private void PruneAssignments(Mission mission, AgentMarkingSystem marking)
	{
		List<KeyValuePair<UIntPtr, int>> list = new List<KeyValuePair<UIntPtr, int>>();
		foreach (KeyValuePair<UIntPtr, int> item in _assignedAgentByBanner)
		{
			if (!marking.ActiveAgentsByIndex.TryGetValue(item.Value, out Agent value) || value == null || !value.IsActive())
			{
				list.Add(item);
			}
		}
		foreach (KeyValuePair<UIntPtr, int> item2 in list)
		{
			Agent searcher = mission.FindAgentWithIndex(item2.Value);
			ReleaseSearcher(searcher, item2.Key);
		}
	}

	private Agent? GetAssignedSearcher(UIntPtr bannerKey, Formation formation, Mission mission, AgentMarkingSystem marking)
	{
		if (!_assignedAgentByBanner.TryGetValue(bannerKey, out var value))
		{
			return null;
		}
		if (!marking.ActiveAgentsByIndex.TryGetValue(value, out Agent value2))
		{
			ReleaseSearcher(mission.FindAgentWithIndex(value), bannerKey);
			return null;
		}
		if (!IsEligibleSearcher(value2, formation))
		{
			ReleaseSearcher(value2, bannerKey);
			return null;
		}
		return value2;
	}

	private static bool TryGetBannerEntity(SpawnedItemEntity spawnedItem, out WeakGameEntity bannerEntity)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		bannerEntity = ((ScriptComponentBehavior)spawnedItem).GameEntity;
		if (!bannerEntity.IsValid)
		{
			bannerEntity = ((UsableMissionObject)spawnedItem).GameEntityWithWorldPosition.GameEntity;
		}
		return bannerEntity.IsValid;
	}

	private void ReleaseAssignedSearcher(Mission? mission, UIntPtr bannerKey)
	{
		if (_assignedAgentByBanner.TryGetValue(bannerKey, out var value))
		{
			Agent? searcher = mission?.FindAgentWithIndex(value);
			ReleaseSearcher(searcher, bannerKey);
		}
	}

	private void ReleaseAssignmentsForMissingBanners(Mission mission, HashSet<UIntPtr> activeBannerKeys)
	{
		List<UIntPtr> list = new List<UIntPtr>();
		foreach (UIntPtr key in _assignedAgentByBanner.Keys)
		{
			if (!activeBannerKeys.Contains(key))
			{
				list.Add(key);
			}
		}
		foreach (UIntPtr item in list)
		{
			ReleaseAssignedSearcher(mission, item);
		}
	}

	private static Agent? FindBestSearcher(Formation formation, Vec2 bannerPosition, AgentMarkingSystem marking)
	{
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		Agent? val = null;
		int num = 0;
		float num2 = 35f;
		BattleBannerBearersModel battleBannerBearersModel = MissionGameModels.Current.BattleBannerBearersModel;
		foreach (Agent value in marking.ActiveAgentsByIndex.Values)
		{
			if (!IsEligibleSearcher(value, formation))
			{
				continue;
			}
			Vec3 position = value.Position;
			Vec2 asVec = position.AsVec2;
			float num3 = asVec.Distance(bannerPosition);
			if (!(num3 > 35f))
			{
				int agentBannerBearingPriority = battleBannerBearersModel.GetAgentBannerBearingPriority(value);
				if (agentBannerBearingPriority > 0 && (val == null || agentBannerBearingPriority > num || (agentBannerBearingPriority == num && num3 < num2)))
				{
					val = value;
					num = agentBannerBearingPriority;
					num2 = num3;
				}
			}
		}
		return val;
	}

	private static bool IsEligibleSearcher(Agent? agent, Formation formation)
	{
		if (formation == null || formation.Team == null || formation.Team.Mission == null)
		{
			return false;
		}
		if (agent == null || !agent.IsActive())
		{
			return false;
		}
		if (agent.Mission != formation.Team.Mission)
		{
			return false;
		}
		if (agent.Formation != formation)
		{
			return false;
		}
		if (!agent.IsAIControlled || agent.IsMainAgent)
		{
			return false;
		}
		if (agent.Banner != null)
		{
			return false;
		}
		BattleBannerBearersModel battleBannerBearersModel = MissionGameModels.Current.BattleBannerBearersModel;
		if (battleBannerBearersModel.CanAgentPickUpAnyBanner(agent))
		{
			return battleBannerBearersModel.CanAgentBecomeBannerBearer(agent);
		}
		return false;
	}

	private static void SendSearcherToBanner(Agent searcher, Mission mission, SpawnedItemEntity spawnedItem)
	{
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		if (!mission.MissionEnded && searcher.IsActive() && searcher.Mission == mission && !spawnedItem.IsRemoved && !((MissionObject)spawnedItem).IsDisabled && !((UsableMissionObject)spawnedItem).IsDeactivated)
		{
			WeakGameEntity gameEntity = ((ScriptComponentBehavior)spawnedItem).GameEntity;
			if (!gameEntity.IsValid)
			{
				gameEntity = ((UsableMissionObject)spawnedItem).GameEntityWithWorldPosition.GameEntity;
			}
			if (gameEntity.IsValid)
			{
				Vec3 globalPosition = gameEntity.GlobalPosition;
				WorldPosition val = new WorldPosition(mission.Scene, globalPosition);
				searcher.SetScriptedPosition(ref val, false, AIScriptedFrameFlags.GoToPosition);
			}
		}
	}

	private void TryPickUpBanner(Agent searcher, Mission mission, SpawnedItemEntity spawnedItem, UIntPtr bannerKey)
	{
		try
		{
			if (mission.MissionEnded || !searcher.IsActive() || searcher.Mission != mission || searcher.Formation == null || spawnedItem.IsRemoved || ((MissionObject)spawnedItem).IsDisabled || ((UsableMissionObject)spawnedItem).IsDeactivated)
			{
				ReleaseSearcher(searcher, bannerKey);
			}
			else if (searcher.CanQuickPickUp(spawnedItem))
			{
				try
				{
					bool flag = default;
					searcher.OnItemPickup(spawnedItem, EquipmentIndex.ExtraWeaponSlot, out flag);
					mission.GetMissionBehavior<AgentMarkingSystem>()?.QueueBannerRefresh(searcher.Formation);
					return;
				}
				finally
				{
					ReleaseSearcher(searcher, bannerKey);
				}
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Banner pickup error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	private void ReleaseSearcher(Agent? searcher, UIntPtr bannerKey)
	{
		try
		{
			if (searcher != null && searcher.IsActive())
			{
				searcher.DisableScriptedMovement();
			}
		}
		catch
		{
		}
		_assignedAgentByBanner.Remove(bannerKey);
	}

	private void ReleaseAllSearchers(Mission? mission)
	{
		HashSet<int> hashSet = new HashSet<int>(_assignedAgentByBanner.Values);
		try
		{
			foreach (int item in hashSet)
			{
				try
				{
					Agent? val = mission?.FindAgentWithIndex(item);
					if (val != null && val.IsActive())
					{
						val.DisableScriptedMovement();
					}
				}
				catch (Exception ex)
				{
					Debug.Print("[SoldierBehaviorTweaks] Searcher release error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
				}
			}
		}
		finally
		{
			_assignedAgentByBanner.Clear();
		}
	}

	public override void OnRemoveBehavior()
	{
		ReleaseAllSearchers(base.Mission);
		_conflictModDetected = null;
		base.OnRemoveBehavior();
	}

	protected override void OnEndMission()
	{
		ReleaseAllSearchers(base.Mission);
		_conflictModDetected = null;
		base.OnEndMission();
	}
}
