using System;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SoldierBehaviorTweaks;

internal static class CrouchedCapsuleTweaker
{
	private const float TargetHumanCrouchedCapsuleRadius = 0.37f;

	private static readonly Vec3 TargetHumanCrouchedCapsulePoint1 = new Vec3(0f, 0f, 1.1f, -1f);

	private static readonly Vec3 TargetHumanCrouchedCapsulePoint2 = new Vec3(0f, 0f, 0.45f, -1f);

	private static readonly PropertyInfo? CrouchedBodyCapsuleRadiusProperty = typeof(Monster).GetProperty("CrouchedBodyCapsuleRadius", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

	private static readonly PropertyInfo? CrouchedBodyCapsulePoint1Property = typeof(Monster).GetProperty("CrouchedBodyCapsulePoint1", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

	private static readonly PropertyInfo? CrouchedBodyCapsulePoint2Property = typeof(Monster).GetProperty("CrouchedBodyCapsulePoint2", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

	private static bool _loggedReflectionFailure;

	public static void TryApply(string reason)
	{
		try
		{
			Game current = Game.Current;
			MBObjectManager? val = current?.ObjectManager;
			if (val == null)
			{
				return;
			}
			int num = 0;
			foreach (Monster item in (List<Monster>)(object)val.GetObjectTypeList<Monster>())
			{
				if (ShouldPatchMonster(item) && PatchMonster(item))
				{
					num++;
				}
			}
			if (num > 0)
			{
				Debug.Print($"[SoldierBehaviorTweaks] Applied crouched capsule tweak to {num} human monster(s). reason={reason}", 0, (DebugColor)12, 17592186044416uL);
			}
		}
		catch (Exception ex)
		{
			Debug.Print("[SoldierBehaviorTweaks] Crouched capsule tweak failed (" + reason + "): " + ex.Message, 0, (DebugColor)12, 17592186044416uL);
		}
	}

	private static bool ShouldPatchMonster(Monster? monster)
	{
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		if (monster == null)
		{
			return false;
		}
		if (!string.Equals(monster.MonsterUsage, "human", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (!string.Equals(((MBObjectBase)monster).StringId, "human", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (!(monster.CrouchedBodyCapsulePoint1.z > TargetHumanCrouchedCapsulePoint1.z + 0.01f) && !(monster.CrouchedBodyCapsulePoint2.z > TargetHumanCrouchedCapsulePoint2.z + 0.01f))
		{
			return Math.Abs(monster.CrouchedBodyCapsuleRadius - 0.37f) > 0.001f;
		}
		return true;
	}

	private static bool PatchMonster(Monster monster)
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		if (TrySetProperty(CrouchedBodyCapsuleRadiusProperty, monster, 0.37f) && TrySetProperty(CrouchedBodyCapsulePoint1Property, monster, TargetHumanCrouchedCapsulePoint1))
		{
			return TrySetProperty(CrouchedBodyCapsulePoint2Property, monster, TargetHumanCrouchedCapsulePoint2);
		}
		return false;
	}

	private static bool TrySetProperty(PropertyInfo? property, Monster monster, object value)
	{
		MethodInfo? methodInfo = property?.GetSetMethod(nonPublic: true);
		if (methodInfo == null)
		{
			if (!_loggedReflectionFailure)
			{
				_loggedReflectionFailure = true;
				Debug.Print("[SoldierBehaviorTweaks] Cannot access Monster crouched capsule setter; tweak skipped.", 0, (DebugColor)12, 17592186044416uL);
			}
			return false;
		}
		methodInfo.Invoke(monster, new object[1] { value });
		return true;
	}

	static CrouchedCapsuleTweaker()
	{
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
	}
}
