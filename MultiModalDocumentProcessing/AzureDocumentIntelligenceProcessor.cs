using Azure;
using Azure.AI.DocumentIntelligence;

namespace MultiModalDocumentProcessing;

internal sealed class AzureDocumentIntelligenceProcessor
{
    private readonly DocumentIntelligenceClient client;

    public AzureDocumentIntelligenceProcessor(DocumentIntelligenceClient client)
    {
        this.client = client;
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

                byte[] documentBytes = await File.ReadAllBytesAsync(pdfPath);
                AnalyzeDocumentOptions options = new("prebuilt-layout", BinaryData.FromBytes(documentBytes));
                options.Output.Add(AnalyzeOutputOption.Figures);

                Operation<AnalyzeResult> operation = await client.AnalyzeDocumentAsync(WaitUntil.Completed, options);
                AnalyzeResult result = operation.Value;
                int imagesSaved = 0;

                foreach (DocumentFigure figure in result.Figures)
                {
                    Response<BinaryData> image = await client.GetAnalyzeResultFigureAsync(
                        result.ModelId, operation.Id, figure.Id);

                    string imagePath = Path.Combine(outputDirectory, $"figure-{figure.Id}.png");
                    await File.WriteAllBytesAsync(imagePath, image.Value.ToArray());
                    imagesSaved++;
                    totalImagesSaved++;

                    Console.WriteLine($"  Saved figure {figure.Id}");
                }

                successfulDocuments++;
                Console.WriteLine($"  Completed: {imagesSaved} image(s) saved to {outputDirectory}");
            }
            catch (RequestFailedException exception)
            {
                failedDocuments++;
                Console.WriteLine($"  Failed {fileName}: HTTP {exception.Status}, error {exception.ErrorCode ?? "Unknown"}.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failedDocuments++;
                Console.WriteLine($"  Failed {fileName}: {exception.Message}");
            }

            Console.WriteLine();
        }

        Console.WriteLine($"Finished: {successfulDocuments} PDF(s) succeeded, {failedDocuments} failed, {totalImagesSaved} image(s) saved.");
    }
}
