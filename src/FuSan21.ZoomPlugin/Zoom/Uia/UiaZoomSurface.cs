using System.Diagnostics;
using System.Runtime.InteropServices;
using Interop.UIAutomationClient;

namespace FuSan21.ZoomPlugin.Zoom.Uia;

/// <summary>Reads and presses Zoom through COM UI Automation. Create one per start and dispose it on stop.</summary>
public sealed class UiaZoomSurface : IZoomSurface, IDisposable
{
	private const string MeetingClass = "ConfMultiTabContentWndClass";
	private const string FloatingClass = "ZPFloatVideoWndClass";
	private const string SharingClass = "ZPFloatToolbarClass";
	private const string ToolbarClass = "ZPControlPanelClass";
	private const string VideoClass = "VideoRenderWndClass";
	private const string LeavePromptClass = "zLeaveWndClass";
	private const string MarkerClass = "ZPReactionAwarenessWndClass";
	private const string AnnotationClass = "ZoomAnnoWindowWndClass";
	private const string ChatWindowClass = "ZConfChatPopupContainerWndClass";
	private const string PeopleWindowClass = "ZPlistPopupContainerWndClass";

	private const int ButtonType = 50000;
	private const int ListType = 50008;
	private const int PaneType = 50033;
	private const int TabType = 50018;
	private const int NameProperty = 30005;
	private const int ControlTypeProperty = 30003;
	private const int EnabledProperty = 30010;
	private const int InvokePattern = 10000;
	private const int LegacyPattern = 10018;
	private const uint CallTimeoutMs = 2000;
	private const int MaxDepth = 20;
	private static readonly TimeSpan _readLimit = TimeSpan.FromSeconds(2);

	/// <summary>Button, list item, menu item, tab item and split button.</summary>
	private static readonly HashSet<int> _pressable = [50000, 50007, 50011, 50019, 50031];

	private readonly UiaThread _thread = new(NativeMethods.UseRealPixels);
	private Client? _client;
	private int? _meetingProcessId;

	public Task<ZoomReading> ReadAsync(int? followedProcessId, CancellationToken cancellationToken) =>
		RunAsync(() => Read(followedProcessId), cancellationToken);

	public Task<PressOutcome> PressAsync(ZoomTarget target, CancellationToken cancellationToken) =>
		RunAsync(() => WithControl(target, element => element is null ? PressOutcome.NotFound : Press(element)), cancellationToken);

	public Task<bool> ExistsAsync(ZoomTarget target, CancellationToken cancellationToken) =>
		RunAsync(() => WithControl(target, element => element is not null), cancellationToken);

	public Task<bool> IsOpenAsync(ZoomArea area, CancellationToken cancellationToken) =>
		RunAsync(() => WindowsOf(area).Count > 0, cancellationToken);

	public Task ClosePaletteAsync(CancellationToken cancellationToken) => RunAsync(
		() =>
		{
			WindowsOf(ZoomArea.Palette).ForEach(palette => NativeMethods.SendEscape(palette.Handle));
			return true;
		}, cancellationToken);

	public Task<StopShareOutcome> ClickStopShareAsync(CancellationToken cancellationToken) =>
		RunAsync(ClickStopShare, cancellationToken);

	public void Dispose() => _thread.Dispose();

