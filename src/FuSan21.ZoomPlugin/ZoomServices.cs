using FuSan21.ZoomPlugin.Widgets;
using FuSan21.ZoomPlugin.Zoom;
using FuSan21.ZoomPlugin.Zoom.Uia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FuSan21.ZoomPlugin;

public static class ZoomServices
{
	/// <summary>Registers the watcher and controller. Every start gets a fresh surface with its own thread.</summary>
	public static IServiceCollection AddZoom(this IServiceCollection services)
	{
		services.TryAddSingleton(TimeProvider.System);
		services.TryAddSingleton<Func<IZoomSurface>>(() => new UiaZoomSurface());
		services.AddSingleton<ZoomWatcher>();
		services.AddSingleton<ZoomController>();
		services.AddSingleton<CallStatusWidget>();
		return services;
	}
}
