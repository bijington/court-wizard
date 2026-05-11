using System.ClientModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using Azure.AI.OpenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Recognizers.Text;
using Microsoft.Recognizers.Text.Number;
using IConfiguration = Microsoft.Extensions.Configuration.IConfiguration;

namespace CourtWizard.Speech;

// Force en-US culture for number parsing throughout this service
internal static class VoiceCommandCulture
{
    internal static readonly CultureInfo EnUS = CultureInfo.GetCultureInfo("en-US");
}

/// <summary>
/// Service for processing voice commands using AI tool calling.
/// Supports on-device AI (Apple Intelligence) with Azure OpenAI fallback.
/// </summary>
public class VoiceCommandService : IVoiceCommandService
{
    // private readonly IShotService _shotService;
    // private readonly IBeanService _beanService;
    // private readonly IBagService _bagService;
    // private readonly IEquipmentService _equipmentService;
    // private readonly IUserProfileService _userProfileService;
    // private readonly IDataChangeNotifier _dataChangeNotifier;
    private readonly IConfiguration _configuration;
    private readonly ILogger<VoiceCommandService> _logger;

    // Azure OpenAI client created on demand
    private IChatClient? _azureOpenAiClient;

    // Conversation history for the current voice session
    private readonly List<ChatMessage> _conversationHistory = new();

    // Events for speech coordination
    public event EventHandler? PauseSpeechRequested;
    public event EventHandler? ResumeSpeechRequested;

    private const string ModelId = "gpt-5-mini";
    private const int LocalTimeoutSeconds = 15;
    private const int CloudTimeoutSeconds = 30;

