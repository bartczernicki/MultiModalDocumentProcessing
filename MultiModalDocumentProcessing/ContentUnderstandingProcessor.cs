using System.Drawing;
using Azure;
using Azure.AI.ContentUnderstanding;

namespace MultiModalDocumentProcessing;

internal sealed class ContentUnderstandingProcessor
{
    private readonly ContentUnderstandingClient client;
    private readonly string analyzerId;
    private readonly CustomCropOptions? cropOptions;
    private readonly IDataVisualizationClassifier? classifier;
    private readonly IDataVisualizationCropRepair? cropRepair;

    public ContentUnderstandingProcessor(ContentUnderstandingClient client, string analyzerId = "prebuilt-layout",
        CustomCropOptions? cropOptions = null, IDataVisualizationClassifier? classifier = null,
        IDataVisualizationCropRepair? cropRepair = null)
    {
        this.client = client;
        this.analyzerId = analyzerId;
        this.cropOptions = cropOptions;
        this.classifier = classifier;
        this.cropRepair = cropRepair;
    }

    public async Task ProcessAsync(string docsDirectory, string imagesDirectory)
    {
        if (!Directory.Exists(docsDirectory))
        {
            Console.WriteLine($"Docs folder was not found: {docsDirectory}");
            return;
        }

        string[] pdfPaths;

        try
        {
            pdfPaths = Directory.EnumerateFiles(docsDirectory)
                .Where(path => string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"Could not read the Docs folder: {exception.Message}");
            return;
        }

        if (pdfPaths.Length == 0)
        {
            Console.WriteLine($"No PDF files were found in: {docsDirectory}");
            return;
        }

        int successfulDocuments = 0;
        int failedDocuments = 0;
        int totalImagesSaved = 0;

        for (int index = 0; index < pdfPaths.Length; index++)
        {
            string pdfPath = pdfPaths[index];
            string fileName = Path.GetFileName(pdfPath);
            string outputDirectory = Path.Combine(imagesDirectory, Path.GetFileNameWithoutExtension(pdfPath));

            Console.WriteLine($"[{index + 1}/{pdfPaths.Length}] Processing {fileName}");

            try
            {
                Directory.CreateDirectory(outputDirectory);
                classifier?.PrepareOutputDirectory(outputDirectory);
                cropRepair?.PrepareOutputDirectory(outputDirectory);

                byte[] documentBytes = await File.ReadAllBytesAsync(pdfPath);
                Operation<AnalysisResult> operation = await client.AnalyzeBinaryAsync(
                    WaitUntil.Completed, analyzerId, BinaryData.FromBytes(documentBytes),
                    contentType: "application/pdf");
                AnalysisResult result = operation.Value;

                foreach (ResponseError warning in result.Warnings)
                {
                    Console.WriteLine($"  Service warning: {warning.Code}.");
                }

                using MemoryStream? pdfStream = cropOptions is null && cropRepair is null
                    ? null : new MemoryStream(documentBytes, writable: false);
                PdfCustomCropper? cropper = pdfStream is null ? null : new PdfCustomCropper(pdfStream);
                // Keep PDF bounds by filename so repairs recover page content rather than pad a PNG.
                Dictionary<string, PdfImageCrop>? sourceCrops = cropRepair is null
                    ? null : new(StringComparer.Ordinal);
                int imagesSaved = 0;

                foreach (DocumentContent document in result.Contents.OfType<DocumentContent>())
                {
                    bool usesInchCoordinates = document.Unit is null || document.Unit == LengthUnit.Inch;
                    if (cropOptions is not null && document.Figures.Count > 0 && !usesInchCoordinates)
                    {
                        throw new InvalidDataException("PDF figure coordinates must use inches.");
                    }

                    foreach (DocumentFigure figure in document.Figures)
                    {
                        ValidateFigureId(figure.Id);

                        if (cropOptions is null)
                        {
                            Response<BinaryData> image = await client.GetResultFileAsync(operation.Id,
                                $"figures/{Uri.EscapeDataString(figure.Id)}");
                            string imageFileName = $"figure-{figure.Id}.png";
                            string imagePath = Path.Combine(outputDirectory, imageFileName);
                            await File.WriteAllBytesAsync(imagePath, image.Value.ToArray());
                            if (sourceCrops is not null)
                            {
                                RecordDownloadedCrop(figure, usesInchCoordinates, cropper!, sourceCrops, imageFileName);
                            }
                            await RecordSavedFigureAsync(imagePath, figure.Id);
                            continue;
                        }

                        DocumentSource[] regions = GetFigureRegions(figure);
                        PdfCropRegion[] associatedRegions = GetAssociatedRegions(figure, cropOptions, cropper!);

                        for (int regionIndex = 0; regionIndex < regions.Length; regionIndex++)
                        {
                            string suffix = regions.Length == 1 ? "" : $"-{regionIndex + 1}";
                            string figureId = $"{figure.Id}{suffix}";
                            string imageFileName = $"figure-{figureId}.png";
                            string imagePath = Path.Combine(outputDirectory, imageFileName);
                            PdfImageCrop crop = cropper!.ResolveCrop(ToCropRegion(regions[regionIndex]), associatedRegions,
                                cropOptions.PaddingPoints);
                            cropper.SavePng(imagePath, crop);
                            if (sourceCrops is not null)
                            {
                                sourceCrops[imageFileName] = crop;
                            }
                            await RecordSavedFigureAsync(imagePath, figureId);
                        }
                    }
                }

                // Run the second pass after every image in this document has been classified.
                if (cropRepair is not null)
                {
                    await cropRepair.ProcessAsync(outputDirectory, cropper!, sourceCrops!);
                }

                successfulDocuments++;
                Console.WriteLine($"  Completed: {imagesSaved} image(s) saved to {outputDirectory}");

                async Task RecordSavedFigureAsync(string imagePath, string figureId)
                {
                    imagesSaved++;
                    totalImagesSaved++;

                    Console.WriteLine($"  Saved figure {figureId}");
                    if (classifier is not null)
                    {
                        await classifier.ClassifyAsync(imagePath);
                    }
                }
            }
            catch (RequestFailedException exception)
            {
                failedDocuments++;
                Console.WriteLine($"  Failed {fileName}: HTTP {exception.Status}, error {exception.ErrorCode ?? "Unknown"}.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                InvalidDataException or FormatException or ArgumentException or PlatformNotSupportedException)
            {
                failedDocuments++;
                Console.WriteLine($"  Failed {fileName}: {exception.Message}");
            }

            Console.WriteLine();
        }

        Console.WriteLine($"Finished: {successfulDocuments} PDF(s) succeeded, {failedDocuments} failed, {totalImagesSaved} image(s) saved.");
    }

    private static void RecordDownloadedCrop(DocumentFigure figure, bool usesInchCoordinates, PdfCustomCropper cropper,
        Dictionary<string, PdfImageCrop> sourceCrops, string fileName)
    {
        try
        {
            DocumentSource[] regions = GetFigureRegions(figure);
            if (!usesInchCoordinates || regions.Length != 1)
            {
                throw new InvalidDataException("A downloaded figure must have a single source region in inches for repair.");
            }

            sourceCrops[fileName] = cropper.ResolveCrop(ToCropRegion(regions[0]), [], 0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
            InvalidDataException or FormatException or ArgumentException or PlatformNotSupportedException)
        {
            Console.WriteLine($"  Warning: Could not retain unambiguous PDF crop bounds for {fileName}; repair will be skipped.");
        }
    }

    private static void ValidateFigureId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id is "." or ".." ||
            id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains('/') || id.Contains('\\'))
        {
            throw new InvalidDataException("A figure has an invalid filename identifier.");
        }
    }

    private static DocumentSource[] GetFigureRegions(DocumentFigure figure)
    {
        if (string.IsNullOrWhiteSpace(figure.Source))
        {
            throw new InvalidDataException("A figure is missing its source region.");
        }

        DocumentSource[] regions = DocumentSource.Parse(figure.Source);

        if (regions.Length == 0)
        {
            throw new InvalidDataException("A figure has no source regions.");
        }

        return regions;
    }

    // Collect associated labels; the shared cropper includes only regions on the figure's page.
    private static PdfCropRegion[] GetAssociatedRegions(DocumentFigure figure, CustomCropOptions options,
        PdfCustomCropper cropper)
    {
        var regions = new List<PdfCropRegion>();

        if (options.IncludeCaption)
        {
            AddRegions(figure.Caption?.Source, "caption");
        }

        if (options.IncludeFootnotes)
        {
            foreach (DocumentFootnote footnote in figure.Footnotes)
            {
                AddRegions(footnote.Source, "footnote");
            }
        }

        return regions.ToArray();

        void AddRegions(string? source, string kind)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return;
            }

            try
            {
                foreach (DocumentSource region in DocumentSource.Parse(source))
                {
                    PdfCropRegion cropRegion = ToCropRegion(region);

                    if (cropper.IsUsableRegion(cropRegion))
                    {
                        regions.Add(cropRegion);
                        continue;
                    }

                    Console.WriteLine($"  Warning: Ignored invalid {kind} region for figure {figure.Id}.");
                }
            }
            catch (FormatException)
            {
                Console.WriteLine($"  Warning: Ignored malformed {kind} region for figure {figure.Id}.");
            }
        }
    }

    private static PdfCropRegion ToCropRegion(DocumentSource region) =>
        new(region.PageNumber, region.BoundingBox ?? RectangleF.Empty);
}
