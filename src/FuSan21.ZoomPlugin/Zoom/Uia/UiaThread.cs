using System.Collections.Concurrent;

namespace FuSan21.ZoomPlugin.Zoom.Uia;

/// <summary>
/// Runs all UI Automation work on one background thread (MTA, the default for new threads), so COM objects never cross threads and a slow
/// Zoom cannot block the plugin's own threads.
/// </summary>
public sealed class UiaThread : IDisposable
{
	private readonly BlockingCollection<Action> _work = [];
	private readonly Thread _thread;
	private readonly Action? _started;

	public UiaThread(Action? started = null)
	{
		_started = started;
		_thread = new Thread(Run) { IsBackground = true, Name = "Zoom UI Automation" };
		_thread.Start();
	}

	public Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken)
	{
		var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
		_ = completion.Task.ContinueWith(
			_ => registration.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		try
		{
			_work.Add(() =>
			{
				// Work that was cancelled while queued must not press anything.
				if (completion.Task.IsCompleted)
				{
					return;
				}

				try
				{
					completion.TrySetResult(work());
				}
				catch (Exception exception)
				{
					completion.TrySetException(exception);
				}
			}, CancellationToken.None);
		}
		catch (InvalidOperationException)
		{
			completion.TrySetCanceled(CancellationToken.None);
		}

		return completion.Task;
	}

	/// <summary>Stops taking work. A thread stuck inside a COM call is left behind; it ends with the process.</summary>
	public void Dispose() => _work.CompleteAdding();

	private void Run()
	{
		_started?.Invoke();
		foreach (var work in _work.GetConsumingEnumerable())
		{
			work();
		}
	}
}
