using System;
using System.Collections.Generic;
using MCM.Abstractions.Base.Global;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SoldierBehaviorTweaks;

public class BannerBearerDefenseGuard : MissionBehavior
{
	private readonly PeriodicCheck _guardCheck = new(1.3f, 1f);

	private const float RearDistance = 1f;

	private const float LooseRearSideOffsetMin = 1.2f;

	private const float ChargePushDistance = 3f;

	private const float ChargeEnemyMaxDist = 10f;

	private readonly Dictionary<Agent, float> _protectedBearers = new();
	private readonly HashSet<Agent> _movedBearers = new();

	private readonly Dictionary<Formation, Action<Formation, MovementOrder.MovementOrderEnum>> _orderGuards = new Dictionary<Formation, Action<Formation, MovementOrder.MovementOrderEnum>>();

	private readonly HashSet<Formation> _guardedFormations = new HashSet<Formation>();

	private readonly HashSet<Formation> _pendingBearerRelease = new HashSet<Formation>();

	internal BattleTiming? Timing { get; set; }

	public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;

	private void EnsureOrderGuard(Formation formation)
	{
		if (formation == null || !_guardedFormations.Add(formation))
		{
			return;
		}
		Action<Formation, MovementOrder.MovementOrderEnum> action = (Formation f, MovementOrder.MovementOrderEnum orderEnum) =>
		{
			try
			{
				if (f != null && f.CountOfUnits > 0)
				{
					_pendingBearerRelease.Add(f);
				}
			}
			catch (Exception ex)
			{
				Debug.Print("[SoldierBehaviorTweaks] OrderGuard cleanup error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			}
		};
		_orderGuards[formation] = action;
		formation.OnBeforeMovementOrderApplied += action;
	}

	public override void OnMissionTick(float dt)
	{
		Mission mission = base.Mission;
		if (mission == null || mission.MissionEnded || !mission.IsLoadingFinished)
		{
			return;
		}
		if (!_guardCheck.Due(dt))
			return;
		using var sample = Timing?.Measure(BattleWork.Guard);
		SoldierBehaviorTweaksSettings? instance = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
		if (instance?.EnableBannerBearerDefense == false || MissionBehaviorHelper.Strategy(mission, instance) == ConflictStrategy.Yield)
		{
			ReleaseProtection();
			return;
		}
		BannerBearerLogic missionBehavior = mission.GetMissionBehavior<BannerBearerLogic>();
		if (missionBehavior == null)
		{
			return;
		}
		AgentMarkingSystem missionBehavior2 = mission.GetMissionBehavior<AgentMarkingSystem>();
		try
		{
			ReleasePendingBearers(missionBehavior);
			if (missionBehavior2 != null && missionBehavior2.BannerBearerFormations.Count > 0)
			{
				foreach (Formation bannerBearerFormation in missionBehavior2.BannerBearerFormations)
				{
					if (bannerBearerFormation != null && bannerBearerFormation.CountOfUnits > 0 && (instance?.FriendOnlyBannerBearer != true || bannerBearerFormation.Team?.IsPlayerAlly == true))
					{
						EnsureOrderGuard(bannerBearerFormation);
						ProtectBearersInFormation(bannerBearerFormation, missionBehavior);
					}
				}
				return;
			}
			foreach (Team item in (List<Team>)(object)mission.Teams)
			{
				if (item == null || (instance != null && instance.FriendOnlyBannerBearer && !item.IsPlayerAlly))
				{
					continue;
				}
				foreach (Formation item2 in (List<Formation>)(object)item.FormationsIncludingSpecialAndEmpty)
				{
					if (item2 != null && item2.CountOfUnits > 0)
					{
						EnsureOrderGuard(item2);
						ProtectBearersInFormation(item2, missionBehavior);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] BannerBearerDefenseGuard tick error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	private void ProtectBearersInFormation(Formation formation, BannerBearerLogic bannerLogic)
	{
		if (MissionBehaviorHelper.IsPlayerSideFormationDelegated(formation))
		{
			return;
		}
		List<Agent> formationBannerBearers = bannerLogic.GetFormationBannerBearers(formation);
		if (formationBannerBearers == null || formationBannerBearers.Count == 0)
		{
			return;
		}
		foreach (Agent item in formationBannerBearers)
		{
			if (item != null && item.IsActive() && item.IsAIControlled && !item.HasMount)
			{
				if (!_protectedBearers.ContainsKey(item))
					_protectedBearers.Add(item, item.Defensiveness);
				if (item.Defensiveness != 1f)
				{
					item.Defensiveness = 1f;
				}
				KeepBearerAtRear(item, formation);
			}
		}
		ShieldBearerForward(formation);
	}

	private void ReleasePendingBearers(BannerBearerLogic bannerLogic)
	{
		if (_pendingBearerRelease.Count == 0)
		{
			return;
		}
		List<Formation> list = new List<Formation>();
		foreach (Formation item in _pendingBearerRelease)
		{
			if (item != null)
			{
				if (item.CountOfUnits <= 0)
				{
					list.Add(item);
					continue;
				}
				ReleaseBearersInFormation(item, bannerLogic);
				list.Add(item);
			}
		}
		foreach (Formation item2 in list)
		{
			_pendingBearerRelease.Remove(item2);
		}
	}

	private void ReleaseBearersInFormation(Formation formation, BannerBearerLogic bannerLogic)
	{
		try
		{
			List<Agent> formationBannerBearers = bannerLogic.GetFormationBannerBearers(formation);
			if (formationBannerBearers == null)
			{
				return;
			}
			foreach (Agent item in formationBannerBearers)
			{
				if (item != null && item.IsActive() && item.IsAIControlled && !item.HasMount)
				{
					if (!_movedBearers.Remove(item))
						continue;
					item.DisableScriptedMovement();
					if (item.IsActive())
					{
						item.SetMaximumSpeedLimit(-1f, false);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Bearer release error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	private void KeepBearerAtRear(Agent bearer, Formation formation)
	{
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_008d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_0102: Unknown result type (might be due to invalid IL or missing references)
		if (formation == null || formation.Team == null)
		{
			return;
		}
		Mission mission = formation.Team.Mission;
		if (mission == null || mission.MissionEnded || formation.CountOfUnits <= 0 || bearer == null || !bearer.IsActive() || !bearer.IsAIControlled || bearer.HasMount || bearer.Formation != formation)
		{
			return;
		}
		WorldPosition cachedMedianPosition = formation.CachedMedianPosition;
		if (!cachedMedianPosition.IsValid)
		{
			return;
		}
		Vec2 direction = formation.Direction;
		direction.Normalize();
		float num = formation.Depth / 2f + 1f;
		Vec2 val = cachedMedianPosition.AsVec2 - direction * num;
		if (formation.IsLoose)
		{
			float num2 = MBMath.ClampFloat(formation.Interval + formation.UnitDiameter, 1.2f, 3f);
			val += direction.RightVec() * num2;
		}
		Vec3 position = bearer.Position;
		Vec2 val2 = position.AsVec2 - val;
		if (val2.Length < 0.5f)
		{
			return;
		}
		WorldPosition val3 = cachedMedianPosition;
		val3.SetVec2(val);
		if (!mission.MissionEnded && bearer.IsActive() && bearer.Formation == formation)
		{
			bearer.SetScriptedPosition(ref val3, false, AIScriptedFrameFlags.GoToPosition);
			_movedBearers.Add(bearer);
			if (!mission.MissionEnded && bearer.IsActive() && bearer.Formation == formation)
			{
				bearer.SetMaximumSpeedLimit(1f, true);
			}
		}
	}

	private static bool IsFormationCharging(Formation formation)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			MovementOrder readonlyMovementOrderReference = formation.GetReadonlyMovementOrderReference();
			return ((object)readonlyMovementOrderReference/*cast due to constrained. prefix*/).Equals((object)MovementOrder.MovementOrderCharge);
		}
		catch
		{
			return false;
		}
	}

	private static Vec2? GetNearestEnemyDirection(Formation formation, float maxDist)
	{
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Team team = formation.Team;
			Mission? val = team?.Mission;
			if (val == null)
			{
				return null;
			}
			WorldPosition cachedMedianPosition = formation.CachedMedianPosition;
			Vec2 asVec = cachedMedianPosition.AsVec2;
			Vec2? result = null;
			float num = maxDist;
			foreach (Team item in (List<Team>)(object)val.Teams)
			{
				if (item == null || item == formation.Team || !item.IsEnemyOf(formation.Team))
				{
					continue;
				}
				foreach (Formation item2 in (List<Formation>)(object)item.FormationsIncludingSpecialAndEmpty)
				{
					if (item2 != null && item2.CountOfUnits > 0)
					{
						cachedMedianPosition = item2.CachedMedianPosition;
						Vec2 value = cachedMedianPosition.AsVec2 - asVec;
						float length = value.Length;
						if (length < num)
						{
							num = length;
							value.Normalize();
							result = value;
						}
					}
				}
			}
			return result;
		}
		catch
		{
			return null;
		}
	}

	private static void ShieldBearerForward(Formation formation)
	{
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0096: Unknown result type (might be due to invalid IL or missing references)
		//IL_009d: Unknown result type (might be due to invalid IL or missing references)
		if (formation == null || formation.Team == null)
		{
			return;
		}
		Mission mission = formation.Team.Mission;
		if (mission == null || mission.MissionEnded || formation.CountOfUnits <= 0 || !IsFormationCharging(formation))
		{
			return;
		}
		Vec2? nearestEnemyDirection = GetNearestEnemyDirection(formation, 10f);
		if (!nearestEnemyDirection.HasValue)
		{
			return;
		}
		WorldPosition cachedMedianPosition = formation.CachedMedianPosition;
		if (cachedMedianPosition.IsValid)
		{
			Vec2 vec = cachedMedianPosition.AsVec2 + nearestEnemyDirection.Value * 3f;
			cachedMedianPosition.SetVec2(vec);
			if (!mission.MissionEnded && formation.CountOfUnits > 0)
			{
				formation.SetPositioning(cachedMedianPosition, formation.Direction, 1);
			}
		}
	}

	public override void OnAgentDeleted(Agent affectedAgent)
	{
		_protectedBearers.Remove(affectedAgent);
		_movedBearers.Remove(affectedAgent);
	}

	private void ReleaseProtection()
	{
		if (_protectedBearers.Count == 0 && _orderGuards.Count == 0)
			return;
		foreach (var pair in _protectedBearers)
		{
			try
			{
				Agent agent = pair.Key;
				if (!agent.IsActive() || !agent.IsAIControlled || agent.IsMainAgent)
					continue;
				if (agent.Defensiveness == 1f)
					agent.Defensiveness = pair.Value;
				if (_movedBearers.Contains(agent) && agent.Banner != null)
				{
					agent.DisableScriptedMovement();
					agent.SetMaximumSpeedLimit(-1f, false);
				}
			}
			catch (Exception ex) { DiagnosticLog.Exception("BEARER_RELEASE", ex); }
		}
		_protectedBearers.Clear();
		_movedBearers.Clear();
		UnsubscribeOrders();
	}

	private void UnsubscribeOrders()
	{
		foreach (KeyValuePair<Formation, Action<Formation, MovementOrder.MovementOrderEnum>> orderGuard in _orderGuards)
		{
			if (orderGuard.Key != null)
			{
				orderGuard.Key.OnBeforeMovementOrderApplied -= orderGuard.Value;
			}
		}
		_orderGuards.Clear();
		_guardedFormations.Clear();
		_pendingBearerRelease.Clear();
	}

	public override void OnRemoveBehavior()
	{
		UnsubscribeOrders();
		_protectedBearers.Clear();
		_movedBearers.Clear();
		base.OnRemoveBehavior();
	}
}
