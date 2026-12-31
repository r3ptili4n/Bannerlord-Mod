namespace SoldierBehaviorTweaks;

internal enum WeaponAction { Keep, Attack, Defend }

// Per-agent hysteresis. Record a cooldown only after a valid loadout was issued.
internal sealed class WeaponPreference
{
	private bool _engaged;
	private bool _locked;
	private bool _inMelee;
	private bool _holdFire;
	private bool _holdDefenseIssued;
	private float _lastMeleeGrip = float.NegativeInfinity;
	private float _lastAttack = float.NegativeInfinity;
	private float _lastDefense = float.NegativeInfinity;

	internal void ObserveOrder(bool holdFire)
	{
		if (holdFire == _holdFire)
			return;
		_holdFire = holdFire;
		_lastMeleeGrip = float.NegativeInfinity;
		_holdDefenseIssued = false;
		if (holdFire)
			_lastDefense = float.NegativeInfinity;
	}

	internal bool CanRequestHoldDefense => _holdFire && !_holdDefenseIssued && !_inMelee;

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
		if (near)
			_inMelee = true;
		if (!inRange)
		{
			if (_inMelee)
			{
				_holdDefenseIssued = false;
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

		// A waiting soldier can take cover inside the band. A soldier who has already
		// entered melee must clear the full release radius before we request a shield.
		if (holdFire ? !CanRequestHoldDefense : inRange)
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
			_holdDefenseIssued = _holdFire;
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
