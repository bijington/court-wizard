using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace CourtWizard.Quest;

public sealed class QuestGeneratorService
{
    private readonly HttpClient _http;
    private readonly IConfiguration _configuration;

    public QuestGeneratorService(HttpClient client, IConfiguration config)
    {
        _http = client;
        _configuration = config;
    }

    public async IAsyncEnumerable<string> StreamAsync(AiRequest request,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var apiKey = _configuration["Google:ApiKey"];
        var model = _configuration["Google:Model"];
        
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            // await foreach (var c in DemoFallback.StreamWordsAsync(DemoFallback.Response(Provider, request.Prompt), ct))
            //     yield return c;
            // yield break;
        }

        var url =
            $"https://generativelanguage.googleapis.com/v1beta/models/{model}:streamGenerateContent?alt=sse&key={apiKey}";
        using var msg = new HttpRequestMessage(HttpMethod.Post, url);
        msg.Content = JsonContent.Create(new
        {
            systemInstruction = new { parts = new[] { new { text = request.SystemPrompt ?? "You are helpful." } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = request.Prompt } } } },
            generationConfig = new { temperature = request.Temperature, maxOutputTokens = request.MaxTokens }
        });
        using var res = await _http.SendAsync(msg, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!res.IsSuccessStatusCode)
        {
            // if (!_config.UseDemoFallbacks) res.EnsureSuccessStatusCode();
            // await foreach (var c in DemoFallback.StreamWordsAsync(DemoFallback.Response(Provider, request.Prompt), ct))
            //     yield return c;
            yield break;
        }

        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        await foreach (var data in ReadDataLinesAsync(stream, ct))
        {
            using var doc = JsonDocument.Parse(data);
            var root = doc.RootElement;
            if (root.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0 &&
                candidates[0].TryGetProperty("content", out var content) &&
                content.TryGetProperty("parts", out var parts))
            {
                foreach (var part in parts.EnumerateArray())
                {
                    if (part.TryGetProperty("text", out var text))
                    {
                        yield return text.GetString() ?? string.Empty;
                    }
                }
            }
        }
    }
    
    // {
    //   "candidates" : [ {
    //     "content" : {
    //       "parts" : [ {
    //         "text" : "H"
    //       } ],
    //       "role" : "model"
    //     },
    //     "index" : 0
    //   } ],
    //   "usageMetadata" : {
    //     "promptTokenCount" : 83,
    //     "candidatesTokenCount" : 1,
    //     "totalTokenCount" : 84,
    //     "promptTokensDetails" : [ {
    //       "modality" : "TEXT",
    //       "tokenCount" : 83
    //     } ],
    //     "serviceTier" : "standard"
    //   },
    //   "modelVersion" : "gemini-2.5-flash-lite",
    //   "responseId" : "Oc4Aas_kFcP-xN8P3a-vyQY"
    // }
    
    // {
    //   "candidates" : [ {
    //     "content" : {
    //       "parts" : [ {
    //         "text" : "ark, adventurer! Draw near, for the whispers of the wind carry tales of a most"
    //       } ],
    //       "role" : "model"
    //     },
    //     "index" : 0
    //   } ],
    //   "usageMetadata" : {
    //     "promptTokenCount" : 83,
    //     "candidatesTokenCount" : 19,
    //     "totalTokenCount" : 102,
    //     "promptTokensDetails" : [ {
    //       "modality" : "TEXT",
    //       "tokenCount" : 83
    //     } ],
    //     "serviceTier" : "standard"
    //   },
    //   "modelVersion" : "gemini-2.5-flash-lite",
    //   "responseId" : "Oc4Aas_kFcP-xN8P3a-vyQY"
    // }
    
    // {
    //   "candidates" : [ {
    //     "content" : {
    //       "parts" : [ {
    //         "text" : " peculiar and perilous undertaking, one that will test the mettle of even the most seasoned of heroes. I am Elara Meadowlight, the village elder of Oakhaven, and our humble community is in dire straits, threatened by a darkness"
    //       } ],
    //       "role" : "model"
    //     },
    //     "index" : 0
    //   } ],
    //   "usageMetadata" : {
    //     "promptTokenCount" : 83,
    //     "candidatesTokenCount" : 69,
    //     "totalTokenCount" : 152,
    //     "promptTokensDetails" : [ {
    //       "modality" : "TEXT",
    //       "tokenCount" : 83
    //     } ],
    //     "serviceTier" : "standard"
    //   },
    //   "modelVersion" : "gemini-2.5-flash-lite",
    //   "responseId" : "Oc4Aas_kFcP-xN8P3a-vyQY"
    // }
    
    private static async IAsyncEnumerable<string> ReadDataLinesAsync(Stream stream, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var reader = new StreamReader(stream);
        while (!reader.EndOfStream && !ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct);
            if (!string.IsNullOrWhiteSpace(line) && line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                yield return line[5..].Trim();
            }
        }
    }
}

public sealed record AiRequest(string Prompt, float Temperature = 0.7f, int MaxTokens = 700, string? SystemPrompt = null);