using System.Diagnostics.CodeAnalysis;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace CourtWizard.HeraldsEye;

public record Prediction(string Label, float Confidence);

public class HeraldsEyeService
{
    private InferenceSession? _session;
    private string[]? _labels;

    [MemberNotNull(nameof(_session), nameof(_labels))]
    private async Task InitialiseAsync()
    {
        if (_session is not null && _labels is not null)
        {
            return;
        }

        // FileSystem.OpenAppPackageFileAsync works across platforms for packaged assets
        await using var stream = await FileSystem.OpenAppPackageFileAsync("model.onnx");
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);

        // load labels from a raw asset file (Resources/Raw/labels.txt)
        string[] labels;
        await using (var labelsStream = await FileSystem.OpenAppPackageFileAsync("labels.txt"))
        using (var reader = new StreamReader(labelsStream))
        {
            var content = await reader.ReadToEndAsync();
            labels = content
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        }

        _session = new InferenceSession(ms.ToArray());
        _labels = labels;
    }

    public async Task<IReadOnlyList<Prediction>> ClassifyAsync(
        Stream imageStream,
        int topK = 3)
    {
        try
        {
            await InitialiseAsync();

            return await Task.Run(IReadOnlyList<Prediction> () =>
            {
                // 1. Load image with SkiaSharp
                using var original = SKBitmap.Decode(imageStream);

                // 2. Resize to model input size
                using var resized = original.Resize(
                    new SKImageInfo(224, 224),
                    SKSamplingOptions.Default);

                if (resized is null)
                {
                    throw new InvalidOperationException("Image resize failed.");
                }

                // 3. Convert to float tensor
                var inputTensor = new DenseTensor<float>([1, 3, 224, 224]);

                for (var y = 0; y < 224; y++)
                {
                    for (var x = 0; x < 224; x++)
                    {
                        var color = resized.GetPixel(x, y);

                        // Normalize 0-1
                        var r = color.Red / 255f;
                        var g = color.Green / 255f;
                        var b = color.Blue / 255f;

                        // ImageNet normalization
                        r = (r - 0.485f) / 0.229f;
                        g = (g - 0.456f) / 0.224f;
                        b = (b - 0.406f) / 0.225f;

                        // CHW layout
                        inputTensor[0, 0, y, x] = r;
                        inputTensor[0, 1, y, x] = g;
                        inputTensor[0, 2, y, x] = b;
                    }
                }

                // 4. Create ONNX input
                var inputName = _session.InputMetadata.Keys.First();
                var inputs = new List<NamedOnnxValue>
                {
                    NamedOnnxValue.CreateFromTensor(inputName, inputTensor)
                };

                // 5. Run inference
                using var results = _session.Run(inputs);
                var output = results[0].AsEnumerable<float>().ToArray();

                // 6. Softmax
                var probabilities = Softmax(output);

                // 7. Top-K predictions
                var topPredictions = probabilities
                    .Select((value, index) => new { value, index })
                    .OrderByDescending(x => x.value)
                    .Take(topK)
                    .Select(x =>
                    {
                        var label = x.index >= 0 && x.index < _labels.Length
                            ? _labels[x.index][10..] // strip out the 'n01440764 ' parts from labels
                            : x.index.ToString();
                        return new Prediction(label, x.value);
                    })
                    .ToList();

                return topPredictions;
            });
        }
        catch (Exception ex)
        {
            return [new Prediction(ex.Message, 0)];
        }
    }

    private static float[] Softmax(float[] logits)
    {
        float max = logits.Max();
        var exp = logits.Select(v => MathF.Exp(v - max)).ToArray();
        float sum = exp.Sum();
        return exp.Select(v => v / sum).ToArray();
    }
}