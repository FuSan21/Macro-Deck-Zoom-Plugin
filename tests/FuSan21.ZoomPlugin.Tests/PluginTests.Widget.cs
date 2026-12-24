using System.Text.Json;
using FuSan21.ZoomPlugin.Widgets;
using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Model.Surfaces;
using NUnit.Framework;

namespace FuSan21.ZoomPlugin.Tests;

public sealed partial class PluginTests
{
	private static UiSessionRequest WidgetRequest(string type) => new()
	{
		Surface = new UiSurface
		{
			Kind = UiSurfaceKinds.Widget,
			SessionMode = UiSessionModes.Shared,
			Attributes = new Dictionary<string, JsonElement>
			{
				[UiWidgetSurfaceAttributes.WidgetType] = JsonSerializer.SerializeToElement(type),
			},
		},
		UiModelVersion = 1,
	};

	[Test]
	public async Task The_widget_follows_the_call_until_it_is_closed()
	{
		var widget = new CallStatusWidget(_watcher, _time);
		var session = await widget.CreateSessionAsync(WidgetRequest("com.fusan21.zoom::call-status"), CancellationToken.None);
		var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		session!.Changed += (_, _) => changed.TrySetResult();
		Assert.That(JsonSerializer.Serialize(session.BuildTree()), Does.Contain("Widget.Idle"));

		await JoinAsync();
		await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
		var tree = JsonSerializer.Serialize(session.BuildTree());
		Assert.That(tree, Does.Not.Contain("Widget.Idle"));
		Assert.That(tree, Does.Contain("Widget.CameraOff"));

		var changes = 0;
		session.Changed += (_, _) => changes++;
		await session.DisposeAsync();
		_zoom.Reading = _zoom.Reading with { VideoOn = true };
		await _watcher.RefreshAsync(CancellationToken.None);
		await Task.Delay(100);
		Assert.That(changes, Is.Zero);
	}

	[Test]
	public async Task Another_widget_type_is_declined() =>
		Assert.That(await new CallStatusWidget(_watcher, _time).CreateSessionAsync(
			WidgetRequest("com.example::other"), CancellationToken.None), Is.Null);
}
