using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using MCM.Abstractions.Base.Global;

namespace SoldierBehaviorTweaks;

// Keep fractional time so checks with different phases do not drift together.
// After a long frame, skip missed periods instead of running a burst of catch-up work.
internal sealed class PeriodicCheck
{
	private readonly float _interval;
	private double _remaining;

	internal PeriodicCheck(float first, float interval)
	{
		_remaining = first;
		_interval = interval;
	}

	internal bool Due(float dt)
	{
		if (dt <= 0f)
			return false;
		_remaining -= dt;
		if (_remaining > 0.00001f)
			return false;
		_remaining = _interval + Math.Min(0d, _remaining) % _interval;
		return true;
	}
}

internal enum BattleWork { Spawn, Marks, Weapons, Guard, Pickup, Crouch, Siege }

// One instance per mission. The six behaviors run sequentially on the mission thread.
internal sealed class BattleTiming
{
	private struct Sample
	{
		internal int Count;
		internal long Total;
		internal long Peak;
		internal float PeakAt;
	}

	private readonly Sample[] _samples = new Sample[(int)BattleWork.Siege + 1];
	private readonly PeriodicCheck _poll = new(0f, 0.5f);
	private bool _enabled;
	private float _elapsed;
	private float _window;

	internal BattleTiming(bool enabled) => _enabled = enabled;

	internal readonly struct Measurement : IDisposable
	{
		private readonly BattleTiming? _owner;
		private readonly BattleWork _work;
		private readonly long _start;

		internal Measurement(BattleTiming owner, BattleWork work)
		{
			_owner = owner;
			_work = work;
			_start = Stopwatch.GetTimestamp();
		}

		public void Dispose()
		{
			if (_owner != null)
				_owner.Record(_work, Stopwatch.GetTimestamp() - _start);
		}
	}

	internal Measurement Measure(BattleWork work) => _enabled ? new Measurement(this, work) : default;

	private void Record(BattleWork work, long ticks)
	{
		ref Sample sample = ref _samples[(int)work];
		sample.Count++;
		sample.Total += ticks;
		if (ticks > sample.Peak)
		{
			sample.Peak = ticks;
			sample.PeakAt = _elapsed;
		}
	}

	internal void Advance(float dt)
	{
		_elapsed += dt;
		if (_poll.Due(dt))
		{
			bool enabled = GlobalSettings<SoldierBehaviorTweaksSettings>.Instance?.EnablePerformanceStats == true;
			if (enabled != _enabled)
			{
				_enabled = enabled;
				Reset();
			}
		}
		if (_enabled && (_window += dt) >= 10f)
			Flush();
	}

	private void Reset()
	{
		Array.Clear(_samples, 0, _samples.Length);
		_window = 0f;
	}

	internal string? Summarize()
	{
		StringBuilder? report = null;
		double ms = 1000d / Stopwatch.Frequency;
		for (int i = 0; i < _samples.Length; i++)
		{
			var sample = _samples[i];
			if (sample.Count == 0)
				continue;
			report ??= new StringBuilder().AppendFormat(CultureInfo.InvariantCulture, "t={0:F2}s window={1:F2}s", _elapsed, _window);
			report.AppendFormat(CultureInfo.InvariantCulture,
				" | {0} n={1} avg={2:F4}ms max={3:F4}ms at={4:F2}s",
				(BattleWork)i, sample.Count, sample.Total * ms / sample.Count, sample.Peak * ms, sample.PeakAt);
		}
		Reset();
		return report?.ToString();
	}

	internal void Flush()
	{
		if (_enabled && Summarize() is string report)
			DiagnosticLog.WritePerformance(report);
	}
}
