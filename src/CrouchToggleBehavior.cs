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

	private FormationCrouchPopupVM? _popupVM;

	private bool _popupOpen;

	private bool _pauseStateCaptured;

	private bool _wasPausedBeforePopup;

	private bool? _isCombatMission;

	private readonly Dictionary<int, bool> _agentCrouchState = new Dictionary<int, bool>();

	private int _crouchCleanupCounter;

	private bool? _conflictModDetected;

	private bool _crouchBootstrapDone;

	private float _crouchMaintenanceTimer;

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

	public override void OnMissionTick(float dt)
	{
		base.OnMissionTick(dt);
		if (base.Mission != null && !base.Mission.MissionEnded)
		{
			HandleInput();
			MaintainCrouchStates(dt);
		}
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
			SafeCleanupPopup();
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
			if (_popupOpen && _popupLayer != null)
			{
				ScreenBase topScreen = ScreenManager.TopScreen;
				if (topScreen != null)
				{
					((ScreenLayer)_popupLayer).IsFocusLayer = false;
					ScreenManager.TryLoseFocus((ScreenLayer)_popupLayer);
					topScreen.RemoveLayer((ScreenLayer)_popupLayer);
				}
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
		RemoveTrackedCrouchAgent(affectedAgent);
	}

	public override void OnAgentDeleted(Agent affectedAgent)
	{
		RemoveTrackedCrouchAgent(affectedAgent);
	}

	private void MaintainCrouchStates(float dt)
	{
		Mission mission = base.Mission;
		if (mission == null || !mission.IsLoadingFinished || !mission.IsDeploymentFinished || !IsCombatMission())
		{
			return;
		}
		SoldierBehaviorTweaksSettings? instance = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance;
		if (instance != null && instance.ConflictStrategy == ConflictStrategy.Yield)
		{
			if (!_conflictModDetected.HasValue)
			{
				_conflictModDetected = MissionBehaviorHelper.IsConflictModActive(mission);
			}
			if (_conflictModDetected.Value)
			{
				StandDownTrackedAgents(mission);
				return;
			}
		}
		if (!_crouchBootstrapDone)
		{
			BootstrapCrouchState();
			_crouchBootstrapDone = true;
			_crouchMaintenanceTimer = 0f;
			return;
		}
		_crouchMaintenanceTimer -= dt;
		if (_crouchMaintenanceTimer > 0f)
		{
			return;
		}
		_crouchMaintenanceTimer = 2f;
		if (_agentCrouchState.Count != 0 && _crouchCleanupCounter++ % 5 == 0)
		{
			AgentMarkingSystem missionBehavior = mission.GetMissionBehavior<AgentMarkingSystem>();
			if (missionBehavior != null)
			{
				CleanTrackedCrouchAgents(missionBehavior);
			}
		}
	}

	private void BootstrapCrouchState()
	{
		Agent main = Agent.Main;
		Team? val = main?.Team;
		if (val == null)
		{
			return;
		}
		HashSet<int> hashSet = new HashSet<int>(_crouchFormations);
		if (hashSet.Count == 0)
		{
			_agentCrouchState.Clear();
			return;
		}
		try
		{
			foreach (Formation item in (List<Formation>)(object)val.FormationsIncludingSpecialAndEmpty)
			{
				if (item != null && item.CountOfUnits > 0 && hashSet.Contains(item.Index))
				{
					ApplyFormationCrouchState(item, crouch: true);
				}
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] BootstrapCrouchState error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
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

	private void SyncAgentCrouchState(Agent agent)
	{
		if (agent == null)
		{
			return;
		}
		Formation formation = agent.Formation;
		if (formation == null || formation.Team == null)
		{
			SetAgentCrouchState(agent, crouch: false);
			return;
		}
		Agent main = Agent.Main;
		Team? val = main?.Team;
		if (val == null || formation.Team != val)
		{
			SetAgentCrouchState(agent, crouch: false);
			return;
		}
		bool crouch = IsFormationCrouchEnabled(formation.Index) && agent.IsAIControlled && !agent.HasMount && !IsFormationDelegatedForCrouch(formation);
		SetAgentCrouchState(agent, crouch);
	}

	private void SetAgentCrouchState(Agent agent, bool crouch)
	{
		if (agent == null || !agent.IsActive())
		{
			return;
		}
		if (crouch)
		{
			if (agent.IsAIControlled && !agent.HasMount)
			{
				Team team = agent.Team;
				Agent main = Agent.Main;
				if (team == ((main != null) ? main.Team : null) && !IsFormationDelegatedForCrouch(agent.Formation) && !(_agentCrouchState.TryGetValue(agent.Index, out var value) & value))
				{
					agent.SetCrouchMode(true);
					_agentCrouchState[agent.Index] = true;
				}
			}
		}
		else
		{
			if (_agentCrouchState.TryGetValue(agent.Index, out var value2) & value2)
			{
				agent.SetCrouchMode(false);
			}
			_agentCrouchState.Remove(agent.Index);
		}
	}

	private void RemoveTrackedCrouchAgent(Agent agent)
	{
		if (agent != null)
		{
			if ((_agentCrouchState.TryGetValue(agent.Index, out var value) & value) && agent.IsActive())
			{
				agent.SetCrouchMode(false);
			}
			_agentCrouchState.Remove(agent.Index);
		}
	}

	private void StandDownTrackedAgents(Mission mission)
	{
		try
		{
			AgentMarkingSystem missionBehavior = mission.GetMissionBehavior<AgentMarkingSystem>();
			if (missionBehavior == null)
			{
				_agentCrouchState.Clear();
				return;
			}
			foreach (KeyValuePair<int, bool> item in _agentCrouchState)
			{
				if (item.Value && missionBehavior.ActiveAgentsByIndex.TryGetValue(item.Key, out Agent value) && value != null && value.IsActive() && value.IsAIControlled)
				{
					value.SetCrouchMode(false);
				}
			}
			_agentCrouchState.Clear();
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Yield-stand-up error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	private void CleanTrackedCrouchAgents(AgentMarkingSystem marking)
	{
		try
		{
			List<int> list = new List<int>();
			foreach (KeyValuePair<int, bool> item in _agentCrouchState)
			{
				if (!item.Value || !marking.ActiveAgentsByIndex.TryGetValue(item.Key, out Agent value) || value == null || !value.IsActive())
				{
					list.Add(item.Key);
				}
			}
			foreach (int item2 in list)
			{
				_agentCrouchState.Remove(item2);
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] CleanTrackedCrouchAgents error: " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	public override void OnRemoveBehavior()
	{
		Mission mission = base.Mission;
		if (mission != null)
		{
			StandDownTrackedAgents(mission);
		}
		_agentCrouchState.Clear();
		_crouchBootstrapDone = false;
		ClosePopup();
		_crouchFormations.Clear();
		base.OnRemoveBehavior();
	}

	protected override void OnEndMission()
	{
		Mission mission = base.Mission;
		if (mission != null)
		{
			StandDownTrackedAgents(mission);
		}
		_agentCrouchState.Clear();
		_crouchBootstrapDone = false;
		ClosePopup();
		_crouchFormations.Clear();
		base.OnEndMission();
	}
}
