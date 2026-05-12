using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace CourtWizard.Advisor;

public class AdvisorService
{
    private readonly HttpClient _httpClient;

    public AdvisorService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        var apiKey = configuration["OpenAI:ApiKey"];
        _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");
    }
    
    public async Task<AdvisorResponse> SendMessage(string prompt)
    {
        try
        {
            var requestBody = new
            {
                model = "gpt-4o-mini",
                messages = new[]
                {
                    //new { role = "system", content = "You are a helpful medieval advisor, providing guidance and assistance in a medieval setting." },
                    new { role = "user", content = prompt }
                }
            };

            var response = await _httpClient.PostAsJsonAsync(
                "https://api.openai.com/v1/chat/completions",
                requestBody);

            if (response.IsSuccessStatusCode) 
            { 
                var jsonResponse = await response.Content.ReadAsStringAsync(); 
                using var doc = JsonDocument.Parse(jsonResponse);
                return AdvisorResponse.Ok(doc.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString() ?? "No response from the API.");
            }

            return AdvisorResponse.Error($"Error: {response.StatusCode} - {await response.Content.ReadAsStringAsync()}");
        }
        catch (Exception exception)
        {
            return AdvisorResponse.Error($"Error: {exception.Message}");
        }
        
        // {
        //   "id" : "",
        //   "object" : "chat.completion",
        //   "created" : 1778436360,
        //   "model" : "gpt-4o-mini-2024-07-18",
        //   "choices" : [ {
        //     "index" : 0,
        //     "message" : {
        //       "role" : "assistant",
        //       "content" : "Ah, noble seeker of knowledge! While I am but a humble advisor within the bounds of our medieval realm, I shall endeavor to explain the concept of gravity in terms fitting the understanding of our age.\n\nIn our daily lives, we observe that objects tend to fall to the ground when dropped—be it a simple apple from a tree or a stone hurled from a tower. This phenomenon is what we might call 'gravity,' a force that draws objects toward the earth. Some might view it as the earth's natural inclination to hold onto its creations, ensuring that all things remain grounded.\n\nIn the texts of learned scholars, one might encounter the notion that everything has a weight, and thus, a pull—an influence that attracts. The moon, for instance, pulls upon the seas, causing the tides to rise and fall, much like how a noble summons his vassals to his aid.\n\nThough the precise nature of this force may be obscured by the veil of our era’s understanding, we may embrace it as a fundamental aspect of the natural order, one that governs the movements of celestial bodies and the stones beneath our feet alike.\n\nIf thou wishest to delve deeper into the workings of this force or seek clarity on matters of the heavens and the earth, I stand ready to assist thee in thy quest for knowledge!",
        //       "refusal" : null,
        //       "annotations" : [ ]
        //     },
        //     "logprobs" : null,
        //     "finish_reason" : "stop"
        //   } ],
        //   "usage" : {
        //     "prompt_tokens" : 29,
        //     "completion_tokens" : 265,
        //     "total_tokens" : 294,
        //     "prompt_tokens_details" : {
        //       "cached_tokens" : 0,
        //       "audio_tokens" : 0
        //     },
        //     "completion_tokens_details" : {
        //       "reasoning_tokens" : 0,
        //       "audio_tokens" : 0,
        //       "accepted_prediction_tokens" : 0,
        //       "rejected_prediction_tokens" : 0
        //     }
        //   },
        //   "service_tier" : "default",
        //   "system_fingerprint" : "fp_09d726607f"
        // }
    }
}