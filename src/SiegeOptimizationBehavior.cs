using System;
using System.Collections.Generic;
using System.Linq;
using MCM.Abstractions.Base.Global;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SoldierBehaviorTweaks;

internal sealed class SiegeOptimizationBehavior : MissionBehavior
{
	private struct GateGuideState
	{
		public WorldPosition Target;

		public float ExpireTime;

		public float NextInsideCheckTime;
	}

	private struct GateAttackState
	{
		public CastleGate TargetGate;
	}

	private readonly PeriodicCheck _siegeCheck = new(0.19f, 0.25f);

	private const float GateGuideDuration = 90f;

	private const float InsideCheckInterval = 1f;

	private const float InsideCompletionThreshold = 0.88f;

	private const float GateTargetPushDistance = 10f;

	private readonly Dictionary<Formation, GateGuideState> _guidedFormations = new Dictionary<Formation, GateGuideState>();

	private readonly Dictionary<Formation, GateAttackState> _gateAttackFormations = new Dictionary<Formation, GateAttackState>();

	private OrderController? _subscribedOrderController;

	private float _elapsedTime;

	internal BattleTiming? Timing { get; set; }

	public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;

	public override void OnMissionTick(float dt)
	{
		base.OnMissionTick(dt);
		_elapsedTime += dt;
		TrySubscribeOrderController();
		if (!_siegeCheck.Due(dt) || (_guidedFormations.Count == 0 && _gateAttackFormations.Count == 0))
			return;
		using var sample = Timing?.Measure(BattleWork.Siege);
		try
		{
			TickGuidedFormations();
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] SiegeOptimizationBehavior tick error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	public override void OnRemoveBehavior()
	{
		Cleanup();
		base.OnRemoveBehavior();
	}

	protected override void OnEndMission()
	{
		Cleanup();
		base.OnEndMission();
	}

	private void TrySubscribeOrderController()
	{
		if (_subscribedOrderController != null || base.Mission == null || !base.Mission.IsSiegeBattle)
		{
			return;
		}
		Team playerTeam = base.Mission.PlayerTeam;
		OrderController? controller = ((playerTeam != null) ? playerTeam.PlayerOrderController : null);
		if (controller == null)
		{
			return;
		}
		controller.OnOrderIssued += OnPlayerOrderIssued;
		_subscribedOrderController = controller;
	}

	private void Cleanup()
	{
		if (_subscribedOrderController != null)
		{
			_subscribedOrderController.OnOrderIssued -= OnPlayerOrderIssued;
			_subscribedOrderController = null;
		}
		foreach (Formation formation in _guidedFormations.Keys.ToList())
		{
			StopUsingSiegeMachines(formation);
		}
		foreach (Formation formation in _gateAttackFormations.Keys.ToList())
		{
			StopUsingSiegeMachines(formation);
		}
		_guidedFormations.Clear();
		_gateAttackFormations.Clear();
	}

	internal static bool IsGuidanceOrder(OrderType order)
	{
		// ChargeWithTarget (5) enters the charge path. Advance (12) cancels guidance.
		return order == OrderType.Charge || order == OrderType.ChargeWithTarget || order == OrderType.AttackEntity;
	}

	private void OnPlayerOrderIssued(OrderType orderType, MBReadOnlyList<Formation> appliedFormations, OrderController orderController, params object[] delegateParams)
	{
		if (!IsGuidanceOrder(orderType))
		{
			if (appliedFormations == null)
			{
				return;
			}
			foreach (Formation formation in (List<Formation>)(object)appliedFormations)
			{
				CancelGuidance(formation);
				CancelGateAttack(formation);
			}
			return;
		}
		if (!IsEnabled() || base.Mission == null || !base.Mission.IsSiegeBattle || base.Mission.IsMissionEnding || appliedFormations == null)
		{
			return;
		}
		if (orderType == OrderType.AttackEntity)
		{
			CastleGate? targetGate = ExtractCastleGate(delegateParams);
			foreach (Formation formation in (List<Formation>)(object)appliedFormations)
			{
				try
				{
					if (!TryStartExplicitInnerGateAttack(formation, targetGate))
					{
						ForgetGuidance(formation);
						ForgetGateAttack(formation);
					}
				}
				catch (Exception ex)
				{
					Debug.Print("[SoldierBehaviorTweaks] Siege inner-gate order error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
					ForgetGuidance(formation);
					ForgetGateAttack(formation);
				}
			}
			return;
		}
		foreach (Formation formation in (List<Formation>)(object)appliedFormations)
		{
			try
			{
				CancelGateAttack(formation);
				if (!TryGuideFormationThroughGate(formation))
				{
					CancelGuidance(formation);
				}
			}
			catch (Exception ex)
			{
				Debug.Print("[SoldierBehaviorTweaks] Siege guide order error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
				CancelGuidance(formation);
				CancelGateAttack(formation);
			}
		}
	}

	private void TickGuidedFormations()
	{
		TickGateAttackFormations();
		if (_guidedFormations.Count == 0)
		{
			return;
		}
		if (!IsEnabled() || base.Mission == null || !base.Mission.IsSiegeBattle || base.Mission.IsMissionEnding)
		{
			ReleaseAllGuidedFormations();
			return;
		}
		foreach (Formation formation in _guidedFormations.Keys.ToList())
		{
			try
			{
				if (!_guidedFormations.TryGetValue(formation, out GateGuideState state))
				{
					continue;
				}
				if (!IsFormationEligible(formation))
				{
					_guidedFormations.Remove(formation);
					continue;
				}
				Team? team = formation.Team;
				TeamAISiegeComponent? siege = ((team != null) ? (team.TeamAI as TeamAISiegeComponent) : null);
				if (siege == null)
				{
					FinishGuidance(formation);
					continue;
				}
				if (siege.InnerGate != null && IsUsableOpenGate(siege.OuterGate) && !IsUsableOpenGate(siege.InnerGate))
				{
					if (!IsFormationMostlyInsideCastle(formation) && IsGateAttackable(siege.InnerGate) && TryStartExplicitInnerGateAttack(formation, siege.InnerGate))
					{
						continue;
					}
					FinishGuidance(formation);
					continue;
				}
				if (!TryGetOpenGateRoute(siege, formation, out WorldPosition target))
				{
					FinishGuidance(formation);
					continue;
				}
				state.Target = target;
				_guidedFormations[formation] = state;
				if (_elapsedTime >= state.NextInsideCheckTime)
				{
					state.NextInsideCheckTime = _elapsedTime + InsideCheckInterval;
					_guidedFormations[formation] = state;
					if (IsFormationMostlyInsideCastle(formation))
					{
						FinishGuidance(formation);
						continue;
					}
				}
				if (_elapsedTime >= state.ExpireTime)
				{
					FinishGuidance(formation);
					continue;
				}
				formation.SetMovementOrder(MovementOrder.MovementOrderMove(state.Target));
			}
			catch (Exception ex)
			{
				Debug.Print("[SoldierBehaviorTweaks] Siege guide tick error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
				_guidedFormations.Remove(formation);
			}
		}
	}

	private bool TryGuideFormationThroughGate(Formation? formation)
	{
		if (formation == null || !IsFormationEligible(formation) || IsFormationMostlyInsideCastle(formation))
		{
			return false;
		}
		Team? team = formation.Team;
		TeamAISiegeComponent? siege = ((team != null) ? (team.TeamAI as TeamAISiegeComponent) : null);
		if (siege == null)
		{
			return false;
		}
		if (!IsUsableOpenGate(siege.OuterGate))
		{
			return false;
		}
		if (siege.InnerGate != null && !IsUsableOpenGate(siege.InnerGate))
		{
			if (!IsGateAttackable(siege.InnerGate))
			{
				return false;
			}
			return TryStartExplicitInnerGateAttack(formation, siege.InnerGate);
		}
		if (!TryGetOpenGateRoute(siege, formation, out WorldPosition target))
		{
			return false;
		}
		StopUsingSiegeMachines(formation);
		try
		{
			formation.SetMovementOrder(MovementOrder.MovementOrderMove(target));
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Siege guide start error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			return false;
		}
		_guidedFormations[formation] = new GateGuideState
		{
			Target = target,
			ExpireTime = _elapsedTime + GateGuideDuration,
			NextInsideCheckTime = _elapsedTime + InsideCheckInterval
		};
		if (DiagnosticLog.CanWrite)
			DiagnosticLog.Write("SIEGE", "guide start formation=" + formation.Index);
		return true;
	}

	private bool TryGetOpenGateRoute(TeamAISiegeComponent siege, Formation formation, out WorldPosition target)
	{
		target = WorldPosition.Invalid;
		if (siege == null || formation == null)
		{
			return false;
		}
		CastleGate? outerGate = siege.OuterGate;
		CastleGate? innerGate = siege.InnerGate;
		if (!IsUsableOpenGate(outerGate))
		{
			return false;
		}
		if (innerGate != null && !IsUsableOpenGate(innerGate))
		{
			return false;
		}
		CastleGate? gateTarget = innerGate ?? outerGate;
		try
		{
			target = GetPushedGateTarget(outerGate, gateTarget, formation);
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Siege gate target error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			target = WorldPosition.Invalid;
		}
		return target.IsValid;
	}

	private CastleGate? ExtractCastleGate(object[] delegateParams)
	{
		if (delegateParams == null)
		{
			return null;
		}
		foreach (object parameter in delegateParams)
		{
			CastleGate? gate = parameter as CastleGate;
			if (gate != null)
			{
				return gate;
			}
		}
		return null;
	}

	private bool TryStartExplicitInnerGateAttack(Formation? formation, CastleGate? targetGate)
	{
		if (formation == null || !IsFormationEligible(formation) || targetGate == null || !IsGateAttackable(targetGate))
		{
			return false;
		}
		Team? team = formation.Team;
		TeamAISiegeComponent? siege = ((team != null) ? (team.TeamAI as TeamAISiegeComponent) : null);
		if (siege == null || siege.InnerGate == null || targetGate != siege.InnerGate)
		{
			return false;
		}
		if (!IsUsableOpenGate(siege.OuterGate) || IsUsableOpenGate(siege.InnerGate))
		{
			return false;
		}
		StopUsingSiegeMachinesExceptTarget(formation, targetGate, preserveAttackEntity: true);
		_guidedFormations.Remove(formation);
		_gateAttackFormations[formation] = new GateAttackState
		{
			TargetGate = targetGate
		};
		try
		{
			formation.SetMovementOrder(MovementOrder.MovementOrderAttackEntity(GameEntity.CreateFromWeakEntity(((ScriptComponentBehavior)targetGate).GameEntity), false));
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Siege inner-gate attack error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			_gateAttackFormations.Remove(formation);
			return false;
		}
		if (DiagnosticLog.CanWrite)
			DiagnosticLog.Write("SIEGE", "inner gate attack formation=" + formation.Index);
		return true;
	}

	private void TickGateAttackFormations()
	{
		if (_gateAttackFormations.Count == 0)
		{
			return;
		}
		if (!IsEnabled() || base.Mission == null || !base.Mission.IsSiegeBattle || base.Mission.IsMissionEnding)
		{
			ReleaseAllGateAttackFormations();
			return;
		}
		foreach (Formation formation in _gateAttackFormations.Keys.ToList())
		{
			try
			{
				if (!_gateAttackFormations.TryGetValue(formation, out GateAttackState state))
				{
					continue;
				}
				CastleGate? targetGate = state.TargetGate;
				if (!IsFormationEligible(formation) || targetGate == null || !IsGateAttackable(targetGate))
				{
					CancelGateAttack(formation);
					continue;
				}
				Team? team = formation.Team;
				TeamAISiegeComponent? siege = ((team != null) ? (team.TeamAI as TeamAISiegeComponent) : null);
				if (siege == null || !IsUsableOpenGate(siege.OuterGate))
				{
					CancelGateAttack(formation);
					continue;
				}
				if (targetGate.IsGateOpen)
				{
					_gateAttackFormations.Remove(formation);
					StopUsingSiegeMachines(formation);
					if (!TryGuideFormationThroughGate(formation))
					{
						formation.SetMovementOrder(MovementOrder.MovementOrderCharge);
					}
					continue;
				}
				if (formation.AttackEntityOrderSecondaryDetachment == null)
				{
					formation.SetMovementOrder(MovementOrder.MovementOrderAttackEntity(GameEntity.CreateFromWeakEntity(((ScriptComponentBehavior)targetGate).GameEntity), false));
				}
			}
			catch (Exception ex)
			{
				Debug.Print("[SoldierBehaviorTweaks] Siege gate attack tick error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
				CancelGateAttack(formation);
			}
		}
	}

	private WorldPosition GetPushedGateTarget(CastleGate? outerGate, CastleGate? gateTarget, Formation? formation)
	{
		if (outerGate == null || gateTarget == null || formation == null)
		{
			return WorldPosition.Invalid;
		}
		WorldFrame middleFrame = gateTarget.MiddleFrame;
		WorldPosition origin = middleFrame.Origin;
		if (!origin.IsValid)
		{
			return origin;
		}
		Vec2 direction = Vec2.Invalid;
		if (gateTarget != outerGate)
		{
			WorldFrame outerFrame = outerGate.MiddleFrame;
			if (outerFrame.Origin.IsValid)
			{
				direction = middleFrame.Origin.AsVec2 - outerFrame.Origin.AsVec2;
			}
		}
		if (!direction.IsValid || direction.LengthSquared < 0.01f)
		{
			Vec2 forward = middleFrame.Rotation.f.AsVec2;
			if (forward.IsValid && forward.LengthSquared > 0.01f)
			{
				Vec2 forwardPoint = origin.AsVec2 + forward.Normalized() * GateTargetPushDistance;
				Vec2 backwardPoint = origin.AsVec2 - forward.Normalized() * GateTargetPushDistance;
				WorldPosition median = formation.CachedMedianPosition;
				if (median.IsValid)
				{
					Vec2 medianVec = median.AsVec2;
					direction = ((forwardPoint.DistanceSquared(medianVec) >= backwardPoint.DistanceSquared(medianVec)) ? forward : (-forward));
				}
				else
				{
					direction = -forward;
				}
			}
		}
		if (direction.IsValid && direction.LengthSquared > 0.01f)
		{
			origin.SetVec2(origin.AsVec2 + direction.Normalized() * GateTargetPushDistance);
		}
		return origin;
	}

	private bool IsGateAttackable(CastleGate? gate)
	{
		if (gate == null || ((UsableMachine)gate).IsDeactivated)
		{
			return false;
		}
		return gate.GameEntity.IsValid;
	}

	private bool IsUsableOpenGate(CastleGate? gate)
	{
		return gate != null && IsGateAttackable(gate) && gate.IsGateOpen;
	}

	private bool IsFormationEligible(Formation? formation)
	{
		if (formation == null || formation.CountOfUnits <= 0 || formation.IsAIControlled)
		{
			return false;
		}
		Team? team = formation.Team;
		if (team == null || team.Side != TaleWorlds.Core.BattleSideEnum.Attacker)
		{
			return false;
		}
		if (!team.IsPlayerTeam)
		{
			return team.IsPlayerAlly;
		}
		return true;
	}

	private void FinishGuidance(Formation formation)
	{
		try
		{
			StopUsingSiegeMachines(formation);
			if (formation.CountOfUnits > 0)
			{
				formation.SetMovementOrder(MovementOrder.MovementOrderCharge);
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Siege guide finish error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
		_guidedFormations.Remove(formation);
		if (DiagnosticLog.CanWrite)
			DiagnosticLog.Write("SIEGE", "guide finish formation=" + formation.Index);
	}

	private void CancelGuidance(Formation formation)
	{
		if (!_guidedFormations.ContainsKey(formation))
		{
			return;
		}
		StopUsingSiegeMachines(formation);
		_guidedFormations.Remove(formation);
	}

	private void CancelGateAttack(Formation formation)
	{
		if (!_gateAttackFormations.ContainsKey(formation))
		{
			return;
		}
		StopUsingSiegeMachines(formation);
		_gateAttackFormations.Remove(formation);
	}

	private void ForgetGuidance(Formation formation)
	{
		_guidedFormations.Remove(formation);
	}

	private void ForgetGateAttack(Formation formation)
	{
		_gateAttackFormations.Remove(formation);
	}

	private void ReleaseAllGuidedFormations()
	{
		foreach (Formation formation in _guidedFormations.Keys.ToList())
		{
			FinishGuidance(formation);
		}
		_guidedFormations.Clear();
	}

	private void ReleaseAllGateAttackFormations()
	{
		foreach (Formation formation in _gateAttackFormations.Keys.ToList())
		{
			CancelGateAttack(formation);
		}
		_gateAttackFormations.Clear();
	}

	private void StopUsingSiegeMachines(Formation? formation)
	{
		StopUsingSiegeMachinesExceptTarget(formation, null, preserveAttackEntity: false);
	}

	private void StopUsingSiegeMachinesExceptTarget(Formation? formation, CastleGate? preserveGate, bool preserveAttackEntity)
	{
		if (formation == null)
		{
			return;
		}
		Team? team = formation.Team;
		TeamAISiegeComponent? siege = ((team != null) ? (team.TeamAI as TeamAISiegeComponent) : null);
		if (siege == null)
		{
			return;
		}
		try
		{
			if (siege.InnerGate != null && siege.InnerGate != preserveGate && ((UsableMachine)siege.InnerGate).IsUsedByFormation(formation))
			{
				ModuleExtensions.StopUsingMachine(formation, (UsableMachine)(object)siege.InnerGate, true);
			}
			if (siege.OuterGate != null && siege.OuterGate != preserveGate && ((UsableMachine)siege.OuterGate).IsUsedByFormation(formation))
			{
				ModuleExtensions.StopUsingMachine(formation, (UsableMachine)(object)siege.OuterGate, true);
			}
			if (siege.Ladders != null)
			{
				foreach (SiegeLadder ladder in (List<SiegeLadder>)(object)siege.Ladders)
				{
					if (ladder != null && ((UsableMachine)ladder).IsUsedByFormation(formation))
					{
						ModuleExtensions.StopUsingMachine(formation, (UsableMachine)(object)ladder, true);
					}
				}
			}
			if (!preserveAttackEntity && formation.AttackEntityOrderSecondaryDetachment != null)
			{
				formation.DisbandAttackEntityDetachment();
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] SiegeOptimizationBehavior detach cleanup error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	private bool IsFormationMostlyInsideCastle(Formation formation)
	{
		if (formation == null || formation.CountOfUnits <= 0)
		{
			return true;
		}
		try
		{
			FormationQuerySystem? querySystem = formation.QuerySystem;
			int inside = ((querySystem != null) ? querySystem.InsideCastleUnitCountIncludingUnpositioned : 0);
			int required = Math.Max(1, (int)Math.Ceiling((float)formation.CountOfUnits * InsideCompletionThreshold));
			if (inside >= required)
			{
				return true;
			}
			return TeamAISiegeComponent.IsFormationInsideCastle(formation, false, InsideCompletionThreshold);
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Siege inside-castle check error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			return false;
		}
	}

	private bool IsEnabled()
	{
		SoldierBehaviorTweaksSettings? settings = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
		if (settings == null)
		{
			return true;
		}
		if (MissionBehaviorHelper.Strategy(Mission, settings) == ConflictStrategy.Yield)
		{
			return false;
		}
		return settings.EnableSiegeOptimization;
	}
}
