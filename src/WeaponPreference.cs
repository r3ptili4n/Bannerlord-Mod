namespace SoldierBehaviorTweaks;

internal enum WeaponAction { Keep, Attack, Defend }

// Per-agent hysteresis. Record a cooldown only after a valid loadout was issued.
internal sealed class WeaponPreference
{
	private bool _engaged;
	private bool _locked;
	private float _lastAttack = float.NegativeInfinity;
	private float _lastDefense = float.NegativeInfinity;

	internal WeaponAction Decide(bool near, bool inRange, bool holdFire, bool twoHanded,
		bool shieldEquipped, ConflictStrategy strategy, float now)
	{
		if (strategy == ConflictStrategy.Yield)
			return WeaponAction.Keep;

		bool priority = strategy == ConflictStrategy.Override;
		if (!inRange)
		{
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

		// While holding fire prefer cover outside close combat, even inside the release band.
		if (inRange && !holdFire)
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
			_lastDefense = now;
		}
	}

	internal static bool UseShield(int hitPoints, bool alreadyFound, bool equipped)
		=> hitPoints > 0 && (!alreadyFound || equipped);

	// With hold fire prefer a melee sidearm. Otherwise keep usable ammunition ready.
	internal static int DefenseScore(bool throwable, bool holdFire, bool current, int amount, bool oneHanded)
	{
		if (!oneHanded || (throwable && amount <= 0))
			return -1;
		return (throwable != holdFire ? 2 : 0) + (current ? 1 : 0);
	}
}
