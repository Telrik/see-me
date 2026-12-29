using System.Net.Http;
using OpenCvSharp;
using OpenCvSharp.Dnn;
using Xunit;

namespace SeeMe.Tests;

// Set SEE_ME_TEST_MODELS to a scratch directory to include the real
// first-run downloads, model loading and inference on generated pixels.
public sealed class ModelTestAttribute : FactAttribute
{
    public ModelTestAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SEE_ME_TEST_MODELS")))
            Skip = "Set SEE_ME_TEST_MODELS to opt into model downloads.";
    }
}

public sealed class ModelIntegrationTests
{
    [ModelTest]
    public async Task LoadModelsAndProcessSyntheticFrame()
    {
        var path = Environment.GetEnvironmentVariable("SEE_ME_TEST_MODELS")!;
        using var client = new HttpClient();
        var store = new ModelStore(path, client);
        foreach (var model in Models.All) await store.EnsureAsync(model, default);
        using var models = DetectionModels.Load(path);
        using var image = new Mat(360, 640, MatType.CV_8UC3, Scalar.All(114));
        using var faceBlob = CvDnn.BlobFromImage(image, 1, new OpenCvSharp.Size(640, 360));
        models.Face.SetInput(faceBlob);
        using var faces = models.Face.Forward();
        Assert.False(faces.Empty());

        foreach (var (net, names, side) in new[] {
            (models.Person, models.PersonOutputs, 416),
            (models.Hand, models.HandOutputs, 256)
        })
        {
            using var blob = CvDnn.BlobFromImage(image, 1.0 / 255, new OpenCvSharp.Size(side, side));
            net.SetInput(blob);
            using var outputs = new NetOutputs(net, names);
            Assert.All(outputs.Values, value => Assert.False(value.Empty()));
        }
        using var landmarks = new Mat(new[] { 1, 224, 224, 3 }, MatType.CV_32FC1, Scalar.All(0.5));
        models.Pose.SetInput(landmarks);
        using var poses = new NetOutputs(models.Pose, models.PoseOutputs);
        Assert.Contains(poses.Values, mat => mat.Total() == 63);
    }
}