	private async Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken)
	{
		try
		{
			return await _thread.RunAsync(work, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (IsAutomationError(exception))
		{
			throw new ZoomAutomationException("Zoom did not answer UI Automation.", exception);
		}
	}

	// Timeouts and refusals do not surface as COMException.
	private static bool IsAutomationError(Exception exception) =>
		exception is COMException or TimeoutException or InvalidOperationException or NotImplementedException
			or UnauthorizedAccessException or InvalidCastException;

	private ZoomReading Read(int? followedProcessId)
	{
		var processIds = NativeMethods.ZoomProcessIds();
		if (processIds.Count == 0)
		{
			_meetingProcessId = null;
			return new ZoomReading();
		}

		var windows = NativeMethods.WindowsOf(processIds);
		var meetings = windows.Where(IsMeetingWindow).ToList();
		_meetingProcessId = meetings.Exists(window => window.ProcessId == followedProcessId)
			? followedProcessId
			: meetings.FirstOrDefault()?.ProcessId;
		var reading = new ZoomReading { ZoomRunning = true, ProcessIds = processIds, MeetingProcessId = _meetingProcessId };
		if (_meetingProcessId is not { } processId)
		{
			return reading;
		}

		var own = windows.Where(window => window.ProcessId == processId).ToList();
		reading = reading with
		{
			Window = meetings.Exists(window => window.ProcessId == processId && !window.Minimised)
				? MeetingWindow.Visible
				: MeetingWindow.Minimised,
			LeavePromptOpen = own.Exists(window => window is { ClassName: LeavePromptClass, Visible: true }),
			SharingToolbarVisible = own.Exists(window => window is { ClassName: SharingClass, Visible: true }),
		};

		var watch = Stopwatch.StartNew();
		var labels = new List<string>();
		foreach (var toolbar in own.Where(window => window.ClassName == ToolbarClass))
		{
			if (!TryReadLabels(toolbar, labels, watch))
			{
				return reading with { ToolbarFailed = true };
			}
		}

		var microphone = Label(ZoomTokens.Microphone);
		var camera = Label(ZoomTokens.Camera);
		var view = ReadMeetingView(
			own, ZoomLabels.ParsePanelOpen(Label(ZoomTokens.Chat)), ZoomLabels.ParsePanelOpen(Label(ZoomTokens.People)), watch);
		return reading with
		{
			ToolbarPresent = microphone is not null || camera is not null || Label(ZoomTokens.Leave) is not null,
			Muted = ZoomLabels.ParseMuted(microphone),
			VideoOn = ZoomLabels.ParseVideoOn(camera),
			RecordingLabel = ZoomLabels.ParseRecording(labels),
			ChatOpen = view.Chat,
			PeopleOpen = view.People,
			SharingExtrasVisible = own.Exists(window => window is { ClassName: AnnotationClass, Visible: true }),
			OwnTile = view.Tile,
			OwnMarker = ReadOwnMarker(own, watch),
		};

		string? Label(string token) => labels.Find(label => ZoomLabels.HasToken(label, token));
	}

	private static bool IsMeetingWindow(ZoomWindow window) =>
		window.Visible && window.ClassName is MeetingClass or FloatingClass or SharingClass;

	/// <summary>
	/// Reads the panels and the user's own tile. Zoom drops an unpinned panel button from the toolbar, so the panel
	/// itself is the second source: its own window when popped out, or an accelerator only the open panel shows.
	/// The tile is in a video window in speaker view, and in the meeting window in gallery view.
	/// </summary>
	private (bool? Chat, bool? People, OwnTile? Tile) ReadMeetingView(
		List<ZoomWindow> windows, bool? chat, bool? people, Stopwatch watch)
	{
		chat = windows.Exists(window => window is { ClassName: ChatWindowClass, Visible: true }) ? true : chat;
		people = windows.Exists(window => window is { ClassName: PeopleWindowClass, Visible: true }) ? true : people;
		var tile = ReadOwnTile(windows, watch);
		if (chat is not null && people is not null && tile is not null || FullWindow(windows) is not { } meeting)
		{
			return (chat, people, tile);
		}

		var (chatShown, peopleShown) = (false, false);
		var tiles = new List<string>();
		try
		{
			// Lists hold people and messages, which are not needed and can be long.
			Visit(meeting, element =>
			{
				ThrowIfTooSlow(watch);
				var type = element.CachedControlType;
				if (type is not (TabType or ButtonType or PaneType) || element.CachedName is not { Length: > 0 } name)
				{
					return false;
				}

				chatShown |= type == TabType && ZoomLabels.HasToken(name, "Ctrl+L");
				peopleShown |= type == ButtonType && ZoomLabels.HasToken(name, "Alt+I");
				if (type == PaneType)
				{
					// These labels name people. They stay in this method and only flags leave it.
					tiles.Add(name);
				}

				return false;
			}, skipChildrenOf: ListType);
			return (chat ?? chatShown, people ?? peopleShown, tile ?? ZoomLabels.ParseOwnTile(tiles));
		}
		catch (Exception exception) when (IsAutomationError(exception))
		{
			return (chat, people, tile);
		}
	}

	private OwnMarker? ReadOwnMarker(List<ZoomWindow> windows, Stopwatch watch)
	{
		if (FullWindow(windows) is null)
		{
			return null;
		}

		if (windows.Find(window => window is { ClassName: MarkerClass, Visible: true }) is not { } marker)
		{
			return OwnMarker.Nothing;
		}

		var labels = new List<string>();
		return TryReadLabels(marker, labels, watch) ? ZoomLabels.ParseOwnMarker(labels) : null;
	}

	private static ZoomWindow? FullWindow(List<ZoomWindow> windows) =>
		windows.Find(window => window is { ClassName: MeetingClass, Visible: true, Minimised: false });

	private static void ThrowIfTooSlow(Stopwatch watch)
	{
		if (watch.Elapsed > _readLimit)
		{
			throw new TimeoutException();
		}
	}

	private OwnTile? ReadOwnTile(List<ZoomWindow> windows, Stopwatch watch)
	{
		var tiles = new HashSet<OwnTile>();
		foreach (var window in windows.Where(window => window is { ClassName: VideoClass, Visible: true }))
		{
			// These labels name people. They stay in this method and only flags leave it.
			var labels = new List<string>();
			if (!TryReadLabels(window, labels, watch))
			{
				return null;
			}

			if (ZoomLabels.ParseOwnTile(labels) is { } tile)
			{
				tiles.Add(tile);
			}
		}

		// The floating view repeats the tile, so equal answers are one answer.
		return tiles.Count == 1 ? tiles.Single() : null;
	}

	/// <summary>False when the window exists but could not be read. A window that just closed has no labels.</summary>
	private bool TryReadLabels(ZoomWindow window, List<string> labels, Stopwatch watch)
	{
		try
		{
			Visit(window, element =>
			{
				ThrowIfTooSlow(watch);
				if (element.CachedName is { Length: > 0 } name)
				{
					labels.Add(name);
				}

				return false;
			});
			return true;
		}
		catch (Exception exception) when (IsAutomationError(exception))
		{
			return !NativeMethods.IsWindow(window.Handle);
		}
	}

	private List<ZoomWindow> WindowsOf(ZoomArea area)
	{
		var (className, visibleOnly) = area switch
		{
			// Both keep working while hidden: behind the floating view, and after More was closed.
			ZoomArea.Toolbar => (ToolbarClass, false),
			ZoomArea.More => ("ZGridMultiLevelPopupWndClass", false),
			ZoomArea.Palette => ("ZPReactionWndClass", true),
			ZoomArea.RecordingMenu => ("RecordInProgressMenu", true),
			ZoomArea.LeavePrompt => (LeavePromptClass, true),
			ZoomArea.Message => ("zChangeNameWndClass", true),
			ZoomArea.SharePicker => ("ZPShareEntranceClass", true),
			_ => throw new ArgumentOutOfRangeException(nameof(area), area, null),
		};

		return _meetingProcessId is not { } processId
			? []
			: [.. NativeMethods.WindowsOf(new HashSet<int> { processId })
				.Where(window => window.ClassName == className && (window.Visible || !visibleOnly))];
	}

	private T WithControl<T>(ZoomTarget target, Func<IUIAutomationElement?, T> use)
	{
		foreach (var window in WindowsOf(target.Area))
		{
			var found = false;
			var result = default(T);
			Visit(window, element =>
			{
				if (!_pressable.Contains(element.CachedControlType) || !Matches(target, element.CachedName))
				{
					return false;
				}

				found = true;
				result = use(element);
				return true;
			});
			if (found)
			{
				return result!;
			}
		}

		return use(null);
	}

	private static bool Matches(ZoomTarget target, string? name) => name is { Length: > 0 } && target.Labels.Any(label => target.Match switch
	{
		LabelMatch.Token => ZoomLabels.HasToken(name, label),
		LabelMatch.Exact => name.Equals(label, StringComparison.OrdinalIgnoreCase),
		_ => name.StartsWith(label, StringComparison.OrdinalIgnoreCase),
	});

	private static PressOutcome Press(IUIAutomationElement element)
	{
		if (element.CachedIsEnabled == 0)
		{
			return PressOutcome.Disabled;
		}

		// The legacy action worked on every control tried. Some controls only offer Invoke.
		var legacy = Try<IUIAutomationLegacyIAccessiblePattern>(element, LegacyPattern, pattern => pattern.DoDefaultAction());
		return legacy == PressOutcome.Refused
			? Try<IUIAutomationInvokePattern>(element, InvokePattern, pattern => pattern.Invoke())
			: legacy;
	}

	private static PressOutcome Try<TPattern>(IUIAutomationElement element, int patternId, Action<TPattern> press)
		where TPattern : class
	{
		object? pattern = null;
		try
		{
			pattern = element.GetCurrentPattern(patternId);
			if (pattern is not TPattern typed)
			{
				return PressOutcome.Refused;
			}

			press(typed);
			return PressOutcome.Pressed;
		}
		catch (Exception exception) when (exception is InvalidOperationException or NotImplementedException)
		{
			return PressOutcome.Refused;
		}
		catch (Exception exception) when (exception is TimeoutException or COMException)
		{
			return PressOutcome.Uncertain;
		}
		finally
		{
			Release(pattern);
		}
	}

	private StopShareOutcome ClickStopShare()
	{
		if (NativeMethods.IsBusy())
		{
			return StopShareOutcome.UserBusy;
		}

		var toolbars = _meetingProcessId is { } processId
			? NativeMethods.WindowsOf(new HashSet<int> { processId }).Where(window => window is { ClassName: SharingClass, Visible: true }).ToList()
			: [];
		if (toolbars is not [var toolbar] || StopButton(toolbar) is not { } button)
		{
			return StopShareOutcome.ToolbarHidden;
		}

		if (!NativeMethods.GetCursorPos(out var before))
		{
			return StopShareOutcome.InputRefused;
		}

		var target = new NativePoint { X = (button.left + button.right) / 2, Y = (button.top + button.bottom) / 2 };
		try
		{
			if (!NativeMethods.SetCursorPos(target.X, target.Y)
				|| !NativeMethods.GetCursorPos(out var moved) || moved.X != target.X || moved.Y != target.Y)
			{
				return StopShareOutcome.InputRefused;
			}

			// The toolbar slides and other windows can cover it, so everything is checked again at the cursor.
			if (StopButton(toolbar) is not { } again
				|| target.X < again.left || target.X >= again.right || target.Y < again.top || target.Y >= again.bottom
				|| !NativeMethods.IsPointIn(target, toolbar.Handle))
			{
				return StopShareOutcome.Covered;
			}

			if (NativeMethods.IsBusy())
			{
				return StopShareOutcome.UserBusy;
			}

			if (!NativeMethods.Click())
			{
				return StopShareOutcome.InputRefused;
			}

			// Zoom reads the cursor position when it handles the click.
			Thread.Sleep(60);
			return StopShareOutcome.Clicked;
		}
		finally
		{
			if (NativeMethods.GetCursorPos(out var now) && now.X == target.X && now.Y == target.Y)
			{
				NativeMethods.SetCursorPos(before.X, before.Y);
			}
		}
	}

	/// <summary>The rectangle of the only "Stop share" button, or null when it is missing, empty or ambiguous.</summary>
	private tagRECT? StopButton(ZoomWindow toolbar)
	{
		var found = new List<tagRECT>();
		Visit(toolbar, element =>
		{
			if (_pressable.Contains(element.CachedControlType) && ZoomLabels.HasToken(element.CachedName, ZoomTokens.Share))
			{
				found.Add(element.CurrentBoundingRectangle);
			}

			return false;
		});
		return found is [var only] && only.right > only.left && only.bottom > only.top ? only : null;
	}

	/// <summary>Walks a window's elements in tree order until the visitor returns true.</summary>
	private void Visit(ZoomWindow window, Func<IUIAutomationElement, bool> visitor, int skipChildrenOf = 0)
	{
		_client ??= new Client();
		var root = _client.Automation.ElementFromHandleBuildCache(window.Handle, _client.Cache);
		try
		{
			_ = root is not null && Walk(root, 0);
		}
		finally
		{
			Release(root);
		}

		bool Walk(IUIAutomationElement element, int depth)
		{
			if (visitor(element))
			{
				return true;
			}

			if (depth >= MaxDepth || element.CachedControlType == skipChildrenOf)
			{
				return false;
			}

			var children = element.FindAllBuildCache(TreeScope.TreeScope_Children, _client.Everything, _client.Cache);
			try
			{
				for (var i = 0; i < (children?.Length ?? 0); i++)
				{
					var child = children!.GetElement(i);
					try
					{
						if (Walk(child, depth + 1))
						{
							return true;
						}
					}
					finally
					{
						Release(child);
					}
				}

				return false;
			}
			finally
			{
				Release(children);
			}
		}
	}

	private static void Release(object? instance)
	{
		if (instance is not null && Marshal.IsComObject(instance))
		{
			_ = Marshal.ReleaseComObject(instance);
		}
	}

	/// <summary>The reusable COM objects. They live as long as the thread that made them.</summary>
	private sealed class Client
	{
		public Client()
		{
			Automation = new CUIAutomation8();
			if (Automation is IUIAutomation2 settings)
			{
				// Otherwise a press can pull the focus out of the user's app.
				settings.AutoSetFocus = 0;
				settings.ConnectionTimeout = CallTimeoutMs;
				settings.TransactionTimeout = CallTimeoutMs;
			}

			Everything = Automation.CreateTrueCondition();
			Cache = Automation.CreateCacheRequest();
			Cache.TreeFilter = Everything;
			Cache.AddProperty(NameProperty);
			Cache.AddProperty(ControlTypeProperty);
			Cache.AddProperty(EnabledProperty);
		}

		public IUIAutomation Automation { get; }

		public IUIAutomationCondition Everything { get; }

		public IUIAutomationCacheRequest Cache { get; }
	}
}
