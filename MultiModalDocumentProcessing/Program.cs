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
            .AddUserSecrets<Program>()
            .Build();

        string? endpoint = configuration["DocIntelAndContentUnderstandingEndpoint"];
        string? apiKey = configuration["DocIntelAndContentUnderstandingEndpointAPIKey"];
        string? contentUnderstandingEndpoint = configuration["ContentUnderstandingEndpoint"];
        string? contentUnderstandingApiKey = configuration["ContentUnderstandingAPIKey"];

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
            Console.WriteLine("2. Content Understanding (Layout API)");
            Console.WriteLine("3. Content Understanding (Search API)");
            Console.WriteLine("0. Exit");
            Console.Write("Select an option: ");

            string? choice = Console.ReadLine()?.Trim();
            Console.WriteLine();

            switch (choice)
            {
                case "1":
                case "2":
                case "3":
                    bool useContentUnderstandingSettings = (choice is "2" or "3") &&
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

                    if (choice == "1")
                    {
                        var clientOptions = new DocumentIntelligenceClientOptions(
                            DocumentIntelligenceClientOptions.ServiceVersion.V2024_11_30);
                        var client = new DocumentIntelligenceClient(
                            endpointUri, new AzureKeyCredential(selectedApiKey), clientOptions);
                        var processor = new AzureDocumentIntelligenceProcessor(client);

                        await processor.ProcessAsync(docsDirectory,
                            Path.Combine(AppContext.BaseDirectory, "AzureDocumentIntelligence", "Images"));
                    }
                    else
                    {
                        var clientOptions = new ContentUnderstandingClientOptions(
                            ContentUnderstandingClientOptions.ServiceVersion.V2026_06_01_Preview);
                        var client = new ContentUnderstandingClient(
                            endpointUri, new AzureKeyCredential(selectedApiKey), clientOptions);
                        bool useSearchAnalyzer = choice == "3";
                        string analyzerId = useSearchAnalyzer ? "prebuilt-documentSearch" : "prebuilt-layout";
                        string outputPrefix = useSearchAnalyzer ? "ContentUnderstandingSearch" : "ContentUnderstandingLayout";
                        var processor = new ContentUnderstandingProcessor(client, analyzerId);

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
