using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using CourtWizard.Advisor;
using CourtWizard.ArcaneLens;
using CourtWizard.HeraldsEye;
using CourtWizard.Quest;
using CourtWizard.Summoner;

namespace CourtWizard;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                fonts.AddFont("MedievalSharp-Regular.ttf", "MedievalSharpRegular");
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif
        
        // Load configuration using Shiny's platform bundle support
        // This loads appsettings.json from platform-specific locations:
        // - Android: Assets folder
        // - iOS/Mac: Bundle Resources
        // - Windows: Embedded resources
        // In DEBUG mode, also loads appsettings.Development.json for local API keys
#if DEBUG
        builder.Configuration.AddJsonPlatformBundle("Development");
#else
		builder.Configuration.AddJsonPlatformBundle();
#endif

        builder.Services
            .AddAdvisor()
            .AddArcaneLens()
            .AddHeraldsEye()
            .AddQuest()
            .AddSummoner();
        
        // Voice overlay using WindowOverlay pattern (cross-platform)
        builder.UseVoiceOverlay();

        return builder.Build();
    }
}