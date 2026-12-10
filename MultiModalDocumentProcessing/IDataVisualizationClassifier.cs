namespace MultiModalDocumentProcessing;

internal interface IDataVisualizationClassifier
{
    void PrepareOutputDirectory(string outputDirectory);

    Task ClassifyAsync(string imagePath);
}
