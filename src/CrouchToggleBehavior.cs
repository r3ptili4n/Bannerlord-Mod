using System;
using System.Collections.Generic;
using MCM.Abstractions.Base.Global;
using TaleWorlds.Core;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ScreenSystem;

namespace SoldierBehaviorTweaks;

public class CrouchToggleBehavior : MissionBehavior
{
	private readonly HashSet<int> _crouchFormations = new HashSet<int>();

	private GauntletLayer? _popupLayer;

	private ScreenBase? _popupScreen;

	private FormationCrouchPopupVM? _popupVM;

	private bool _popupOpen;

	private bool _pauseStateCaptured;

	private bool _wasPausedBeforePopup;

	private bool? _isCombatMission;

	// Track exact agents rather than reusable indices. Never stand up a pre-existing crouch.
	private readonly HashSet<Agent> _ownedCrouches = new();

	private bool _crouchBootstrapDone;

	private readonly PeriodicCheck _maintenance = new(2.09f, 2f);

	internal BattleTiming? Timing { get; set; }

	public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;

	public bool IsFormationCrouchEnabled(int formationIndex)
	{
		return _crouchFormations.Contains(formationIndex);
	}

	private void SetFormationCrouch(int formationIndex, bool enabled)
	{
		if (enabled)
		{
			_crouchFormations.Add(formationIndex);
		}
		else
		{
			_crouchFormations.Remove(formationIndex);
		}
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

	private bool CanControl(out ConflictStrategy strategy)
	{
		var settings = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
		strategy = MissionBehaviorHelper.Strategy(Mission, settings);
		return Mission != null && !Mission.MissionEnded && settings?.EnableCrouchToggle != false
			&& strategy != ConflictStrategy.Yield;
	}

	public override void OnMissionTick(float dt)
	{
		if (!CanControl(out var strategy))
		{
			if (_crouchBootstrapDone || _popupOpen || _ownedCrouches.Count > 0 || _crouchFormations.Count > 0)
				ResetCrouches();
			return;
		}
		HandleInput();
		MaintainCrouchStates(dt, strategy);
	}

	private void HandleInput()
	{
		if (_popupOpen || !IsCombatMission())
		{
			return;
		}
		bool flag = Input.IsKeyDown(InputKey.LeftControl) || Input.IsKeyDown(InputKey.RightControl);
		if (flag && Input.IsKeyPressed(InputKey.B))
		{
			OpenPopup();
		}
		else
		{
			if (!flag)
			{
				return;
			}
			for (int i = 0; i < 8; i++)
			{
				if (Input.IsKeyPressed(InputKey.D1 + i))
				{
					ToggleFormationCrouchOrAll(i);
				}
			}
		}
	}

	private void ToggleFormationCrouchOrAll(int formationIndex)
	{
		Agent main = Agent.Main;
		if (main == null)
		{
			return;
		}
		Team team = main.Team;
		if (team == null)
		{
			return;
		}
		bool flag = false;
		foreach (Formation item in (List<Formation>)(object)team.FormationsIncludingSpecialAndEmpty)
		{
			if (item != null && item.Index == formationIndex && item.CountOfUnits > 0)
			{
				flag = true;
				break;
			}
		}
		if (flag)
		{
			ToggleFormationCrouch(formationIndex);
		}
		else
		{
			ToggleAllFormationsCrouch();
		}
	}

	private void ToggleAllFormationsCrouch()
	{
		//IL_011c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0121: Unknown result type (might be due to invalid IL or missing references)
		//IL_012b: Expected Obj, but got Unknown
		Agent main = Agent.Main;
		if (main == null)
		{
			return;
		}
		Team team = main.Team;
		if (team == null)
		{
			return;
		}
		List<int> list = new List<int>();
		foreach (Formation item in (List<Formation>)(object)team.FormationsIncludingSpecialAndEmpty)
		{
			if (item != null && item.CountOfUnits > 0 && item.Index >= 0 && item.Index < 8)
			{
				list.Add(item.Index);
			}
		}
		if (list.Count == 0)
		{
			return;
		}
		bool flag = false;
		foreach (int item2 in list)
		{
			if (IsFormationCrouchEnabled(item2))
			{
				flag = true;
				break;
			}
		}
		bool flag2 = !flag;
		foreach (int item3 in list)
		{
			SetFormationCrouch(item3, flag2);
			ApplyFormationCrouchState(team, item3, flag2);
		}
		InformationManager.DisplayMessage(new InformationMessage(flag2 ? "所有编队已蹲下" : "所有编队已站立", Color.ConvertStringToColor("#FFD599FF")));
	}

	private void ToggleFormationCrouch(int formationIndex)
	{
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_0067: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Expected Obj, but got Unknown
		Agent main = Agent.Main;
		if (main != null)
		{
			Team team = main.Team;
			if (team != null)
			{
				bool flag = IsFormationCrouchEnabled(formationIndex);
				SetFormationCrouch(formationIndex, !flag);
				ApplyFormationCrouchState(team, formationIndex, !flag);
				InformationManager.DisplayMessage(new InformationMessage((!flag) ? $"编队{formationIndex + 1}已蹲下" : $"编队{formationIndex + 1}已站立", Color.ConvertStringToColor("#FFD599FF")));
			}
		}
	}

	private void OpenPopup()
	{
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0096: Expected Obj, but got Unknown
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d0: Expected Obj, but got Unknown
		//IL_00e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ec: Expected Obj, but got Unknown
		if (_popupOpen)
		{
			return;
		}
		try
		{
			Agent main = Agent.Main;
			if (main != null)
			{
				int defaultFormationIndex = main.Formation?.Index ?? 0;
				ScreenBase topScreen = ScreenManager.TopScreen;
				if (topScreen != null)
				{
					_popupVM = new FormationCrouchPopupVM(defaultFormationIndex, IsFormationCrouchEnabled);
					_popupVM.OnConfirmed += OnPopupConfirmed;
					_popupVM.OnCancelled += OnPopupCancelled;
					_popupLayer = new GauntletLayer("FormationCrouchPopup", 5000, false);
					((ScreenLayer)_popupLayer).InputRestrictions.SetInputRestrictions(true, InputUsageMask.All);
					_popupLayer.LoadMovie("FormationCrouchPopup", (ViewModel)(object)_popupVM);
					topScreen.AddLayer((ScreenLayer)_popupLayer);
					_popupScreen = topScreen;
					((ScreenLayer)_popupLayer).IsFocusLayer = true;
					ScreenManager.TrySetFocus((ScreenLayer)_popupLayer);
					PauseMissionForPopup();
					_popupOpen = true;
				}
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] OpenPopup failed: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
			ClosePopup();
		}
	}

	private void ClosePopup()
	{
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Expected Obj, but got Unknown
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Expected Obj, but got Unknown
		try
		{
			if (_popupLayer != null && _popupScreen != null)
			{
				_popupLayer.IsFocusLayer = false;
				ScreenManager.TryLoseFocus(_popupLayer);
				_popupScreen.RemoveLayer(_popupLayer);
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] ClosePopup failed: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
		finally
		{
			SafeCleanupPopup();
		}
	}

	private void SafeCleanupPopup()
	{
		try
		{
			if (_popupVM != null)
			{
				_popupVM.OnConfirmed -= OnPopupConfirmed;
				_popupVM.OnCancelled -= OnPopupCancelled;
				try
				{
					((ViewModel)_popupVM).OnFinalize();
					return;
				}
				catch (Exception ex)
				{
					Debug.Print("[SoldierBehaviorTweaks] Popup finalize failed: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
					return;
				}
			}
		}
		finally
		{
			_popupVM = null;
			_popupLayer = null;
			_popupScreen = null;
			_popupOpen = false;
			RestoreMissionPauseAfterPopup();
		}
	}

	private void PauseMissionForPopup()
	{
		try
		{
			if (base.Mission != null && !base.Mission.MissionEnded && base.Mission.IsLoadingFinished && MissionState.Current != null)
			{
				_wasPausedBeforePopup = MissionState.Current.Paused;
				_pauseStateCaptured = true;
				MissionState.Current.Paused = true;
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] PauseMissionForPopup failed: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	private void RestoreMissionPauseAfterPopup()
	{
		try
		{
			if (_pauseStateCaptured && base.Mission != null && !base.Mission.MissionEnded && MissionState.Current != null)
			{
				MissionState.Current.Paused = _wasPausedBeforePopup;
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] RestoreMissionPauseAfterPopup failed: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
		finally
		{
			_pauseStateCaptured = false;
			_wasPausedBeforePopup = false;
		}
	}

	private void OnPopupConfirmed()
	{
		if (!CanControl(out _))
		{
			ResetCrouches();
			return;
		}
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Expected Obj, but got Unknown
		if (_popupVM == null)
		{
			ClosePopup();
			return;
		}
		Agent main = Agent.Main;
		if (main == null)
		{
			ClosePopup();
			return;
		}
		Team team = main.Team;
		if (team == null)
		{
			ClosePopup();
			return;
		}
		int selectedFormationIndex = _popupVM.SelectedFormationIndex;
		bool flag = _popupVM.CrouchMode == 1;
		SetFormationCrouch(selectedFormationIndex, flag);
		ApplyFormationCrouchState(team, selectedFormationIndex, flag);
		InformationManager.DisplayMessage(new InformationMessage(flag ? $"编队{selectedFormationIndex + 1}已蹲下" : $"编队{selectedFormationIndex + 1}已站立", Color.ConvertStringToColor("#FFD599FF")));
		ClosePopup();
	}

	private void OnPopupCancelled()
	{
		ClosePopup();
	}

	public override void OnAgentCreated(Agent agent)
	{
		SyncAgentCrouchState(agent);
	}

	public override void OnAgentBuild(Agent agent, Banner banner)
	{
		SyncAgentCrouchState(agent);
	}

	public override void OnAgentMount(Agent agent)
	{
		SyncAgentCrouchState(agent);
	}

	public override void OnAgentDismount(Agent agent)
	{
		SyncAgentCrouchState(agent);
	}

	public override void OnAgentTeamChanged(Team prevTeam, Team newTeam, Agent agent)
	{
		SyncAgentCrouchState(agent);
	}

	protected override void OnAgentControllerChanged(Agent agent, AgentControllerType oldController)
	{
		SyncAgentCrouchState(agent);
	}

	public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
	{
		_ownedCrouches.Remove(affectedAgent);
	}

	public override void OnAgentDeleted(Agent affectedAgent)
	{
		_ownedCrouches.Remove(affectedAgent);
	}

	private void MaintainCrouchStates(float dt, ConflictStrategy strategy)
	{
		if (!Mission.IsLoadingFinished || !Mission.IsDeploymentFinished || !IsCombatMission())
			return;
		if (_crouchBootstrapDone && !_maintenance.Due(dt))
			return;

		using var sample = Timing?.Measure(BattleWork.Crouch);
		Team? team = Agent.Main?.Team;
		if (team == null)
			return;
		bool reapply = !_crouchBootstrapDone || strategy == ConflictStrategy.Override;
		_crouchBootstrapDone = true;
		if (_ownedCrouches.Count != 0)
		{
			foreach (Agent agent in new List<Agent>(_ownedCrouches))
			{
				if (!agent.IsActive())
					_ownedCrouches.Remove(agent);
				else if (!ShouldCrouch(agent, team))
					ReleaseCrouch(agent);
			}
		}
		if (reapply && _crouchFormations.Count != 0)
		{
			foreach (var formation in team.FormationsIncludingSpecialAndEmpty)
				if (_crouchFormations.Contains(formation.Index))
					ApplyFormationCrouchState(formation, true);
		}
	}

	private void ApplyFormationCrouchState(Team team, int formationIndex, bool crouch)
	{
		foreach (Formation item in (List<Formation>)(object)team.FormationsIncludingSpecialAndEmpty)
		{
			if (item != null && item.Index == formationIndex)
			{
				ApplyFormationCrouchState(item, crouch);
				break;
			}
		}
	}

	private void ApplyFormationCrouchState(Formation formation, bool crouch)
	{
		if (formation != null && formation.CountOfUnits > 0 && !IsFormationDelegatedForCrouch(formation))
		{
			formation.ApplyActionOnEachUnit((Action<Agent>)((Agent agent) =>
			{
				SetAgentCrouchState(agent, crouch);
			}));
		}
	}

	private bool IsFormationDelegatedForCrouch(Formation? formation)
	{
		if (formation == null || formation.CountOfUnits <= 0)
		{
			return true;
		}
		Team team = formation.Team;
		if (team == null)
		{
			return true;
		}
		if (!team.IsPlayerTeam && !team.IsPlayerAlly)
		{
			return true;
		}
		return formation.IsAIControlled;
	}

	private bool ShouldCrouch(Agent agent, Team team)
	{
		Formation? formation = agent.Formation;
		return formation != null && formation.Team == team && agent.Team == team &&
			_crouchFormations.Contains(formation.Index) && agent.IsAIControlled && !agent.IsMainAgent &&
			!agent.HasMount && !IsFormationDelegatedForCrouch(formation);
	}

	private void SyncAgentCrouchState(Agent agent)
	{
		if (agent == null || (_crouchFormations.Count == 0 && _ownedCrouches.Count == 0) || !CanControl(out _))
			return;
		Team? team = Agent.Main?.Team;
		SetAgentCrouchState(agent, team != null && ShouldCrouch(agent, team));
	}

	private void SetAgentCrouchState(Agent agent, bool crouch)
	{
		if (agent == null || !agent.IsActive())
			return;
		if (!crouch)
		{
			ReleaseCrouch(agent);
			return;
		}
		Team? team = Agent.Main?.Team;
		if (team != null && ShouldCrouch(agent, team) && !HasCrouchFlag(agent))
		{
			agent.SetCrouchMode(true);
			_ownedCrouches.Add(agent);
		}
	}

	private static bool HasCrouchFlag(Agent agent)
		=> (agent.GetScriptedFlags() & AIScriptedFrameFlags.Crouch) != 0;

	private void ReleaseCrouch(Agent agent)
	{
		if (_ownedCrouches.Remove(agent) && agent.IsActive() && agent.IsAIControlled && !agent.IsMainAgent && HasCrouchFlag(agent))
			agent.SetCrouchMode(false);
	}

	private void ResetCrouches()
	{
		ClosePopup();
		_crouchFormations.Clear();
		_crouchBootstrapDone = false;
		foreach (Agent agent in new List<Agent>(_ownedCrouches))
		{
			try { ReleaseCrouch(agent); }
			catch (Exception ex) { DiagnosticLog.Exception("CROUCH_RESET", ex); }
		}
		_ownedCrouches.Clear();
	}

	public override void OnRemoveBehavior()
	{
		ResetCrouches();
		base.OnRemoveBehavior();
	}

	protected override void OnEndMission()
	{
		ResetCrouches();
		base.OnEndMission();
	}
}
