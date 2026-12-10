namespace MultiModalDocumentProcessing;

internal interface IDataVisualizationCropRepair
{
    void PrepareOutputDirectory(string outputDirectory);

    Task ProcessAsync(string outputDirectory, PdfCustomCropper cropper,
        IReadOnlyDictionary<string, PdfImageCrop> sourceCrops);
}
