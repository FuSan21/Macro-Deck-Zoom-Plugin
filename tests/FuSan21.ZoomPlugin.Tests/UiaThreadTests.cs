using FuSan21.ZoomPlugin.Zoom.Uia;
using NUnit.Framework;

namespace FuSan21.ZoomPlugin.Tests;

[TestFixture]
public sealed class UiaThreadTests
{
	[Test]
	public async Task Work_cancelled_while_waiting_never_runs()
	{
		using var thread = new UiaThread();
		using var release = new ManualResetEventSlim();
		using var cancellation = new CancellationTokenSource();
		var ran = false;
		var blocking = thread.RunAsync(() => { release.Wait(); return true; }, CancellationToken.None);
		var waiting = thread.RunAsync(() => ran = true, cancellation.Token);

		await cancellation.CancelAsync();
		Assert.ThrowsAsync<TaskCanceledException>(() => waiting);
		release.Set();
		await blocking;
		await thread.RunAsync(() => true, CancellationToken.None);

		Assert.That(ran, Is.False);
	}

	[Test]
	public async Task An_error_reaches_the_caller_and_the_thread_goes_on()
	{
		using var thread = new UiaThread();

		Assert.ThrowsAsync<TimeoutException>(() => thread.RunAsync<bool>(() => throw new TimeoutException(), CancellationToken.None));
		Assert.That(await thread.RunAsync(() => 5, CancellationToken.None), Is.EqualTo(5));
	}

	[Test]
	public async Task Stopping_while_a_call_is_stuck_neither_blocks_nor_throws()
	{
		var thread = new UiaThread();
		using var release = new ManualResetEventSlim();
		var stuck = thread.RunAsync(() => { release.Wait(); return true; }, CancellationToken.None);

		thread.Dispose();
		Assert.ThrowsAsync<TaskCanceledException>(() => thread.RunAsync(() => true, CancellationToken.None));
		release.Set();

		Assert.That(await stuck, Is.True);
	}
}