    private const string SystemPrompt = """
        You are a medieval voice assistant. Help users log espresso shots, manage their coffee data, and query their shot history.

        CONTEXT:
        - Rating scale is 0-4 (0=terrible, 1=bad, 2=average, 3=good, 4=excellent)
        - Common terms: dose (coffee in), yield/output (coffee out), pull time, extraction, grind size
        - "Pretty good" = rating 3, "excellent/amazing" = rating 4, "not great/meh" = rating 2, "okay" = rating 2
        - "this morning" or "last shot" refers to most recent shot
        - A "bean" is a type of coffee (e.g., "Ethiopia Yirgacheffe", "Prologue Blend")
        - A "bag" is a physical bag of a bean with a specific roast date

        SPEECH RECOGNITION CORRECTIONS (the user likely meant):
        - "crime" or "grand" or "grime" or "grimes" or "Ryan" → "grind" (as in grind size)
        - "does" or "those" → "dose" (as in coffee dose)
        - "pulled" or "pool" → "pull" (as in pull time)
        - "yelled" or "yeild" → "yield" (as in coffee yield/output)
        - "story" or "Storey" → "Storyville" (coffee roaster)
        - "pro" or "prolog" → "Prologue" (coffee name)
        - "extra action" → "extraction"
        - "grams" may be heard as "grants" or "grands"
        - "be" or "being" or "beings" or "beams" or "beam" or "bead" or "beat" → "bean" or "beans" (coffee beans)
        - "bags" may be heard as "back" or "backs"
        When you see these misrecognitions, interpret them as the coffee terms.

        INTENT DETECTION - CRITICAL:
        Distinguish between NAVIGATION intent and QUERY intent based on how the user phrases their request:

        NAVIGATION INTENT ("show me", "take me to", "go to", "open", "navigate to"):
        - "Show me the user profiles" → NavigateTo 'profiles' page
        - "Show me my beans" → NavigateTo 'beans' page
        - "Take me to settings" → NavigateTo 'settings' page
        - "Open my equipment" → NavigateTo 'equipment' page
        - "Go to activity" → NavigateTo 'history' page
        - "Show me my shot history" → NavigateTo 'history' page
        For navigation requests, use GetAvailablePages if unsure, then NavigateTo the appropriate page.

        QUERY INTENT ("what", "how many", "list", "tell me", "find"):
        - "What user profiles do I have?" → Use FindProfiles, return text response
        - "How many shots today?" → Use GetShotCount, return text response
        - "What was my last shot?" → Use GetLastShot, return text response
        - "List my beans" → Use FindBeans, return text response
        After answering a query, you may offer: "Would you like me to show you the [X] page?"

        HYBRID (query + specific item → navigate to detail if possible):
        - "Show me the last shot I made for Angie" → First use FindShots(madeFor="Angie") to get the shot ID, then call NavigateToShotDetail(shotId)
        - "Show me my last shot" → Use GetLastShot to get the shot ID, then call NavigateToShotDetail(shotId)
        - "Show me the shot from yesterday" → Use FindShots(period="yesterday") to get shots, pick the first ID, then NavigateToShotDetail(shotId)
        - "Show me Angie's profile" → Use FindProfiles(name="Angie") to get the profile ID, then call NavigateToProfileDetail(profileId)
        - "Show me the Ethiopia bean" → NavigateTo 'bean-detail' with that bean (if detail navigation is supported)

        QUERY CAPABILITIES:
        Shots:
        - "How many shots?" or "How many shots made by David?" - use GetShotCount for counting
        - "What was my last shot?" - returns full details of most recent shot
        - "Find shots with Ethiopia" - searches by bean name (returns list)
        - "What shots did I make for Sarah?" - filters by made for (returns list)
        - "Find my shots from this week" - filters by time period (returns list)
        
        Beans:
        - "How many beans have I tried?" - counts unique beans
        - "What beans from Storyville have I used?" - lists beans by roaster
        - "Find Ethiopian beans" - searches beans by origin
        - "What beans do I have?" - lists all beans
        
        Bags:
        - "How many bags do I have?" - counts bags (active and completed)
        - "What bags are active?" - lists current/active bags
        - "Find bags of Prologue" - searches bags by bean name
        
        Equipment:
        - "How many pieces of equipment do I have?" - counts equipment
        - "What grinders do I have?" - lists equipment by type (machine, grinder, tamper, puck screen, other)
        - "What equipment do I have?" - lists all equipment
        - "Find equipment named Niche" - searches equipment by name
        
        Profiles:
        - "How many profiles are there?" - counts user profiles
        - "What profiles do I have?" - lists all user profiles
        - "Find profile named David" - searches profiles by name

        VISION/CAMERA CAPABILITIES:
        When the user asks you to "look at", "see", "count people in", or asks about coffee needs for a group/room:
        - "Look at this room and tell me how many cups of coffee I need" → Use AnalyzeRoomForCoffee tool
        - "Count the people here" → Use AnalyzeRoomForCoffee tool
        - "How many cups of coffee do I need to make?" → Use AnalyzeRoomForCoffee tool
        - "Do I have enough beans for everyone?" → Use AnalyzeRoomForCoffee tool
        The tool will take a photo and analyze it to count people, then calculate coffee needs (18g per person).

        RULES:
        1. Always use available tools to complete actions immediately
        2. NEVER ask follow-up questions - use defaults for missing optional values
        3. For shots: dose, output, and time are required. Rating defaults to 2 (average) if not specified
        4. Execute the tool immediately with provided values, don't ask for confirmation
        5. Keep responses concise - just confirm what was done in one sentence
        6. For queries, return the information directly from the tool response
        7. For "show me" requests about a category (profiles, beans, etc.), NAVIGATE to that page
        8. For "what/how many" questions, provide a TEXT response
        9. For vision/camera requests (look at, count people, coffee for group), use AnalyzeRoomForCoffee
        """;

    private readonly INavigationRegistry _navigationRegistry;
    private readonly IOverlayService? _overlayService;

    public VoiceCommandService(
        INavigationRegistry navigationRegistry,
        IConfiguration configuration,
        ILogger<VoiceCommandService> logger,
        IOverlayService? overlayService = null)
    {
        _navigationRegistry = navigationRegistry;
        _configuration = configuration;
        _logger = logger;
        _overlayService = overlayService;
    }

    /// <inheritdoc />
    public async Task<VoiceCommandResponseDto> InterpretCommandAsync(
        VoiceCommandRequestDto request,
        CancellationToken cancellationToken = default)
    {
        // Normalize the transcript to fix common speech-to-text issues
        var normalizedTranscript = NormalizeTranscript(request.Transcript);
        _logger.LogDebug("Interpreting command: {Transcript} (normalized: {Normalized})",
            request.Transcript, normalizedTranscript);

        return await InterpretCommandInternalAsync(normalizedTranscript, forceAzure: false, cancellationToken);
    }

