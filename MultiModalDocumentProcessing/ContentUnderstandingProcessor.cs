using System.Drawing;
using Azure;
using Azure.AI.ContentUnderstanding;
using PDFtoImage;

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

                using var pdfStream = new MemoryStream(documentBytes, writable: false);
                PdfCustomCropper? cropper = cropOptions is null && cropRepair is null
                    ? null : new PdfCustomCropper(pdfStream);
                // Keep PDF bounds by filename so repairs recover page content rather than pad a PNG.
                Dictionary<string, PdfImageCrop>? sourceCrops = cropRepair is null
                    ? null : new(StringComparer.Ordinal);
                int imagesSaved = 0;

                foreach (DocumentContent document in result.Contents.OfType<DocumentContent>())
                {
                    if (document.Figures.Count > 0 && document.Unit is not null && document.Unit != LengthUnit.Inch)
                    {
                        throw new InvalidDataException("PDF figure coordinates must use inches.");
                    }

                    foreach (DocumentFigure figure in document.Figures)
                    {
                        ValidateFigureId(figure.Id);

                        if (string.IsNullOrWhiteSpace(figure.Source))
                        {
                            throw new InvalidDataException("A figure is missing its source region.");
                        }

                        DocumentSource[] regions = DocumentSource.Parse(figure.Source);

                        if (regions.Length == 0)
                        {
                            throw new InvalidDataException("A figure has no source regions.");
                        }

                        PdfCropRegion[] associatedRegions = [];

                        if (cropOptions is not null)
                        {
                            associatedRegions = GetAssociatedRegions(figure, cropOptions, cropper!);
                        }

                        for (int regionIndex = 0; regionIndex < regions.Length; regionIndex++)
                        {
                            DocumentSource region = regions[regionIndex];
                            string suffix = regions.Length == 1 ? "" : $"-{regionIndex + 1}";
                            string imagePath = Path.Combine(outputDirectory, $"figure-{figure.Id}{suffix}.png");

                            if (cropOptions is null)
                            {
                                RectangleF bounds = GetPointBounds(region);
                                pdfStream.Position = 0;
                                SaveFigurePng(imagePath, pdfStream, region.PageNumber - 1, bounds);
                                if (sourceCrops is not null)
                                {
                                    RecordSourceCrop(region, cropper!, sourceCrops, Path.GetFileName(imagePath));
                                }
                            }
                            else
                            {
                                PdfImageCrop crop = cropper!.ResolveCrop(ToCropRegion(region), associatedRegions,
                                    cropOptions.PaddingPoints);
                                cropper.SavePng(imagePath, crop);
                                if (sourceCrops is not null)
                                {
                                    sourceCrops[Path.GetFileName(imagePath)] = crop;
                                }
                            }
                            imagesSaved++;
                            totalImagesSaved++;

                            Console.WriteLine($"  Saved figure {figure.Id}{suffix}");
                            if (classifier is not null)
                            {
                                await classifier.ClassifyAsync(imagePath);
                            }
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

    private static void RecordSourceCrop(DocumentSource region, PdfCustomCropper cropper,
        Dictionary<string, PdfImageCrop> sourceCrops, string fileName)
    {
        try
        {
            sourceCrops[fileName] = cropper.ResolveCrop(ToCropRegion(region), [], 0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or PlatformNotSupportedException)
        {
            Console.WriteLine($"  Warning: Could not retain PDF crop bounds for {fileName}; repair will be skipped.");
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

    private static RectangleF GetPointBounds(DocumentSource region)
    {
        if (region.PageNumber <= 0 || region.BoundingBox is not RectangleF bounds ||
            !float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            bounds.X < 0 || bounds.Y < 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            throw new InvalidDataException("A figure has an invalid page or source region.");
        }

        // Content Understanding reports PDF coordinates in inches; the renderer uses PDF points.
        var points = new RectangleF(bounds.X * 72, bounds.Y * 72, bounds.Width * 72, bounds.Height * 72);

        if (!float.IsFinite(points.Right) || !float.IsFinite(points.Bottom))
        {
            throw new InvalidDataException("A figure source region is too large to render.");
        }

        return points;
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

    private static void SaveFigurePng(string imagePath, Stream pdfStream, int page, RectangleF bounds)
    {
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            Conversion.SavePng(imagePath, pdfStream, page: page, leaveOpen: true,
                options: new RenderOptions(Dpi: 300, Bounds: bounds, DpiRelativeToBounds: true));
            return;
        }

        throw new PlatformNotSupportedException("PDF figure rendering requires Windows, Linux, or macOS.");
    }
}
