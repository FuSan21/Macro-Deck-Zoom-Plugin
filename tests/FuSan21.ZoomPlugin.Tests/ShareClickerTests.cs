using FuSan21.ZoomPlugin.Zoom;
using FuSan21.ZoomPlugin.Zoom.Uia;
using NUnit.Framework;

namespace FuSan21.ZoomPlugin.Tests;

/// <summary>The click must hit Zoom's button or not happen at all.</summary>
[TestFixture]
public sealed class ShareClickerTests
{
	private static readonly ScreenRectangle _button = new(100, 20, 200, 40);

	private sealed class FakeMouse : IMouse
	{
		public NativePoint At = new() { X = 900, Y = 700 };

		public bool Held { get; set; }

		public bool Covered { get; set; }

		public bool Refuses { get; set; }

		public List<NativePoint> Clicks { get; } = [];

		public bool IsBusy => Held;

		public NativePoint? Position => At;

		public bool MoveTo(NativePoint point)
		{
			At = point;
			return true;
		}

		public bool IsOver(NativePoint point, nint window) => !Covered;

		public bool ClickAt(NativePoint point)
		{
			if (Refuses)
			{
				return false;
			}

			At = point;
			Clicks.Add(point);
			return true;
		}
	}

	private static StopShareOutcome Click(FakeMouse mouse, Action? onSecondLook = null, ScreenRectangle? second = null)
	{
		var looks = 0;
		return ShareClicker.Click(mouse, 1, () =>
		{
			if (++looks == 1)
			{
				return _button;
			}

			onSecondLook?.Invoke();
			return second ?? _button;
		}, () => { });
	}

	private static void AssertNoClick(FakeMouse mouse, StopShareOutcome actual, StopShareOutcome expected)
	{
		Assert.That(actual, Is.EqualTo(expected));
		Assert.That(mouse.Clicks, Is.Empty);
	}

	[Test]
	public void The_button_is_clicked_once_and_the_pointer_returns()
	{
		var mouse = new FakeMouse();

		Assert.That(Click(mouse), Is.EqualTo(StopShareOutcome.Clicked));
		Assert.That(mouse.Clicks.Select(point => (point.X, point.Y)).Single(), Is.EqualTo((150, 30)));
		Assert.That((mouse.At.X, mouse.At.Y), Is.EqualTo((900, 700)));
	}

	[Test]
	public void A_mouse_moved_by_the_user_during_the_check_is_left_alone()
	{
		var mouse = new FakeMouse();

		AssertNoClick(mouse, Click(mouse, () => mouse.At = new NativePoint { X = 500, Y = 500 }), StopShareOutcome.UserBusy);
		Assert.That((mouse.At.X, mouse.At.Y), Is.EqualTo((500, 500)));
	}

	[Test]
	public void A_key_or_button_held_down_prevents_the_click()
	{
		var before = new FakeMouse { Held = true };
		AssertNoClick(before, Click(before), StopShareOutcome.UserBusy);
		Assert.That(before.At.X, Is.EqualTo(900));

		var during = new FakeMouse();
		AssertNoClick(during, Click(during, () => during.Held = true), StopShareOutcome.UserBusy);
		Assert.That(during.At.X, Is.EqualTo(900));
	}

	[Test]
	public void A_covered_button_is_not_clicked()
	{
		var mouse = new FakeMouse { Covered = true };
		AssertNoClick(mouse, Click(mouse), StopShareOutcome.Covered);
		Assert.That(mouse.At.X, Is.EqualTo(900));
	}

	[Test]
	public void A_button_that_moved_away_is_not_clicked()
	{
		var mouse = new FakeMouse();
		AssertNoClick(mouse, Click(mouse, second: new ScreenRectangle(100, -60, 200, -40)), StopShareOutcome.Covered);
	}

	[Test]
	public void A_missing_button_does_not_move_the_pointer()
	{
		var mouse = new FakeMouse();
		AssertNoClick(mouse, ShareClicker.Click(mouse, 1, () => null, () => { }), StopShareOutcome.ToolbarHidden);
		Assert.That(mouse.At.X, Is.EqualTo(900));
	}

	[Test]
	public void Refused_input_is_reported()
	{
		var mouse = new FakeMouse { Refuses = true };
		AssertNoClick(mouse, Click(mouse), StopShareOutcome.InputRefused);
	}
}
