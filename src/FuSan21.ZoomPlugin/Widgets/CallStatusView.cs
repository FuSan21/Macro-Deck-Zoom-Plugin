using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Localization;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.References;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;

namespace FuSan21.ZoomPlugin.Widgets;

/// <summary>Icons of the bundled pack. Without them the widget uses words.</summary>
internal sealed record CallIcons(UiResource Microphone, UiResource MicrophoneOff, UiResource Camera, UiResource CameraOff);

/// <summary>The call time with the microphone and camera state, or one line when there is no call to show.</summary>
internal sealed class CallStatusView(UiState<ZoomSnapshot> zoom, UiState<CallIcons?> icons, UiSize padding)
{
	// Readable on light and dark tiles.
	private const string Green = "#1a9150";
	private const string Red = "#e03e3e";

	private bool InCall => zoom.Value.Status == ZoomStatus.InCall;

	private DateTimeOffset? Start => InCall ? zoom.Value.Call?.StartedAt : null;

	public UiElement Build() => new UiResponsive
	{
		Key = "call",
		Default = Tile("tall", UiComponentDirections.Vertical, timeSize: 0.24, iconSize: 0.38),
		Variants =
		[
			new UiResponsiveVariant
			{
				MinAspect = 1.5,
				Content = Tile("wide", UiComponentDirections.Horizontal, timeSize: 0.34, iconSize: 0.48),
			},
		],
	};

	private UiStack Tile(string key, string direction, double timeSize, double iconSize) => new()
	{
		Key = key,
		Direction = direction,
		Justify = UiComponentJustify.Center,
		Align = UiComponentAlignments.Center,
		Gap = 0.05,
		Padding = padding,
		Children =
		[
			new UiWhen
			{
				Key = "time-shown",
				Condition = () => Start is not null,
				Content = () => new UiProgressText
				{
					Key = "time",
					Value = UiValue.From(() => UiProgressReference.Advancing(0, Start ?? DateTimeOffset.UnixEpoch)),
					Format = UiProgressFormats.Elapsed,
					Size = timeSize,
					MinSize = timeSize * 0.6,
					Weight = UiComponentTextWeights.Bold,
					Align = UiComponentAlignments.Center,
				},
			},
			new UiWhen
			{
				Key = "status-shown",
				Condition = () => Start is null,
				Content = () => new UiTextRun
				{
					Key = "status",
					Text = UiText.FromLocalized(StatusText),
					Size = 0.15,
					MinSize = 0.1,
					Weight = UiComponentTextWeights.SemiBold,
					Role = UiValue.From(() => InCall ? UiComponentTextRoles.Primary : UiComponentTextRoles.Secondary),
					Align = UiComponentAlignments.Center,
					Wrap = true,
					MaxLines = 2,
				},
			},
			new UiWhen
			{
				Key = "devices-shown",
				Condition = () => InCall,
				Content = () => new UiStack
				{
					Key = "devices",
					Direction = UiValue.From(() => icons.Value is null ? UiComponentDirections.Vertical : UiComponentDirections.Horizontal),
					Justify = UiComponentJustify.Center,
					Align = UiComponentAlignments.Center,
					Gap = 0.03,
					Children =
					[
						.. Device("microphone", () => !zoom.Value.Muted, set => set.Microphone, set => set.MicrophoneOff,
							MacroDeckStrings.States.Unmuted(), MacroDeckStrings.States.Muted(), iconSize),
						.. Device("camera", () => zoom.Value.VideoOn, set => set.Camera, set => set.CameraOff,
							Strings.Widget.CameraOn(), Strings.Widget.CameraOff(), iconSize),
					],
				},
			},
		],
	};

	/// <summary>One device as an icon, or in words without icons. An unknown state shows nothing.</summary>
	private UiElement[] Device(string key, Func<bool?> isOn, Func<CallIcons, UiResource> onIcon, Func<CallIcons, UiResource> offIcon,
		LocalizedString onText, LocalizedString offText, double iconSize) =>
	[
		new UiWhen
		{
			Key = $"{key}-icon-shown",
			Condition = () => icons.Value is not null && isOn() is not null,
			Content = () => new UiImage
			{
				Key = $"{key}-icon",
				Source = UiValue.Optional(() => icons.Value is { } set
					? UiValue.Of(isOn() == true ? onIcon(set) : offIcon(set))
					: UiValue.None<UiResource>()),
				Tint = UiValue.From(() => isOn() == true ? Green : Red),
				Size = iconSize,
			},
		},
		new UiWhen
		{
			Key = $"{key}-text-shown",
			Condition = () => icons.Value is null && isOn() is not null,
			Content = () => new UiTextRun
			{
				Key = $"{key}-text",
				Text = UiText.FromLocalized(() => isOn() == true ? onText : offText),
				Color = UiValue.From(() => isOn() == true ? Green : Red),
				Size = 0.12,
				MinSize = 0.08,
				Align = UiComponentAlignments.Center,
			},
		},
	];

	private LocalizedString StatusText() => zoom.Value.Status switch
	{
		ZoomStatus.InCall => Strings.Widget.InCall(),
		ZoomStatus.ControlsHidden => Strings.Widget.ControlsHidden(),
		ZoomStatus.Idle => Strings.Widget.Idle(),
		_ => Strings.Widget.NotRunning(),
	};
}
