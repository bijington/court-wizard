using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CourtWizard.Speech;
using Microsoft.Extensions.Logging;

namespace CourtWizard.Advisor;

public partial class AdvisorPageViewModel : ObservableObject
{
    private readonly AdvisorService _advisorService;
    private readonly IOverlayService _overlayService;
    private readonly ISpeechRecognitionService _speechRecognitionService;
    private readonly IVoiceCommandService _voiceCommandService;
    
    // Silence detection timer - fires when user stops speaking
    private System.Timers.Timer? _silenceTimer;
    private const double SilenceTimeoutMs = 1500; // 1.5 seconds of silence triggers processing
    private readonly object _silenceLock = new();

    private readonly ILogger<AdvisorPageViewModel> _logger;

    private string _currentTranscript = string.Empty;

    // Cancellation token for voice commands
    private CancellationTokenSource? _voiceCts;

    [ObservableProperty]
    private string _userPrompt = string.Empty;
    
    public ObservableCollection<AdvisorEntry> AdvisorEntries { get; } = [];

    public AdvisorPageViewModel(
        AdvisorService advisorService,
        IOverlayService overlayService,
        ISpeechRecognitionService speechRecognitionService,
        IVoiceCommandService voiceCommandService,
        ILogger<AdvisorPageViewModel> logger)
    {
        _advisorService = advisorService;
        _overlayService = overlayService;
        _speechRecognitionService = speechRecognitionService;
        _voiceCommandService = voiceCommandService;
        _logger = logger;
    }

    [RelayCommand]
    private async Task OnSummon()
    {
        try
        {
            // Check permissions
            var permissionStatus = await _speechRecognitionService.RequestPermissionsAsync();
            if (!permissionStatus)
            {
                // _logger.LogWarning("Speech recognition permission denied");
                AdvisorEntries.Add(new AdvisorEntry { Message = "Microphone permission is required. Please enable it in Settings.", IsUserSent = false });
                return;
            }

            _overlayService.Show();
            
            _voiceCts = new CancellationTokenSource();

            // SetState(s =>
            // {
            //     s.IsRecording = true;
            //     s.VoiceTranscript = "";
            //     s.VoiceState = SpeechRecognitionState.Listening;
            //     s.VoiceCommandCommitted = false;
            // });

            // Update overlay content
            _overlayService.UpdateContent(new OverlayContent(
                StateText: "Listening...",
                Transcript: "",
                IsListening: true,
                IsProcessing: false
            ));

            // Subscribe to partial results
            _speechRecognitionService.PartialResultReceived += OnPartialResultReceived;

            // Start listening in background - don't await completion
            _ = ListenForSpeechAsync();
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            AdvisorEntries.Add(new AdvisorEntry { Message = e.Message, IsUserSent = false });
        }
        
    }
    
    /// <summary>
    /// Handles partial speech recognition results for live transcript display.
    /// On iOS, partial results come as individual words that need to be accumulated.
    /// Resets the silence timer on each partial result.
    /// </summary>
    private void OnPartialResultReceived(object? sender, string partialText)
    {
        _logger.LogInformation("PARTIAL: Received '{PartialText}', current transcript: '{Current}'",
            partialText, _currentTranscript);

        // Reset silence timer - user is still speaking
        ResetSilenceTimer();

        MainThread.BeginInvokeOnMainThread(() =>
        {
            string newTranscript = "";
            // SetState(s =>
            // {
                // Clear last AI response when user starts speaking again
                //s.LastAIResponse = "";
                
                // iOS sends individual words, so append with space
                if (!string.IsNullOrEmpty(_currentTranscript) && !string.IsNullOrEmpty(partialText))
                {
                    _currentTranscript += " " + partialText;
                }
                else
                {
                    _currentTranscript = partialText;
                }
                newTranscript = _currentTranscript;
                _logger.LogInformation("PARTIAL: Accumulated transcript: '{Transcript}'", _currentTranscript);
            // });

            // Update overlay with current transcript (AI response now cleared)
            _overlayService.UpdateContent(new OverlayContent(
                StateText: "Listening...",
                Transcript: newTranscript,
                IsListening: true,
                IsProcessing: false
            ));
        });
    }
    
    /// <summary>
    /// Resets the silence detection timer. Called when partial results arrive.
    /// </summary>
    private void ResetSilenceTimer()
    {
        lock (_silenceLock)
        {
            if (_silenceTimer == null)
            {
                _silenceTimer = new System.Timers.Timer(SilenceTimeoutMs);
                _silenceTimer.AutoReset = false;
                _silenceTimer.Elapsed += OnSilenceDetected;
                _logger.LogInformation("SILENCE: Created new timer with {Timeout}ms timeout", SilenceTimeoutMs);
            }

            _silenceTimer.Stop();
            _silenceTimer.Start();
            _logger.LogInformation("SILENCE: Timer reset/started - waiting for {Timeout}ms of silence", SilenceTimeoutMs);
        }
    }

