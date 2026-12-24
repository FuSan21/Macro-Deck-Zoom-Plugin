using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Previews;
using MacroDeck.Ui.Runtime;

namespace FuSan21.ZoomPlugin.Widgets;

/// <summary>Previews cannot reach the bundled icons, so they show the version in words.</summary>
internal static class CallStatusPreviews
{
	[UiPreview("In a call", Profile = UiPreviewProfiles.Widget)]
	public static UiElement InCall() => Build(CallStatusWidget.Sample(DateTimeOffset.UtcNow));

	[UiPreview("Long call", Profile = UiPreviewProfiles.Widget)]
	public static UiElement LongCall() => Build(CallStatusWidget.Sample(DateTimeOffset.UtcNow - TimeSpan.FromHours(3)) with
	{
		Muted = false,
		VideoOn = false,
	});

	[UiPreview("Unknown start", Profile = UiPreviewProfiles.Widget)]
	public static UiElement UnknownStart() => Build(CallStatusWidget.Sample(DateTimeOffset.UtcNow) with { Call = new CallRecord(1, null) });

	[UiPreview("Unknown devices", Profile = UiPreviewProfiles.Widget)]
	public static UiElement UnknownDevices() => Build(CallStatusWidget.Sample(DateTimeOffset.UtcNow) with { Muted = null, VideoOn = null });

	[UiPreview("No call", Profile = UiPreviewProfiles.Widget)]
	public static UiElement Idle() => Build(new ZoomSnapshot { Status = ZoomStatus.Idle });

	[UiPreview("Zoom closed", Profile = UiPreviewProfiles.Widget)]
	public static UiElement NotRunning() => Build(new ZoomSnapshot { Status = ZoomStatus.NotRunning });

	[UiPreview("Controls hidden", Profile = UiPreviewProfiles.Widget)]
	public static UiElement ControlsHidden() => Build(new ZoomSnapshot { Status = ZoomStatus.ControlsHidden });

	private static UiElement Build(ZoomSnapshot snapshot) =>
		new CallStatusView(new UiState<ZoomSnapshot>(snapshot), new UiState<CallIcons?>(null), UiSize.FromBasis(0.08)).Build();
}
