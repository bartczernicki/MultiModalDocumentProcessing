using System.Drawing;
using Azure;
using Azure.AI.DocumentIntelligence;

namespace MultiModalDocumentProcessing;

internal sealed class AzureDocumentIntelligenceProcessor
{
    private readonly DocumentIntelligenceClient client;
    private readonly CustomCropOptions? cropOptions;
    private readonly IDataVisualizationClassifier? classifier;
    private readonly IDataVisualizationCropRepair? cropRepair;

    public AzureDocumentIntelligenceProcessor(DocumentIntelligenceClient client, CustomCropOptions? cropOptions = null,
        IDataVisualizationClassifier? classifier = null, IDataVisualizationCropRepair? cropRepair = null)
    {
        this.client = client;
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
                AnalyzeDocumentOptions options = new("prebuilt-layout", BinaryData.FromBytes(documentBytes));
                options.Output.Add(AnalyzeOutputOption.Figures);

                Operation<AnalyzeResult> operation = await client.AnalyzeDocumentAsync(WaitUntil.Completed, options);
                AnalyzeResult result = operation.Value;
                using MemoryStream? pdfStream = cropOptions is null && cropRepair is null
                    ? null
                    : new MemoryStream(documentBytes, writable: false);
                PdfCustomCropper? cropper = pdfStream is null ? null : new PdfCustomCropper(pdfStream);
                // Keep PDF bounds by filename so repairs recover page content rather than pad a PNG.
                Dictionary<string, PdfImageCrop>? sourceCrops = cropRepair is null
                    ? null : new(StringComparer.Ordinal);
                int imagesSaved = 0;

                foreach (DocumentFigure figure in result.Figures)
                {
                    if (cropOptions is null)
                    {
                        Response<BinaryData> image = await client.GetAnalyzeResultFigureAsync(
                            result.ModelId, operation.Id, figure.Id);

                        string imagePath = Path.Combine(outputDirectory, $"figure-{figure.Id}.png");
                        await File.WriteAllBytesAsync(imagePath, image.Value.ToArray());
                        if (sourceCrops is not null)
                        {
                            RecordDownloadedCrop(figure, result, cropper!, sourceCrops, Path.GetFileName(imagePath));
                        }
                        imagesSaved++;
                        totalImagesSaved++;

                        Console.WriteLine($"  Saved figure {figure.Id}");
                        if (classifier is not null)
                        {
                            await classifier.ClassifyAsync(imagePath);
                        }
                        continue;
                    }

                    ValidateFigureId(figure.Id);

                    if (figure.BoundingRegions.Count == 0)
                    {
                        throw new InvalidDataException("A figure has no bounding regions.");
                    }

                    PdfCropRegion[] associatedRegions = GetAssociatedRegions(figure, result, cropOptions, cropper!);

                    for (int regionIndex = 0; regionIndex < figure.BoundingRegions.Count; regionIndex++)
                    {
                        if (!TryCreateRegion(figure.BoundingRegions[regionIndex], result, allowWholePage: true,
                            out PdfCropRegion region))
                        {
                            throw new InvalidDataException("A figure has an invalid page, unit, or bounding region.");
                        }

                        string suffix = figure.BoundingRegions.Count == 1 ? "" : $"-{regionIndex + 1}";
                        string imagePath = Path.Combine(outputDirectory, $"figure-{figure.Id}{suffix}.png");
                        PdfImageCrop crop = cropper!.ResolveCrop(region, associatedRegions, cropOptions.PaddingPoints);
                        cropper.SavePng(imagePath, crop);
                        if (sourceCrops is not null)
                        {
                            sourceCrops[Path.GetFileName(imagePath)] = crop;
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

    // Downloaded figures keep their original bytes; retain single-page source bounds only for repairs.
    private static void RecordDownloadedCrop(DocumentFigure figure, AnalyzeResult result, PdfCustomCropper cropper,
        Dictionary<string, PdfImageCrop> sourceCrops, string fileName)
    {
        try
        {
            var regions = new List<PdfCropRegion>();

            foreach (BoundingRegion sourceRegion in figure.BoundingRegions)
            {
                if (!TryCreateRegion(sourceRegion, result, allowWholePage: true, out PdfCropRegion region) ||
                    (regions.Count > 0 && regions[0].PageNumber != region.PageNumber))
                {
                    throw new InvalidDataException("The downloaded figure has ambiguous source geometry.");
                }

                regions.Add(region);
            }

            if (regions.Count == 0)
            {
                throw new InvalidDataException("The downloaded figure has no source geometry.");
            }

            PdfCropRegion basis = regions.FirstOrDefault(region => region.IsWholePage);
            if (!basis.IsWholePage)
            {
                basis = regions[0];
            }
            sourceCrops[fileName] = cropper.ResolveCrop(basis, regions, 0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or PlatformNotSupportedException)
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

    // Collect only this figure's enabled captions and footnotes for the shared cropper.
    private static PdfCropRegion[] GetAssociatedRegions(DocumentFigure figure, AnalyzeResult result,
        CustomCropOptions options, PdfCustomCropper cropper)
    {
        var regions = new List<PdfCropRegion>();

        if (options.IncludeCaption)
        {
            AddRegions(figure.Caption?.BoundingRegions, "caption");
        }

        if (options.IncludeFootnotes)
        {
            foreach (DocumentFootnote footnote in figure.Footnotes)
            {
                AddRegions(footnote.BoundingRegions, "footnote");
            }
        }

        return regions.ToArray();

        void AddRegions(IEnumerable<BoundingRegion>? sourceRegions, string kind)
        {
            if (sourceRegions is null)
            {
                return;
            }

            foreach (BoundingRegion sourceRegion in sourceRegions)
            {
                if (TryCreateRegion(sourceRegion, result, allowWholePage: false, out PdfCropRegion region) &&
                    cropper.IsUsableRegion(region))
                {
                    regions.Add(region);
                }
                else
                {
                    Console.WriteLine($"  Warning: Ignored invalid {kind} region for figure {figure.Id}.");
                }
            }
        }
    }

    // Convert DI polygons to inch-based rectangles; empty figure polygons cover the whole page.
    private static bool TryCreateRegion(BoundingRegion region, AnalyzeResult result, bool allowWholePage,
        out PdfCropRegion cropRegion)
    {
        cropRegion = default;

        if (region.PageNumber <= 0 || !UsesInchCoordinates(result, region.PageNumber))
        {
            return false;
        }

        IReadOnlyList<float> polygon = region.Polygon;

        if (polygon.Count == 0)
        {
            if (allowWholePage)
            {
                cropRegion = new PdfCropRegion(region.PageNumber, RectangleF.Empty, IsWholePage: true);
                return true;
            }

            return false;
        }

        if (polygon.Count < 6 || polygon.Count % 2 != 0)
        {
            return false;
        }

        float left = float.PositiveInfinity;
        float top = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        float bottom = float.NegativeInfinity;

        for (int index = 0; index < polygon.Count; index += 2)
        {
            float x = polygon[index];
            float y = polygon[index + 1];

            if (!float.IsFinite(x) || !float.IsFinite(y))
            {
                return false;
            }

            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }

        RectangleF bounds = RectangleF.FromLTRB(left, top, right, bottom);

        if (!float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            bounds.Width <= 0 || bounds.Height <= 0)
        {
            return false;
        }

        cropRegion = new PdfCropRegion(region.PageNumber, bounds);
        return true;
    }

    private static bool UsesInchCoordinates(AnalyzeResult result, int pageNumber)
    {
        LengthUnit? unit = result.Pages.FirstOrDefault(page => page.PageNumber == pageNumber)?.Unit;
        return unit is null || unit == LengthUnit.Inch;
    }
}
