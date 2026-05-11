# Google AI Service Setup Guide

This guide walks through configuring Google AI Studio / Gemini API for the Quest feature in the CourtWizard application.

The Quest feature uses Google's Generative Language API to stream generated quest text from a configured Gemini model.

## Prerequisites

- A valid Google account
- A web browser with internet access
- Access to [Google AI Studio](https://aistudio.google.com)
- A Gemini API key
- Optional: Google Cloud billing if you exceed free-tier limits or need higher quotas

## Step 1: Open Google AI Studio

1. Navigate to [Google AI Studio](https://aistudio.google.com)
2. Sign in with your Google account
3. Accept the required terms if prompted
4. Open the API key section from the left navigation or account menu

You can also go directly to:

```text
https://aistudio.google.com/app/apikey
```

## Step 2: Create a Gemini API Key

1. In Google AI Studio, open **Get API key**
2. Click **Create API key**
3. Choose an existing Google Cloud project or create a new one
4. Copy the generated API key immediately
5. Store it securely

Important:

- Do not commit API keys to Git
- Do not paste API keys into public chats, issue trackers, or documentation
- Use separate keys for development and production when possible

## Step 3: Choose a Model

For lower-cost text generation, prefer the Flash or Flash-Lite models.

Recommended starting options:

| Model | Best For |
|---|---|
| `gemini-2.5-flash-lite` | Lowest-cost general text generation |
| `gemini-2.0-flash-lite` | Fast, low-cost fallback |
| `gemini-2.0-flash` | Better quality while still affordable |
| `gemini-2.5-flash` | Higher-quality responses with more reasoning |

For the Quest feature, a good default is:

```text
gemini-2.5-flash-lite
``` 

If that model is experiencing high demand, try:
```text
gemini-2.0-flash-lite
```

or:
```text 
gemini-2.0-flash
``` 

## Step 4: Configure the Application

The Quest feature reads Google configuration values from application configuration.

Create or edit `appsettings.Development.json` in the project root:

```json
{
  "Google": {
    "ApiKey": "your-google-api-key-here",
    "Model": "gemini-2.5-flash-lite"
  }
}
```

Never commit the real API key.

## Step 5: Ensure Development Settings Are Ignored

Make sure sensitive local configuration files are excluded from version control.

Add these to `.gitignore` if they are not already present:

```gitignore
appsettings.Development.json .env .env.local *.key
```

## Step 6: Configuration for MAUI Platforms

This project uses platform bundle configuration loading.

For Android development, configuration files may need to be available under:

```text
Platforms/Android/Assets/appsettings.json
Platforms/Android/Assets/appsettings.Development.json
``` 

For iOS and Mac Catalyst, configuration files may be bundled from the project root.

Recommended development setup:

```
text
appsettings.json
appsettings.Development.json
Platforms/Android/Assets/appsettings.json
Platforms/Android/Assets/appsettings.Development.json
```

Only store non-sensitive defaults in committed `appsettings.json`.

Store real development API keys in `appsettings.Development.json`, and ensure that file is ignored by Git.

## Step 7: Example Non-Secret Configuration

A safe committed `appsettings.json` can contain the model name but no real API key:

```json
{
  "Google": {
    "ApiKey": "",
    "Model": "gemini-2.5-flash-lite"
  }
}
``` 

Then use `appsettings.Development.json` locally:

```json
{
  "Google": {
    "ApiKey": "YOUR_LOCAL_GOOGLE_API_KEY",
    "Model": "gemini-2.5-flash-lite"
  }
}
```

## Step 8: How the Quest Service Uses the Configuration

The Quest service expects these configuration keys:

| Key | Description |
|---|---|
| `Google:ApiKey` | Gemini API key from Google AI Studio |
| `Google:Model` | Gemini model name used for text generation |

The service sends requests to Google's Generative Language API using the configured model:

```text
https://generativelanguage.googleapis.com/v1beta/models/{model}:streamGenerateContent
``` 

Streaming is enabled using:
```text
alt=sse
```

This allows the UI to display the generated quest response incrementally as chunks arrive.

## Step 9: Monitor Usage and Cost

Google AI Studio / Gemini API may provide free-tier usage, but quotas and pricing can change.

To avoid unexpected costs:

1. Review pricing before using the API heavily
2. Monitor API usage in Google AI Studio or Google Cloud Console
3. Set budget alerts in Google Cloud if billing is enabled
4. Use lower-cost models such as Flash-Lite for demos and development
5. Keep `maxOutputTokens` reasonable
6. Avoid sending large prompts or unnecessary conversation history

Suggested Quest generation output limit:

```text
 150-700 tokens
``` 

For short demo quests, a smaller value is often enough:

```text
200-300 tokens
```

## Handling Common Errors

### 429: Too Many Requests

This means the app is being rate-limited or quota-limited.

Possible causes:

- Too many requests in a short time
- Free-tier quota exceeded
- Too many parallel requests
- Repeated retries without delay

Recommended fixes:

- Add exponential backoff
- Reduce request frequency
- Limit concurrent requests
- Check quotas in Google Cloud Console
- Try again later

### 503: Service Unavailable

This can mean the selected model is temporarily overloaded.

Example response:

```json
{
  "error": {
    "code": 503,
    "message": "This model is currently experiencing high demand. Spikes in demand are usually temporary. Please try again later.",
    "status": "UNAVAILABLE"
  }
}
``` 

Recommended fixes:

- Retry with exponential backoff
- Try again later
- Use a fallback model such as `gemini-2.0-flash-lite`
- Avoid retrying aggressively

### API Key Not Working

Check that:

- The API key was copied correctly
- The key has not been deleted or regenerated
- The correct Google Cloud project is selected
- Gemini API access is enabled for the project
- The application is loading the expected configuration file

### Model Not Found

Check that:

- The model name is spelled correctly
- The selected model is available in your region/account
- You are using the correct API endpoint/version
- The model supports text generation

## Recommended Fallback Model Order

For low-cost quest generation, consider this fallback order:
```text 
gemini-2.5-flash-lite 
gemini-2.0-flash-lite 
gemini-2.0-flash 
gemini-2.5-flash
```

Start with the cheapest model and only move to more capable models when needed.

## Security Best Practices

✓ Never commit real API keys  
✓ Store development keys in ignored configuration files  
✓ Use separate keys for development and production  
✓ Rotate API keys regularly  
✓ Delete unused API keys  
✓ Monitor usage for unexpected spikes  
✓ Set Google Cloud budget alerts if billing is enabled  
✓ Keep output token limits reasonable  
✓ Avoid logging prompts that may contain sensitive user data  
✓ Avoid logging API keys, request URLs with keys, or full authorization headers

## Support and Resources

- [Google AI Studio](https://aistudio.google.com)
- [Google AI Studio API Keys](https://aistudio.google.com/app/apikey)
- [Gemini API Documentation](https://ai.google.dev/gemini-api/docs)
- [Gemini API Models](https://ai.google.dev/gemini-api/docs/models)
- [Gemini API Pricing](https://ai.google.dev/gemini-api/docs/pricing)
- [Google Cloud Console](https://console.cloud.google.com)
