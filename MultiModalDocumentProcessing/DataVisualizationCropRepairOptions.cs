namespace MultiModalDocumentProcessing;

internal sealed record DataVisualizationCropRepairOptions(
    double Threshold = 0.7,
    double AdditionalPaddingPercent = 5);