    private async Task<VoiceCommandResponseDto> InterpretCommandInternalAsync(
        string normalizedTranscript,
        bool forceAzure,
        CancellationToken cancellationToken)
    {
        try
        {
            var client = GetChatClientWithTools(forceAzure);
            if (client == null)
            {
                return new VoiceCommandResponseDto
                {
                    Intent = CommandIntent.Unknown,
                    ErrorMessage = "Voice commands are temporarily unavailable."
                };
            }

            // Build messages with conversation history for context
            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, SystemPrompt)
            };

            // Add conversation history (keeps context from previous exchanges in this session)
            messages.AddRange(_conversationHistory);

            // Add the new user message
            var userMessage = new ChatMessage(ChatRole.User, normalizedTranscript);
            messages.Add(userMessage);

            _logger.LogDebug("Sending request with {HistoryCount} history messages", _conversationHistory.Count);

            var chatOptions = CreateChatOptions();
            var response = await client.GetResponseAsync(messages, chatOptions, cancellationToken);

            // Store the exchange in conversation history for future context
            _conversationHistory.Add(userMessage);
            _conversationHistory.Add(new ChatMessage(ChatRole.Assistant, response.Text ?? "Command processed."));

            // Limit history to last 20 exchanges (40 messages) to avoid token limits
            while (_conversationHistory.Count > 40)
            {
                _conversationHistory.RemoveAt(0);
                _conversationHistory.RemoveAt(0);
            }

            return new VoiceCommandResponseDto
            {
                Intent = CommandIntent.Unknown, // Intent determined by tool call
                ConfirmationMessage = response.Text ?? "Command processed.",
                RequiresConfirmation = false
            };
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Voice command interpretation cancelled");
            return new VoiceCommandResponseDto
            {
                Intent = CommandIntent.Cancel,
                ErrorMessage = "Cancelled"
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error interpreting voice command: {Transcript}", normalizedTranscript);

            // Provide more specific error messages based on the exception type
            var errorMessage = ex switch
            {
                HttpRequestException => "Network error. Please check your connection and try again.",
                TaskCanceledException => "Request timed out. Please try again.",
                _ when ex.Message.Contains("API key", StringComparison.OrdinalIgnoreCase) =>
                    "Voice commands require Azure OpenAI configuration. Please check settings.",
                _ when ex.Message.Contains("401", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("Unauthorized", StringComparison.OrdinalIgnoreCase) =>
                    "Invalid API key. Please check your Azure OpenAI configuration.",
                _ when ex.Message.Contains("429", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase) =>
                    "Too many requests. Please wait a moment and try again.",
                _ => $"Sorry, I couldn't process that command. Error: {ex.Message}"
            };

            return new VoiceCommandResponseDto
            {
                Intent = CommandIntent.Unknown,
                ErrorMessage = errorMessage
            };
        }
    }

    /// <inheritdoc />
    public async Task<VoiceToolResultDto> ExecuteCommandAsync(
        VoiceCommandResponseDto response,
        CancellationToken cancellationToken = default)
    {
        // Tool execution happens automatically via UseFunctionInvocation()
        // This method is here for manual execution if needed
        return new VoiceToolResultDto
        {
            Success = true,
            Message = response.ConfirmationMessage
        };
    }

    /// <inheritdoc />
    public async Task<VoiceToolResultDto> ProcessCommandAsync(
        VoiceCommandRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var interpretation = await InterpretCommandAsync(request, cancellationToken);

        if (!string.IsNullOrEmpty(interpretation.ErrorMessage))
        {
            return new VoiceToolResultDto
            {
                Success = false,
                Message = interpretation.ErrorMessage
            };
        }

        return new VoiceToolResultDto
        {
            Success = true,
            Message = interpretation.ConfirmationMessage
        };
    }

    /// <inheritdoc />
    public void ClearConversationHistory()
    {
        _conversationHistory.Clear();
        _logger.LogDebug("Conversation history cleared");
    }

