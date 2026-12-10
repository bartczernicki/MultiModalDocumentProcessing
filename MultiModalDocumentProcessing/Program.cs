using Azure;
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
            Console.WriteLine("0. Exit");
            Console.Write("Select an option: ");

            string? choice = Console.ReadLine()?.Trim();
            Console.WriteLine();

            switch (choice)
            {
                case "1":
                    if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(apiKey))
                    {
                        Console.WriteLine("Set the DocIntelAndContentUnderstandingEndpoint and " +
                            "DocIntelAndContentUnderstandingEndpointAPIKey user secrets before processing.");
                        break;
                    }

                    if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? endpointUri) ||
                        endpointUri.Scheme != Uri.UriSchemeHttps)
                    {
                        Console.WriteLine("The Document Intelligence endpoint must be a valid HTTPS URL.");
                        break;
                    }

                    var clientOptions = new DocumentIntelligenceClientOptions(
                        DocumentIntelligenceClientOptions.ServiceVersion.V2024_11_30);
                    var client = new DocumentIntelligenceClient(
                        endpointUri, new AzureKeyCredential(apiKey), clientOptions);
                    var processor = new AzureDocumentIntelligenceProcessor(client);

                    await processor.ProcessAsync(
                        Path.Combine(AppContext.BaseDirectory, "Docs"),
                        Path.Combine(AppContext.BaseDirectory, "AzureDocumentIntelligence", "Images"));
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
