using TaleWorlds.Core;

namespace SoldierBehaviorTweaks;

internal enum WeaponAction { Keep, Attack, Defend }

// Per-agent hysteresis. Record a cooldown only after a valid loadout was issued.
internal sealed class WeaponPreference
{
	private bool _engaged;
	private bool _locked;
	private bool _inMelee;
	private bool _holdFire;
	private bool _sidearmIssued;
	private bool _returnToCover;
	private EquipmentIndex _expectedMain = EquipmentIndex.None;
	private int _expectedUsage;
	private float _shieldDeadline;
	private EquipmentIndex _shield = EquipmentIndex.None;
	private float _lastMeleeGrip = float.NegativeInfinity;
	private float _lastAttack = float.NegativeInfinity;
	private float _lastDefense = float.NegativeInfinity;

	internal void ObserveOrder(bool holdFire)
	{
		if (holdFire == _holdFire)
			return;
		_holdFire = holdFire;
		_lastMeleeGrip = float.NegativeInfinity;
		_sidearmIssued = false;
		_returnToCover = false;
		_shield = EquipmentIndex.None;
	}

	internal bool CanRequestSidearm(bool near) => _holdFire && near && !_sidearmIssued;

	// A draw request is asynchronous. Follow it with at most one shield request,
	// and only if the game actually selected the expected main hand and usage.
	internal void AwaitShield(EquipmentIndex main, int usage, EquipmentIndex shield, float now)
	{
		_expectedMain = main;
		_expectedUsage = usage;
		_shield = shield;
		_shieldDeadline = now + 3f;
	}

	internal bool WaitingForShield(bool inRange, float now)
	{
		if (inRange || now >= _shieldDeadline)
			_shield = EquipmentIndex.None;
		return _shield != EquipmentIndex.None;
	}

	internal EquipmentIndex TakeShield(EquipmentIndex main, int usage, EquipmentIndex off)
	{
		var shield = _shield;
		_shield = EquipmentIndex.None;
		return main == _expectedMain && usage == _expectedUsage && off == EquipmentIndex.None
			? shield : EquipmentIndex.None;
	}

	// Sample the conflict even when we yield. A periodic retry would just restart the loop.
	internal bool TryRequestRanged(float now)
	{
		if (_holdFire)
			return false;
		bool first = now - _lastMeleeGrip >= 3f;
		_lastMeleeGrip = now;
		return first;
	}

	internal WeaponAction Decide(bool near, bool inRange, bool holdFire, bool twoHanded,
		bool shieldEquipped, ConflictStrategy strategy, float now)
	{
		if (strategy == ConflictStrategy.Yield)
			return WeaponAction.Keep;

		ObserveOrder(holdFire);
		bool priority = strategy == ConflictStrategy.Override;
		if (inRange)
			_returnToCover = false;
		if (near)
			_inMelee = true;
		if (!inRange)
		{
			if (_inMelee)
			{
				_returnToCover = holdFire && twoHanded;
				_lastDefense = float.NegativeInfinity;
			}
			_inMelee = false;
			_engaged = false;
			_locked = false;
		}
		else if (_engaged && !twoHanded)
		{
			_engaged = false;
			_locked = true;
		}

		if (near)
		{
			if (twoHanded)
			{
				_engaged = true;
				_locked = false;
				return WeaponAction.Keep;
			}
			if ((_locked && !priority) || now - _lastAttack < (priority ? 3f : 12f))
				return WeaponAction.Keep;
			return WeaponAction.Attack;
		}

		// Hold fire is not a loadout command. Only a completed melee can justify
		// returning to cover, never a new order or a native change while waiting.
		if (holdFire && !twoHanded)
			_returnToCover = false;
		if (inRange || (holdFire && !_returnToCover))
			return WeaponAction.Keep;
		if ((!twoHanded && shieldEquipped) || now - _lastDefense < (priority ? 3f : 12f))
			return WeaponAction.Keep;
		return WeaponAction.Defend;
	}

	internal void Issued(WeaponAction action, float now)
	{
		if (action == WeaponAction.Attack)
		{
			_engaged = true;
			_locked = false;
			_lastAttack = now;
			// A fresh attack must always be able to end in cover.
			_lastDefense = float.NegativeInfinity;
		}
		else if (action == WeaponAction.Defend)
		{
			_engaged = false;
			_locked = false;
			_returnToCover = false;
			_sidearmIssued = _holdFire;
			_lastDefense = now;
		}
	}

	internal static bool UseShield(int hitPoints, bool alreadyFound, bool equipped)
		=> hitPoints > 0 && (!alreadyFound || equipped);

	// With hold fire prefer a melee sidearm. Otherwise keep usable ammunition ready.
	internal static int DefenseScore(bool throwable, bool holdFire, bool current, int amount, bool oneHanded)
	{
		if (!oneHanded || (throwable && (holdFire || amount <= 0)))
			return -1;
		return (throwable != holdFire ? 2 : 0) + (current ? 1 : 0);
	}
}
