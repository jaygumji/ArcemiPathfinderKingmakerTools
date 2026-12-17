using ElectronNET;
using ElectronNET.API;
using ElectronNET.API.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using System.Threading.Tasks;

namespace Arcemi.SaveGameEditor
{
    public class Program
    {
        public static string Version { get; } = "3.2.0";

        public static void Main(string[] args)
        {
            CreateHostBuilder(args).Build().Run();
        }

        public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .ConfigureWebHostDefaults(webBuilder => {
                    webBuilder.UseElectron(args, ElectronAppReady);
                    webBuilder.UseStartup<Startup>();
                });

        public static async Task ElectronAppReady()
        {
            var options = new BrowserWindowOptions {
                Show = false,
                Width = 1440,
                Height = 900,
                BackgroundColor = "#172733",
                IsRunningBlazor = true,
                WebPreferences = new WebPreferences {
                    WebSecurity = true,
                    NodeIntegration = false
                }
            };

            // The Electron host reveals the window after the interactive editor or an error is rendered.
            // Electron.NET only appends the assigned port automatically for its localhost default.
            var port = ElectronNetRuntime.AspNetWebPort ?? throw new System.InvalidOperationException("The editor server has no assigned port.");
            await Electron.WindowManager.CreateWindowAsync(options, $"http://127.0.0.1:{port}");
            Electron.App.WindowAllClosed += Electron.App.Quit;
        }
    }
}
