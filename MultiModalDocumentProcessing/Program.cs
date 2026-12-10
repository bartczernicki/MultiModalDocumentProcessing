using System.Globalization;
using Azure;
using Azure.AI.ContentUnderstanding;
using Azure.AI.DocumentIntelligence;
using Microsoft.Extensions.Configuration;

namespace MultiModalDocumentProcessing;

class Program
{
    static async Task Main(string[] args)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddUserSecrets<Program>()
            .Build();

        string? endpoint = configuration["DocIntelAndContentUnderstandingEndpoint"];
        string? apiKey = configuration["DocIntelAndContentUnderstandingEndpointAPIKey"];
        string? contentUnderstandingEndpoint = configuration["ContentUnderstandingEndpoint"];
        string? contentUnderstandingApiKey = configuration["ContentUnderstandingAPIKey"];
        string? decisionModelEndpoint = configuration["DecisionModelEndpoint"];
        string? decisionModelApiKey = configuration["DecisionModelEndpointAPIKey"];
        bool dataVisualizationClassifier = bool.Parse(
            configuration["DecisionModel:DataVisualizationClassifier"] ?? "true");
        double dataVisualizationClassifierThreshold = double.Parse(
            configuration["DecisionModel:DataVisualizationClassifierThreshhold"] ?? "0.7",
            CultureInfo.InvariantCulture);

        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("""
              _    ___
             / \  |_ _|
            / _ \  | |
           / ___ \ | |
          /_/   \_\___|

          AI WORK PROCESSOR
          =================
          """);
        Console.ResetColor();

        while (true)
        {
            Console.WriteLine();
            Console.WriteLine("1. Azure Document Intelligence");
            Console.WriteLine("2. Azure Document Intelligence (Layout API with custom padding and footnotes)");
            Console.WriteLine("3. Content Understanding (Layout API)");
            Console.WriteLine("4. Content Understanding (Layout API with custom padding and footnotes)");
            Console.WriteLine("0. Exit");
            Console.Write("Select an option: ");

            string? choice = Console.ReadLine()?.Trim();
            Console.WriteLine();

            switch (choice)
            {
                case "1":
                case "2":
                case "3":
                case "4":
                    bool useContentUnderstandingSettings = (choice is "3" or "4") &&
                        (contentUnderstandingEndpoint is not null || contentUnderstandingApiKey is not null);
                    string? selectedEndpoint = useContentUnderstandingSettings ? contentUnderstandingEndpoint : endpoint;
                    string? selectedApiKey = useContentUnderstandingSettings ? contentUnderstandingApiKey : apiKey;

                    if (string.IsNullOrWhiteSpace(selectedEndpoint) || string.IsNullOrWhiteSpace(selectedApiKey))
                    {
                        Console.WriteLine(useContentUnderstandingSettings
                            ? "Set both ContentUnderstandingEndpoint and ContentUnderstandingAPIKey user secrets before processing."
                            : "Set the DocIntelAndContentUnderstandingEndpoint and " +
                              "DocIntelAndContentUnderstandingEndpointAPIKey user secrets before processing.");
                        break;
                    }

                    if (!Uri.TryCreate(selectedEndpoint, UriKind.Absolute, out Uri? endpointUri) ||
                        endpointUri.Scheme != Uri.UriSchemeHttps)
                    {
                        Console.WriteLine("The AI service endpoint must be a valid HTTPS URL.");
                        break;
                    }

                    string docsDirectory = Path.Combine(AppContext.BaseDirectory, "Docs");
                    bool useCustomCropping = choice is "2" or "4";
                    CustomCropOptions? cropOptions = null;

                    if (useCustomCropping)
                    {
                        try
                        {
                            IConfigurationRoot cropConfiguration = new ConfigurationBuilder()
                                .SetBasePath(AppContext.BaseDirectory)
                                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
                                .Build();
                            cropOptions = CustomCropOptions.FromConfiguration(cropConfiguration);
                        }
                        catch (Exception exception) when (exception is FormatException or InvalidDataException or
                            IOException or UnauthorizedAccessException)
                        {
                            Console.WriteLine($"Could not load CustomCrop settings: {exception.Message}");
                            break;
                        }
                    }

                    if (choice is "1" or "2")
                    {
                        var clientOptions = new DocumentIntelligenceClientOptions(
                            DocumentIntelligenceClientOptions.ServiceVersion.V2024_11_30);
                        var client = new DocumentIntelligenceClient(
                            endpointUri, new AzureKeyCredential(selectedApiKey), clientOptions);
                        var processor = new AzureDocumentIntelligenceProcessor(client, cropOptions);
                        string outputPrefix = useCustomCropping ? "AzureDocumentIntelligenceLayoutWithCustom" : "AzureDocumentIntelligence";

                        await processor.ProcessAsync(docsDirectory,
                            Path.Combine(AppContext.BaseDirectory, outputPrefix, "Images"));
                    }
                    else
                    {
                        var clientOptions = new ContentUnderstandingClientOptions(
                            ContentUnderstandingClientOptions.ServiceVersion.V2026_06_01_Preview);
                        var client = new ContentUnderstandingClient(
                            endpointUri, new AzureKeyCredential(selectedApiKey), clientOptions);
                        string outputPrefix = useCustomCropping ? "ContentUnderstandingLayoutWithCustom" : "ContentUnderstandingLayout";
                        var processor = new ContentUnderstandingProcessor(client, "prebuilt-layout", cropOptions);

                        await processor.ProcessAsync(docsDirectory,
                            Path.Combine(AppContext.BaseDirectory, outputPrefix, "Images"));
                    }
                    break;
                case "0":
                case null:
                    return;
                default:
                    Console.WriteLine("Invalid option. Please try again.");
                    break;
            }
        }
    }
}
