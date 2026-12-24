using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Actions;

/// <summary>The two-state actions. Ids, modes and states are saved in user profiles and must not change.</summary>
internal sealed partial class SwitchAction
{
	private const string Red = "#c53030";
	private const string Green = "#2f855a";
	private const string Blue = "#2b6cb0";
	private const string Grey = "#4a5568";

	public static SwitchAction Microphone(ZoomWatcher watcher, ZoomController controller)
	{
		var control = new ZoomSwitch(snapshot => snapshot.Muted, "muted", "unmuted");
		return new SwitchAction(watcher, control,
			(wanted, stop) => controller.SwitchAsync(control, ZoomTokens.Microphone, wanted, stop),
			("mute", Strings.Actions.Microphone.Mute()), ("unmute", Strings.Actions.Microphone.Unmute()),
			State("muted", MacroDeckStrings.States.Muted(), Red), State("unmuted", MacroDeckStrings.States.Unmuted(), Green))
		{
			Id = "microphone",
			Name = Strings.Actions.Microphone.Name(),
			Description = Strings.Actions.Microphone.Description(),
		};
	}

	public static SwitchAction Camera(ZoomWatcher watcher, ZoomController controller)
	{
		var control = new ZoomSwitch(snapshot => snapshot.VideoOn, "on", "off");
		return new SwitchAction(watcher, control,
			(wanted, stop) => controller.SwitchAsync(control, ZoomTokens.Camera, wanted, stop),
			("on", Strings.Actions.Camera.On()), ("off", Strings.Actions.Camera.Off()),
			State("on", MacroDeckStrings.States.On(), Green), State("off", MacroDeckStrings.States.Off(), Red))
		{
			Id = "camera",
			Name = Strings.Actions.Camera.Name(),
			Description = Strings.Actions.Camera.Description(),
		};
	}

	public static SwitchAction RaiseHand(ZoomWatcher watcher, ZoomController controller)
	{
		var control = new ZoomSwitch(snapshot => snapshot.HandRaised, "raised", "lowered");
		var choice = new PaletteSwitch(
			new ZoomTarget(ZoomArea.Palette, LabelMatch.Exact, "Raise hand"),
			new ZoomTarget(ZoomArea.Palette, LabelMatch.Exact, "Lower hand"));
		return new SwitchAction(watcher, control,
			(wanted, stop) => controller.PaletteSwitchAsync(control, choice, wanted, stop),
			("raise", Strings.Actions.RaiseHand.Raise()), ("lower", Strings.Actions.RaiseHand.Lower()),
			State("raised", Strings.States.Raised(), Blue), State("lowered", Strings.States.Lowered(), Grey))
		{
			Id = "raise-hand",
			Name = Strings.Actions.RaiseHand.Name(),
			Description = Strings.Actions.RaiseHand.Description(),
		};
	}

	public static SwitchAction ScreenShare(ZoomWatcher watcher, ZoomController controller)
	{
		var control = new ZoomSwitch(snapshot => snapshot.Sharing, "sharing", "not-sharing");
		return new SwitchAction(watcher, control,
			(wanted, stop) => controller.ShareAsync(control, wanted, stop),
			null, ("stop", Strings.Actions.ScreenShare.Stop()),
			State("sharing", Strings.States.Sharing(), Red), State("not-sharing", Strings.States.NotSharing(), Grey))
		{
			Id = "screen-share",
			Name = Strings.Actions.ScreenShare.Name(),
			Description = Strings.Actions.ScreenShare.Description(),
			RiskCategory = ActionRiskCategory.Input,
		};
	}

	public static SwitchAction Recording(ZoomWatcher watcher, ZoomController controller)
	{
		var control = new ZoomSwitch(snapshot => snapshot.Recording, "recording", "not-recording");
		return new SwitchAction(watcher, control,
			(wanted, stop) => controller.RecordAsync(control, wanted, stop),
			("start", Strings.Actions.Recording.Start()), ("stop", Strings.Actions.Recording.Stop()),
			State("recording", MacroDeckStrings.States.Recording(), Red), State("not-recording", MacroDeckStrings.States.NotRecording(), Grey))
		{
			Id = "recording",
			Name = Strings.Actions.Recording.Name(),
			Description = Strings.Actions.Recording.Description(),
		};
	}

	public static SwitchAction ChatPanel(ZoomWatcher watcher, ZoomController controller) =>
		Panel(watcher, controller, snapshot => snapshot.ChatOpen, ZoomController.Chat,
			"chat-panel", Strings.Actions.ChatPanel.Name(), Strings.Actions.ChatPanel.Description());

	public static SwitchAction PeoplePanel(ZoomWatcher watcher, ZoomController controller) =>
		Panel(watcher, controller, snapshot => snapshot.PeopleOpen, ZoomController.People,
			"people-panel", Strings.Actions.PeoplePanel.Name(), Strings.Actions.PeoplePanel.Description());

	private static SwitchAction Panel(ZoomWatcher watcher, ZoomController controller, Func<ZoomSnapshot, bool?> read,
		MovableButton button, string id, LocalizedText name, LocalizedText description)
	{
		var control = new ZoomSwitch(read, "active", "inactive");
		return new SwitchAction(watcher, control,
			(wanted, stop) => controller.PanelAsync(control, button, wanted, stop),
			("open", Strings.Actions.Panel.Open()), ("close", Strings.Actions.Panel.Close()),
			State("active", MacroDeckStrings.States.Active(), Blue), State("inactive", MacroDeckStrings.States.Inactive(), Grey))
		{
			Id = id,
			Name = name,
			Description = description,
		};
	}
}