    /// <summary>
    /// Stops and disposes the silence detection timer.
    /// </summary>
    private void StopSilenceTimer()
    {
        lock (_silenceLock)
        {
            if (_silenceTimer != null)
            {
                _silenceTimer.Stop();
                _silenceTimer.Elapsed -= OnSilenceDetected;
                _silenceTimer.Dispose();
                _silenceTimer = null;
                _logger.LogInformation("SILENCE: Timer stopped and disposed");
            }
            else
            {
                _logger.LogDebug("SILENCE: StopSilenceTimer called but timer was null");
            }
        }
    }

    /// <summary>
    /// Called when silence is detected (no partial results for SilenceTimeoutMs).
    /// Stops recognition to trigger the final result (higher quality than partials).
    /// The ListenForSpeechAsync loop will handle processing and restarting.
    /// </summary>
    private void OnSilenceDetected(object? sender, System.Timers.ElapsedEventArgs e)
    {
        _logger.LogInformation("SILENCE: >>> Timer elapsed! Silence detected after {Timeout}ms <<<", SilenceTimeoutMs);
        // _logger.LogInformation("SILENCE: Current state - IsRecording={IsRecording}, VoiceTranscript='{Transcript}'",
        //     State.IsRecording, State.VoiceTranscript ?? "(null)");

        // if (!State.IsRecording)
        // {
        //     _logger.LogWarning("SILENCE: Not recording anymore, skipping");
        //     return;
        // }

        if (string.IsNullOrWhiteSpace(_currentTranscript))
        {
            _logger.LogWarning("SILENCE: No transcript accumulated, skipping stop");
            return;
        }

        // Stop listening to trigger final recognition result
        // This will cause RecognitionResultCompleted to fire with higher-quality text
        // The ListenForSpeechAsync loop will process it and restart
        _logger.LogInformation("SILENCE: Stopping recognition to get final result...");
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            await _speechRecognitionService.StopListeningAsync();
            _logger.LogInformation("SILENCE: StopListeningAsync completed, waiting for recognition loop to process");
        });
    }
    
    /// <summary>
    /// Processes a transcript and adds messages to chat history.
    /// Does not stop recording - allows continuous conversation.
    /// </summary>
    private async Task ProcessTranscriptAsync(string transcript)
    {
        //_logger.LogInformation("ProcessTranscriptAsync START: '{Transcript}'", transcript);

        // Add user message to chat
        AdvisorEntries.Add(new AdvisorEntry { Message = transcript, IsUserSent = true });
        // AddChatMessage(transcript, isUser: true);
        // _logger.LogDebug("Added user message to chat");

        // Show processing state (but don't stop listening)
        // SetState(s => s.VoiceState = SpeechRecognitionState.Processing);

        // Update overlay to show processing
        _overlayService.UpdateContent(new OverlayContent(
            StateText: "Processing...",
            Transcript: transcript,
            IsListening: false,
            IsProcessing: true
        ));

        try
        {
            // _logger.LogInformation("Calling VoiceCommandService.ProcessCommandAsync");
            // Process the voice command
            var commandResult = await _voiceCommandService.ProcessCommandAsync(
                new VoiceCommandRequestDto(transcript, 1.0),
                CancellationToken.None);

            // _logger.LogInformation("VoiceCommandService returned: Success={Success}, Message='{Message}'",
            //     commandResult.Success, commandResult.Message);

            // Add AI response to chat
            AdvisorEntries.Add(new AdvisorEntry { Message = commandResult.Message, IsUserSent = false });

            // Store the last AI response for display persistence
            // SetState(s => s.LastAIResponse = commandResult.Message);

            // Show AI response in overlay - keep visible until user speaks again
            _overlayService.UpdateContent(new OverlayContent(
                StateText: commandResult.Success ? "Done" : "Error",
                Transcript: transcript,
                IsListening: false,
                IsProcessing: false,
                AIResponse: commandResult.Message
            ));

            // Return to listening state if still recording (keep AI response visible)
            // SetState(s =>
            // {
            //     s.VoiceTranscript = "";
            //     s.VoiceState = s.IsRecording ? SpeechRecognitionState.Listening : SpeechRecognitionState.Idle;
            // });

            // // Resume speech if it was paused (e.g., during camera capture)
            // if (_speechPaused)
            // {
            //     _logger.LogDebug("Clearing speech pause flag after command processing");
            //     _speechPaused = false;
            // }

            // Update overlay back to listening but KEEP the AI response visible
            // if (State.IsRecording)
            // {
            //     _overlayService.UpdateContent(new OverlayContent(
            //         StateText: "Listening...",
            //         Transcript: "",
            //         IsListening: true,
            //         IsProcessing: false,
            //         AIResponse: commandResult.Message  // Keep last response visible
            //     ));
            // }
            // _logger.LogInformation("ProcessTranscriptAsync END: Success");
        }
        catch (Exception ex)
        {
            // _logger.LogError(ex, "Error processing voice command");
            var errorMessage = "Sorry, something went wrong. Please try again.";
            AdvisorEntries.Add(new AdvisorEntry { Message = errorMessage, IsUserSent = false });
            
            // Show error in overlay
            _overlayService.UpdateContent(new OverlayContent(
                StateText: "Error",
                Transcript: transcript,
                IsListening: false,
                IsProcessing: false,
                ErrorMessage: "Something went wrong",
                AIResponse: errorMessage
            ));
            
            // SetState(s => s.VoiceState = s.IsRecording ? SpeechRecognitionState.Listening : SpeechRecognitionState.Idle);
            //
            // // Resume speech if it was paused (e.g., during camera capture)
            // if (_speechPaused)
            // {
            //     _logger.LogDebug("Clearing speech pause flag after error");
            //     _speechPaused = false;
            // }

            // Return to listening but keep error visible
            // if (State.IsRecording)
            // {
            //     _overlayService.UpdateContent(new OverlayContent(
            //         StateText: "Listening...",
            //         Transcript: "",
            //         IsListening: true,
            //         IsProcessing: false,
            //         AIResponse: errorMessage
            //     ));
            // }
        }
    }
    
    /// <summary>
    /// Background task that listens for speech in continuous mode.
    /// Processes utterances as they complete and restarts listening automatically.
    /// </summary>
    private async Task ListenForSpeechAsync()
    {
        // _logger.LogInformation("ListenForSpeechAsync started");
        try
        {
            while (!(_voiceCts?.Token.IsCancellationRequested ?? true))
            {
                // // Check if speech is paused (e.g., during camera capture)
                // if (_speechPaused)
                // {
                //     _logger.LogDebug("Speech is paused, waiting...");
                //     await Task.Delay(200, _voiceCts?.Token ?? CancellationToken.None);
                //     continue;
                // }

                // _logger.LogDebug("Starting speech recognition cycle, IsRecording={IsRecording}, IsCancelled={IsCancelled}",
                //     State.IsRecording, _voiceCts?.Token.IsCancellationRequested ?? true);

                var result = await _speechRecognitionService.StartListeningAsync(_voiceCts?.Token ?? CancellationToken.None);

                _logger.LogInformation("Speech recognition returned: Success={Success}, Transcript='{Transcript}', Error={Error}",
                    result.Success, result.Transcript ?? "(null)", result.ErrorMessage ?? "(none)");

                // Check if cancelled or paused
                if (_voiceCts?.Token.IsCancellationRequested ?? true)
                {
                    _logger.LogInformation("Voice recording cancelled during listening, breaking loop");
                    break;
                }

                // // If paused during listening, skip processing
                // if (_speechPaused)
                // {
                //     _logger.LogDebug("Speech paused during recognition, skipping result");
                //     continue;
                // }

                // If we got a result with text, process it
                if (result.Success && !string.IsNullOrWhiteSpace(result.Transcript))
                {
                    // _logger.LogInformation("Got successful utterance, will process: '{Text}'", result.Transcript);

                    // Use the final transcript from recognition, not the partial
                    var transcript = result.Transcript;

                    // Clear the live transcript and process
                    // SetState(s => s.VoiceTranscript = "");

                    // Process in background so we can restart listening quickly
                    _ = ProcessTranscriptAsync(transcript);
                }
                else if (!string.IsNullOrWhiteSpace(_currentTranscript))
                {
                    // Recognition ended but we have partial text - process it
                    _logger.LogInformation("Recognition ended with partial text, will process: '{Text}'", _currentTranscript);
                    var transcript = _currentTranscript;
                    _currentTranscript = string.Empty;
                    // SetState(s => s.VoiceTranscript = "");
                    _ = ProcessTranscriptAsync(transcript);
                }
                else
                {
                    _logger.LogDebug("Recognition ended with no usable text, restarting cycle");
                }

                // // Small delay before restarting to avoid tight loop
                // if (State.IsRecording && !(_voiceCts?.Token.IsCancellationRequested ?? true))
                // {
                //     _logger.LogDebug("Delaying 100ms before next cycle");
                //     await Task.Delay(100, _voiceCts?.Token ?? CancellationToken.None);
                // }
            }
            // _logger.LogInformation("ListenForSpeechAsync loop ended, IsRecording={IsRecording}", State.IsRecording);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("ListenForSpeechAsync cancelled via OperationCanceledException");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during speech listening");
        }
        finally
        {
            _logger.LogInformation("ListenForSpeechAsync finally block, cleaning up");
            StopSilenceTimer();
            _speechRecognitionService.PartialResultReceived -= OnPartialResultReceived;
            // SetState(s =>
            // {
            //     s.IsRecording = false;
            //     s.VoiceState = SpeechRecognitionState.Idle;
            // });
        }
    }
    
    [RelayCommand]
    private async Task OnSend()
    {
        var userPrompt = UserPrompt;
        AdvisorEntries.Add(new AdvisorEntry { Message = userPrompt, IsUserSent = true });
        UserPrompt = string.Empty;
        
        var responseEntry = new AdvisorEntry { Message = "...", IsUserSent = false };
        AdvisorEntries.Add(responseEntry);
        
        var response = await _advisorService.SendMessage(userPrompt);

        responseEntry.Message = response.Text;
    }
}