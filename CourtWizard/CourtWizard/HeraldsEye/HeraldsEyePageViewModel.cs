using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CourtWizard.HeraldsEye;

public partial class HeraldsEyePageViewModel : ObservableObject
{
    private readonly HeraldsEyeService _heraldsEyeService;
    private FileResult? _photo;
    private Stream? _capturedImageStream;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ClassifyCommand))]
    private ImageSource? _capturedImageSource;

    public ObservableCollection<Prediction> Predictions { get; } = [];

    public HeraldsEyePageViewModel(HeraldsEyeService service)
    {
        _heraldsEyeService = service;
    }

    [RelayCommand]
    private async Task OnCapture()
    {
        // Check if capture is supported
        if (!MediaPicker.Default.IsCaptureSupported)
        {
            DisplayError("Camera is not available on this device.");
        }

        try
        {
            var photo = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions
            {
                Title = "Take a photo of the room",
                MaximumWidth = 1024,
                MaximumHeight = 1024,
                CompressionQuality = 70
            });

            await LoadImageAsync(photo);
        }
        catch (Exception ex)
        {
            DisplayError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task OnChoose()
    {
        try
        {
            _photo = null;

            await using var original = await FileSystem.OpenAppPackageFileAsync("bailey.jpg");
            using var ms = new MemoryStream();

            await original.CopyToAsync(ms);
            var imageData = ms.ToArray();

            _capturedImageStream = new MemoryStream(imageData);
            CapturedImageSource = ImageSource.FromStream(() => new MemoryStream(imageData));
        }
        catch (Exception ex)
        {
            DisplayError(ex.Message);
        }
    }

    private async Task LoadImageAsync(FileResult? photo)
    {
        try
        {
            _photo = photo;

            if (_photo is not null)
            {
                byte[] imageData;
                await using (var original = await _photo.OpenReadAsync())
                using (var ms = new MemoryStream())
                {
                    await original.CopyToAsync(ms);
                    imageData = ms.ToArray();
                }

                _capturedImageStream = new MemoryStream(imageData);
                CapturedImageSource = ImageSource.FromStream(() => new MemoryStream(imageData));
            }
        }
        catch (Exception ex)
        {
            DisplayError(ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(CanClassify))]
    private async Task OnClassify()
    {
        try
        {
            if (_capturedImageStream is null)
            {
                return;
            }

            var result = await _heraldsEyeService.ClassifyAsync(_capturedImageStream);

            Predictions.Clear();
            foreach (var prediction in result)
            {
                Predictions.Add(prediction);
            }
        }
        catch (Exception ex)
        {
            DisplayError(ex.Message);
        }
    }

    private bool CanClassify() => CapturedImageSource is not null;

    private void DisplayError(string error)
    {
        Predictions.Clear(); 
        Predictions.Add(new Prediction(error, 0));
    }
}