using FuSan21.ZoomPlugin;
using MacroDeck.Plugin.Hosting;
using MacroDeck.Plugin.Serilog;

var builder = MacroDeckPlugin.CreatePlugin(args)
	.UseMacroDeckLogging()
	.UseLocalization(Strings.LocalizationCatalog)
	.RegisterIntegration<PluginIntegration>();
builder.Services.AddZoom();

await builder.Build().RunAsync();