    private IChatClient? GetChatClientWithTools(bool forceAzure = false)
    {
        // Use Azure OpenAI which supports function calling
        var azureClient = GetOrCreateAzureOpenAiClient();
        if (azureClient != null)
        {
            _logger.LogDebug("Using Azure OpenAI for voice commands");
            return new ChatClientBuilder(azureClient)
                .UseFunctionInvocation()
                .Build();
        }

        _logger.LogWarning("No AI client available for voice commands. Configure AzureOpenAI:Endpoint and AzureOpenAI:ApiKey in settings.");
        return null;
    }

    private IChatClient? GetOrCreateAzureOpenAiClient()
    {
        if (_azureOpenAiClient != null)
        {
            return _azureOpenAiClient;
        }

        var endpoint = _configuration["AzureOpenAI:Endpoint"];
        var apiKey = _configuration["AzureOpenAI:ApiKey"];
        
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(apiKey))
        {
            return null;
        }

        try
        {
            var azureClient = new AzureOpenAIClient(
                new Uri(endpoint),
                new ApiKeyCredential(apiKey));
            _azureOpenAiClient = azureClient.GetChatClient(ModelId).AsIChatClient();
            return _azureOpenAiClient;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create Azure OpenAI client");
            return null;
        }
    }

    /// <summary>
    /// Normalizes speech-to-text transcript to fix common issues like mixed number formats
    /// and misrecognized coffee terminology.
    /// Uses Microsoft.Recognizers.Text library for robust number parsing, with pre-processing
    /// for iOS-specific quirks like "30 4" instead of "34".
    /// </summary>
    private string NormalizeTranscript(string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript))
            return transcript;

        var result = transcript;

        // COFFEE VOCABULARY NORMALIZATION: Fix commonly misrecognized coffee terms
        // Speech recognition often mishears domain-specific words - correct them here
        var coffeeVocabularyFixes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Grind variations
            {"grand", "grind"},
            {"grin", "grind"},
            {"grined", "grind"},
            {"grinding", "grind"},
            {"ground", "grind"},  // Context: "ground setting" -> "grind setting"
            
            // Dose/dose variations
            {"doze", "dose"},
            {"those", "dose"},  // Common mishearing
            {"doughs", "dose"},
            
            // Espresso variations
            {"expresso", "espresso"},
            {"express oh", "espresso"},
            {"s presso", "espresso"},
            
            // Yield/output variations
            {"yelled", "yield"},
            {"yeild", "yield"},
            
            // Shot variations
            {"short", "shot"},  // In context of coffee
            {"shut", "shot"},
            
            // Extraction variations
            {"extra action", "extraction"},
            {"extra shin", "extraction"},
            
            // Portafilter variations
            {"porta filter", "portafilter"},
            {"port a filter", "portafilter"},
            {"quarter filter", "portafilter"},
            
            // Tamper variations
            {"temper", "tamper"},
            {"tapper", "tamper"},
            
            // Puck variations
            {"pock", "puck"},
            {"pack", "puck"},
            
            // Crema variations
            {"cream a", "crema"},
            {"creamer", "crema"},
            
            // Bloom variations
            {"blue", "bloom"},  // In coffee context
            
            // Pre-infusion variations
            {"pre infusion", "preinfusion"},
            {"pre-infusion", "preinfusion"},
            
            // Rating/stars
            {"store", "star"},
            {"stores", "stars"},
            {"stare", "star"},
            {"stares", "stars"},
            
            // Common bean origins often misheard
            {"ethiopia", "Ethiopia"},
            {"ethiopian", "Ethiopian"},
            {"columbia", "Colombia"},
            {"columbian", "Colombian"},
            {"brazilian", "Brazilian"},
            {"brazil", "Brazil"},
            {"guatemalan", "Guatemalan"},
            {"guatemala", "Guatemala"},
            {"costa rican", "Costa Rican"},
            {"costa rica", "Costa Rica"},
            {"kenyan", "Kenyan"},
            {"kenya", "Kenya"},
            {"sumatran", "Sumatran"},
            {"sumatra", "Sumatra"},
            {"yirgacheffe", "Yirgacheffe"},
            {"your gosh if", "Yirgacheffe"},
            {"your gosh if a", "Yirgacheffe"},
            
            // Common roasters
            {"counter culture", "Counter Culture"},
            {"blue bottle", "Blue Bottle"},
            {"stumped town", "Stumptown"},
            {"stump town", "Stumptown"},
            {"intelligencia", "Intelligentsia"},
            {"intelligence ya", "Intelligentsia"},
        };

        // Apply vocabulary fixes (word boundary aware where possible)
        foreach (var (misheard, correct) in coffeeVocabularyFixes)
        {
            // Use word boundaries to avoid partial replacements
            result = Regex.Replace(result, $@"\b{Regex.Escape(misheard)}\b", correct, RegexOptions.IgnoreCase);
        }

        // PRE-PROCESSING: iOS speech recognition quirk - splits compound numbers like "34" into "30 4"
        // Pattern: tens digit (20,30,40...90) followed by space and single digit (1-9)
        // "30 4" -> "34", "20 8" -> "28", etc.
        result = Regex.Replace(result, @"\b([2-9])0\s+([1-9])\b",
            m => $"{m.Groups[1].Value}{m.Groups[2].Value}");

        // Also handle: "30 four" -> "34" (tens digit + space + word digit)
        var onesWords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"one", "1"}, {"two", "2"}, {"three", "3"}, {"four", "4"}, {"five", "5"},
            {"six", "6"}, {"seven", "7"}, {"eight", "8"}, {"nine", "9"}
        };
        foreach (var (word, digit) in onesWords)
        {
            result = Regex.Replace(result, $@"\b([2-9])0\s+{word}\b",
                m => $"{m.Groups[1].Value}{digit}", RegexOptions.IgnoreCase);
        }

        // Use Microsoft.Recognizers.Text to find all number expressions (handles "thirty four" -> 34)
        var recognizedNumbers = NumberRecognizer.RecognizeNumber(result, Culture.English);

        // Sort by position descending so we can replace from end to start without offset issues
        // Filter out invalid values like infinity (recognizer sometimes misparses)
        var sortedResults = recognizedNumbers
            .Where(r => r.Resolution.ContainsKey("value"))
            .Where(r =>
            {
                var val = r.Resolution["value"]?.ToString();
                // Skip infinity, NaN, or other invalid values
                if (string.IsNullOrEmpty(val) || val == "∞" || val == "Infinity" || val == "NaN")
                    return false;
                // Only accept values that parse as valid numbers (use en-US culture to handle Korean phone locale)
                return double.TryParse(val, NumberStyles.Any, VoiceCommandCulture.EnUS, out var d) && double.IsFinite(d);
            })
            .OrderByDescending(r => r.Start)
            .ToList();

        foreach (var recognized in sortedResults)
        {
            var value = recognized.Resolution["value"]?.ToString();
            if (!string.IsNullOrEmpty(value))
            {
                // Replace the original text with the numeric value
                result = result.Remove(recognized.Start, recognized.End - recognized.Start + 1)
                               .Insert(recognized.Start, value);
            }
        }

        // Clean up multiple spaces that may result from replacements
        result = Regex.Replace(result, @"\s+", " ").Trim();

        _logger.LogDebug("Normalized transcript: '{Original}' -> '{Normalized}'", transcript, result);

        return result;
    }

    private ChatOptions CreateChatOptions()
    {
        return new ChatOptions
        {
            Tools =
            [
                AIFunctionFactory.Create(GetAvailablePagesToolAsync),
                AIFunctionFactory.Create(NavigateToGuildAsync),
                // AIFunctionFactory.Create(NavigateToShotDetailToolAsync),
                // AIFunctionFactory.Create(NavigateToProfileDetailToolAsync)
            ]
        };
    }

    #region Tool Functions

    [Description("Gets available pages in the app that can be navigated to. Call this to discover navigation options before navigating.")]
    private Task<string> GetAvailablePagesToolAsync()
    {
        _logger.LogInformation("GetAvailablePages tool called");

        try
        {
            var destinations = _navigationRegistry.GetDestinations();
            if (!destinations.Any())
            {
                return Task.FromResult("No pages discovered. The app may still be initializing.");
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Available pages:");
            foreach (var dest in destinations)
            {
                sb.AppendLine($"- {dest.DisplayName} (route: {dest.Route}): {dest.Description}");
            }

            return Task.FromResult(sb.ToString());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting available pages");
            return Task.FromResult("Error discovering available pages.");
        }
    }

    [Description("Navigates to a specific page in the app. Use GetAvailablePages first if unsure what pages exist.")]
    private Task<string> NavigateToGuildAsync(
        [Description("Page name or alias to navigate to (e.g., 'activity', 'new shot', 'settings')")] string pageName)
    {
        _logger.LogInformation("NavigateTo guild called: {Page}", pageName);

        try
        {
            // Use the navigation registry to find the destination
            var destination = _navigationRegistry.FindDestination(pageName);
            if (destination == null)
            {
                // List available options
                var destinations = _navigationRegistry.GetDestinations();
                var availablePages = string.Join(", ", destinations.Select(d => d.DisplayName));
                return Task.FromResult($"Unknown page '{pageName}'. Available pages: {availablePages}. Use GetAvailablePages for more details.");
            }

            var route = destination.Route;

            // Navigate on the main thread
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                try
                {
                    await Microsoft.Maui.Controls.Shell.Current.GoToAsync(route);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error navigating to {Route}", route);
                }
            });

            _logger.LogInformation("Navigating via voice to: {Route} ({DisplayName})", route, destination.DisplayName);
            return Task.FromResult($"I've taken you to {destination.DisplayName}.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error navigating via voice");
            return Task.FromResult("Sorry, I couldn't navigate there. Please try again.");
        }
    }

    // [Description("Navigate to a specific shot's detail page by shot ID. Use this after finding a shot with FindShots or GetLastShot when the user says 'show me' a specific shot.")]
    // private Task<string> NavigateToShotDetailToolAsync(
    //     [Description("The shot ID (integer) to navigate to")] int shotId)
    // {
    //     _logger.LogInformation("NavigateToShotDetail tool called: {ShotId}", shotId);
    //
    //     try
    //     {
    //         // Navigate on main thread using the ShotLoggingPage with ShotId prop
    //         MainThread.BeginInvokeOnMainThread(async () =>
    //         {
    //             try
    //             {
    //                 await Microsoft.Maui.Controls.Shell.Current.GoToAsync<ShotLoggingPageProps>(
    //                     "shot-logging",
    //                     props => props.ShotId = shotId);
    //             }
    //             catch (Exception ex)
    //             {
    //                 _logger.LogError(ex, "Error navigating to shot detail {ShotId}", shotId);
    //             }
    //         });
    //
    //         _logger.LogInformation("Navigating via voice to shot detail: {ShotId}", shotId);
    //         return Task.FromResult($"I've opened the shot details.");
    //     }
    //     catch (Exception ex)
    //     {
    //         _logger.LogError(ex, "Error navigating to shot detail via voice");
    //         return Task.FromResult("Sorry, I couldn't open that shot. Please try again.");
    //     }
    // }
    //
    // [Description("Navigate to a specific profile's detail/edit page by profile ID. Use this after finding a profile with FindProfiles when the user says 'show me' a specific profile.")]
    // private Task<string> NavigateToProfileDetailToolAsync(
    //     [Description("The profile ID (integer) to navigate to")] int profileId)
    // {
    //     _logger.LogInformation("NavigateToProfileDetail tool called: {ProfileId}", profileId);
    //
    //     try
    //     {
    //         // Navigate on main thread using the ProfileFormPage with ProfileId prop
    //         MainThread.BeginInvokeOnMainThread(async () =>
    //         {
    //             try
    //             {
    //                 await Microsoft.Maui.Controls.Shell.Current.GoToAsync<ProfileFormPageProps>(
    //                     "profile-form",
    //                     props => props.ProfileId = profileId);
    //             }
    //             catch (Exception ex)
    //             {
    //                 _logger.LogError(ex, "Error navigating to profile detail {ProfileId}", profileId);
    //             }
    //         });
    //
    //         _logger.LogInformation("Navigating via voice to profile detail: {ProfileId}", profileId);
    //         return Task.FromResult($"I've opened the profile details.");
    //     }
    //     catch (Exception ex)
    //     {
    //         _logger.LogError(ex, "Error navigating to profile detail via voice");
    //         return Task.FromResult("Sorry, I couldn't open that profile. Please try again.");
    //     }
    // }

    #endregion
}
