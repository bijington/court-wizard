using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using CourtWizard.Advisor;
using CourtWizard.ArcaneLens;
using CourtWizard.HeraldsEye;
using CourtWizard.Quest;
using CourtWizard.Speech;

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
            .AddQuest();
        
        // Voice command services
        // Use online SpeechToText for better accuracy (uses Apple's cloud services like Notes app)
        builder.Services.AddSingleton<ISpeechToText>(SpeechToText.Default);
        builder.Services.AddSingleton<ISpeechRecognitionService, SpeechRecognitionService>();
        // builder.Services.AddSingleton<IDataChangeNotifier, DataChangeNotifier>();
        builder.Services.AddSingleton<INavigationRegistry, NavigationRegistry>();
        builder.Services.AddScoped<IVoiceCommandService, VoiceCommandService>();

        // Voice overlay using WindowOverlay pattern (cross-platform)
        builder.UseVoiceOverlay();

        return builder.Build();
    }
}