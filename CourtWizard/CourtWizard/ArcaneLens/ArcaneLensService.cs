using System.ClientModel;
using Azure.AI.OpenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CourtWizard.ArcaneLens;

/// <summary>
/// Service for analyzing images using Azure OpenAI vision capabilities.
/// </summary>
public class ArcaneLensService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<ArcaneLensService> _logger;
    private IChatClient? _arcaneLensClient;

    private const int TimeoutSeconds = 30;

    private const string SystemPrompt = """
        Please pay particular attention to the user prompt and provide accurate responses.
        
        Rules:
        - Be friendly and helpful in your response
        - If you cannot clearly see the subject or the image is unclear, say so
        - Keep responses concise (1-2 sentences)
        - Finish the response with a count of the number of people in the image
        """;

    public ArcaneLensService(IConfiguration configuration, ILogger<ArcaneLensService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public Task<bool> IsAvailableAsync()
    {
        var endpoint = _configuration["AzureOpenAI:Endpoint"];
        var apiKey = _configuration["AzureOpenAI:ApiKey"];
        var deploymentName = _configuration["AzureOpenAI:DeploymentName"];
        var isAvailable = !string.IsNullOrWhiteSpace(endpoint) && !string.IsNullOrWhiteSpace(apiKey) && !string.IsNullOrWhiteSpace(deploymentName);
        return Task.FromResult(isAvailable);
    }

    public async Task<ArcaneLensAnalysisResult> AnalyzeImageAsync(
        Stream imageStream,
        string userQuestion,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var client = GetOrCreateArcaneLensClient();
            if (client == null)
            {
                return ArcaneLensAnalysisResult.Error("ArcaneLens service is not configured.");
            }

            // Read image to bytes and convert to base64
            using var memoryStream = new MemoryStream();
            await imageStream.CopyToAsync(memoryStream, cancellationToken);
            var imageBytes = memoryStream.ToArray();

            _logger.LogDebug("Analyzing image ({Size} bytes) with question: {Question}", 
                imageBytes.Length, userQuestion);

            // Build the multimodal message with image
            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, SystemPrompt),
                new(ChatRole.User, [
                    new TextContent(userQuestion),
                    new DataContent(imageBytes, "image/jpeg")
                ])
            };

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));

            var response = await client.GetResponseAsync(messages, cancellationToken: cts.Token);
            var responseText = response.Text ?? "I couldn't analyze the image.";

            _logger.LogInformation("ArcaneLens analysis complete: {Response}", responseText);

            return ArcaneLensAnalysisResult.Ok(responseText);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("ArcaneLens analysis timed out");
            return ArcaneLensAnalysisResult.Error("Analysis timed out. Please try again.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error analyzing image");
            return ArcaneLensAnalysisResult.Error($"Failed to analyze image: {ex.Message}");
        }
    }

    /// <summary>
    /// Gets or creates the Azure OpenAI vision client.
    /// </summary>
    private IChatClient? GetOrCreateArcaneLensClient()
    {
        if (_arcaneLensClient != null)
        {
            return _arcaneLensClient;
        }

        var endpoint = _configuration["AzureOpenAI:Endpoint"];
        var apiKey = _configuration["AzureOpenAI:ApiKey"];
        var deploymentName = _configuration["AzureOpenAI:DeploymentName"];

        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(deploymentName))
        {
            return null;
        }

        try
        {
            var azureClient = new AzureOpenAIClient(
                new Uri(endpoint),
                new ApiKeyCredential(apiKey));
            _arcaneLensClient = azureClient.GetChatClient(deploymentName).AsIChatClient();
            return _arcaneLensClient;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create Azure OpenAI vision client");
            return null;
        }
    }
}
