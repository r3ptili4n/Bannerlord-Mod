using System;
using TaleWorlds.Library;

namespace SoldierBehaviorTweaks;

public class FormationCrouchPopupVM : ViewModel
{
	private int _selectedFormationIndex;

	private int _crouchMode;

	private string _title = string.Empty;

	private readonly Func<int, bool> _isFormationCrouchEnabled;

	[DataSourceProperty]
	public string Title
	{
		get
		{
			return _title;
		}
		set
		{
			if (_title != value)
			{
				_title = value;
				((ViewModel)this).OnPropertyChanged("Title");
			}
		}
	}

	[DataSourceProperty]
	public int SelectedFormationIndex
	{
		get
		{
			return _selectedFormationIndex;
		}
		set
		{
			if (_selectedFormationIndex != value)
			{
				_selectedFormationIndex = value;
				((ViewModel)this).OnPropertyChanged("SelectedFormationIndex");
				((ViewModel)this).OnPropertyChanged("FormationLabelText");
				UpdateTitle();
				UpdateFormationState();
			}
		}
	}

	[DataSourceProperty]
	public string FormationLabelText => $"编队 {_selectedFormationIndex + 1}";

	[DataSourceProperty]
	public int CrouchMode
	{
		get
		{
			return _crouchMode;
		}
		set
		{
			if (_crouchMode != value)
			{
				_crouchMode = value;
				((ViewModel)this).OnPropertyChanged("CrouchMode");
				((ViewModel)this).OnPropertyChanged("IsCrouchDown");
				((ViewModel)this).OnPropertyChanged("IsCrouchUp");
				((ViewModel)this).OnPropertyChanged("CurrentStateText");
			}
		}
	}

	[DataSourceProperty]
	public bool IsCrouchDown => _crouchMode == 1;

	[DataSourceProperty]
	public bool IsCrouchUp => _crouchMode == 0;

	[DataSourceProperty]
	public string CurrentStateText
	{
		get
		{
			if (_crouchMode != 1)
			{
				return "当前状态：起身";
			}
			return "当前状态：下蹲";
		}
	}

	[DataSourceProperty]
	public string ConfirmText => "确认";

	[DataSourceProperty]
	public string CancelText => "取消";

	public event Action? OnConfirmed;

	public event Action? OnCancelled;

	public FormationCrouchPopupVM(int defaultFormationIndex, Func<int, bool> isFormationCrouchEnabled)
	{
		_isFormationCrouchEnabled = isFormationCrouchEnabled ?? throw new ArgumentNullException("isFormationCrouchEnabled");
		_selectedFormationIndex = ((defaultFormationIndex >= 0) ? ((defaultFormationIndex > 7) ? 7 : defaultFormationIndex) : 0);
		UpdateTitle();
		UpdateFormationState();
	}

	private void UpdateTitle()
	{
		Title = $"编队 {_selectedFormationIndex + 1} 下蹲设置";
	}

	private void UpdateFormationState()
	{
		CrouchMode = (_isFormationCrouchEnabled(_selectedFormationIndex) ? 1 : 0);
	}

	public void ExecuteScrollLeft()
	{
		if (_selectedFormationIndex > 0)
		{
			SelectedFormationIndex--;
		}
	}

	public void ExecuteScrollRight()
	{
		if (_selectedFormationIndex < 7)
		{
			SelectedFormationIndex++;
		}
	}

	public void ExecuteSetCrouchDown()
	{
		CrouchMode = 1;
	}

	public void ExecuteSetCrouchUp()
	{
		CrouchMode = 0;
	}

	public void ExecuteConfirm()
	{
		OnConfirmed?.Invoke();
	}

	public void ExecuteCancel()
	{
		OnCancelled?.Invoke();
	}
}
