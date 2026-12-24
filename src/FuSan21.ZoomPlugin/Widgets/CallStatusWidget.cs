using System.Text.Json;
using FuSan21.ZoomPlugin.Actions;
using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Events;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Patches;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;

namespace FuSan21.ZoomPlugin.Widgets;

/// <summary>Serves the call status widget. Its id is saved in user profiles and must not change.</summary>
public sealed class CallStatusWidget(ZoomWatcher watcher, TimeProvider time)
{
	private const string Id = "call-status";
	private static readonly TimeSpan _iconRetry = TimeSpan.FromSeconds(2);

	private volatile IUiResourceRegistry? _resources;

	public static WidgetTypeDescriptor Descriptor { get; } = new(Id, Strings.Widget.Name(), Strings.Widget.Description());

	public static IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new() { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared },
	];

	public void UseResources(IUiResourceRegistry resources) => _resources = resources;

	public async Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		// Macro Deck may ask before the registration call has returned the full id, so only the end is compared.
		if (request.Surface.Kind is not (UiSurfaceKinds.Widget or UiSurfaceKinds.Preview)
			|| !request.Surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.WidgetType, out var type)
			|| type.ValueKind != JsonValueKind.String
			|| !type.GetString()!.EndsWith($"::{Id}", StringComparison.Ordinal))
		{
			return null;
		}

		var icons = await LoadIconsAsync(cancellationToken).ConfigureAwait(false);
		return new Session(this, request.Surface, icons);
	}

	/// <summary>Invented data for the widget picker and the previews.</summary>
	internal static ZoomSnapshot Sample(DateTimeOffset now) => new()
	{
		Observed = true,
		Status = ZoomStatus.InCall,
		Call = new CallRecord(1, now - new TimeSpan(0, 12, 34)),
		Muted = true,
		VideoOn = true,
	};

	/// <summary>Null while Macro Deck has not imported the pack yet, which can take a moment after connecting.</summary>
	private async Task<CallIcons?> LoadIconsAsync(CancellationToken cancellationToken)
	{
		if (_resources is not { } resources)
		{
			return null;
		}

		try
		{
			return new CallIcons(
				await resources.GetPluginIconAsync(ActionIcons.Pack, "mic", cancellationToken).ConfigureAwait(false),
				await resources.GetPluginIconAsync(ActionIcons.Pack, "mic-off", cancellationToken).ConfigureAwait(false),
				await resources.GetPluginIconAsync(ActionIcons.Pack, "video", cancellationToken).ConfigureAwait(false),
				await resources.GetPluginIconAsync(ActionIcons.Pack, "video-off", cancellationToken).ConfigureAwait(false));
		}
		catch (UiResourceException)
		{
			return null;
		}
	}

	private sealed class Session : IUiSession
	{
		private readonly CallStatusWidget _widget;
		private readonly bool _live;
		private readonly CancellationTokenSource _closing = new();
		private readonly UiState<ZoomSnapshot> _zoom;
		private readonly UiState<CallIcons?> _icons;
		private readonly UiView _view;
		private readonly Task _iconLoading;

		public Session(CallStatusWidget widget, UiSurface surface, CallIcons? icons)
		{
			_widget = widget;
			_live = !UiWidgetSurface.IsSampleRequested(surface);
			_zoom = new UiState<ZoomSnapshot>(_live ? widget.Snapshot : Sample(widget.Now));
			_icons = new UiState<CallIcons?>(icons);
			_view = new UiView(surface, new CallStatusView(_zoom, _icons, UiWidgetSafeArea.For(surface)).Build());
			_view.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
			_view.HandlerFaulted += (_, fault) =>
				Faulted?.Invoke(this, new UiSessionFaultedEventArgs(fault.Exception.Message, fault.Exception));
			if (_live)
			{
				widget.Subscribe(Update);
				Update();
			}

			_iconLoading = icons is null ? LoadIconsLaterAsync(_closing.Token) : Task.CompletedTask;
		}

		public event EventHandler? Changed;

		public event EventHandler<UiSessionFaultedEventArgs>? Faulted;

		public UiTree BuildTree() => _view.Tree;

		public IReadOnlyList<UiPatch> DrainPatches() => _view.DrainPatches();

		public void Dispatch(UiEvent uiEvent) => _view.Dispatch(uiEvent);

		public async ValueTask DisposeAsync()
		{
			if (_live)
			{
				_widget.Unsubscribe(Update);
			}

			await _closing.CancelAsync().ConfigureAwait(false);
			await _iconLoading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			_closing.Dispose();
			_view.Dispose();
		}

		private void Update() => _zoom.Value = _widget.Snapshot;

		private async Task LoadIconsLaterAsync(CancellationToken cancellationToken)
		{
			while (_icons.Peek() is null)
			{
				await Task.Delay(_iconRetry, _widget.Time, cancellationToken).ConfigureAwait(false);
				_icons.Value = await _widget.LoadIconsAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private ZoomSnapshot Snapshot => watcher.Snapshot;

	private TimeProvider Time => time;

	private DateTimeOffset Now => time.GetUtcNow();

	private void Subscribe(Action handler) => watcher.Changed += handler;

	private void Unsubscribe(Action handler) => watcher.Changed -= handler;
}
