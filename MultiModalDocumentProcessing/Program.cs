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
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        string? preferencePath = localAppData.Length == 0 ? null :
            Path.Combine(localAppData, "MultiModalDocumentProcessing", "decision-model-enabled.txt");
        bool decisionModelEnabled = ReadDecisionModelPreference(preferencePath) ??
            bool.Parse(configuration["DecisionModel:DataVisualizationClassifier"] ?? "true");
        using var decisionModelHttpClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });

        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("""
              _    ___
             / \  |_ _|
            / _ \  | |
           / ___ \ | |
          /_/   \_\___|

          Multi-Modal Document Processor
          ==============================
          """);
        Console.ResetColor();

        while (true)
        {
            Console.WriteLine();
            WriteMenuOption("1. Azure Document Intelligence (Layout API)",
                "Runs layout analysis on each PDF.",
                "Downloads the figure PNGs returned by Azure.");
            WriteMenuOption("2. Azure Document Intelligence (Layout API with custom padding and footnotes)",
                "Uses Document Intelligence to locate figures.",
                "Crops them from the PDF with configured padding and available captions and footnotes when enabled.");
            WriteMenuOption("3. Content Understanding (Layout API)",
                "Runs layout analysis on each PDF.",
                "Downloads the figure images from Content Understanding as-is, without local cropping.");
            WriteMenuOption("4. Content Understanding (Layout API with custom padding and footnotes)",
                "Uses Content Understanding to locate figures.",
                "Crops them from the PDF with configured padding and available captions and footnotes when enabled.");
            WriteMenuOption($"5. Configure Decision Model Settings (current: {(decisionModelEnabled ? "true" : "false")})",
                "Enter true to classify figures and check for clipping, or false for extraction only.",
                "Your choice applies to options 1–4 and is saved for future runs.");
            WriteMenuOption("0. Exit");
            Console.ResetColor();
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

                    IDataVisualizationClassifier? classifier = null;
                    IDataVisualizationCropRepair? cropRepair = null;

                    if (decisionModelEnabled)
                    {
                        DecisionModelSettings? settings = GetDecisionModelSettings(configuration);
                        if (settings is null)
                        {
                            break;
                        }

                        var decisionClient = new DecisionModelClient(decisionModelHttpClient, settings.Endpoint,
                            settings.ApiKey, settings.DeploymentName);
                        classifier = new DataVisualizationClassifier(decisionClient, settings.ClassificationThreshold);
                        cropRepair = new DataVisualizationCropRepair(decisionClient, settings.CropRepairOptions);
                    }

                    if (choice is "1" or "2")
                    {
                        var clientOptions = new DocumentIntelligenceClientOptions(
                            DocumentIntelligenceClientOptions.ServiceVersion.V2024_11_30);
                        var client = new DocumentIntelligenceClient(
                            endpointUri, new AzureKeyCredential(selectedApiKey), clientOptions);
                        var processor = new AzureDocumentIntelligenceProcessor(client, cropOptions, classifier, cropRepair);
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
                        var processor = new ContentUnderstandingProcessor(client, "prebuilt-layout", cropOptions, classifier,
                            cropRepair);

                        await processor.ProcessAsync(docsDirectory,
                            Path.Combine(AppContext.BaseDirectory, outputPrefix, "Images"));
                    }
                    break;
                case "5":
                    Console.Write("Use the Decision model (true/false): ");
                    string? input = Console.ReadLine();
                    if (input is null)
                    {
                        return;
                    }

                    if (!bool.TryParse(input, out bool enabled))
                    {
                        Console.WriteLine("Enter true or false. The Decision model setting was not changed.");
                        break;
                    }

                    if (enabled && GetDecisionModelSettings(configuration) is null)
                    {
                        Console.WriteLine("The Decision model setting was not changed.");
                        break;
                    }

                    if (TrySaveDecisionModelPreference(preferencePath, enabled))
                    {
                        decisionModelEnabled = enabled;
                        Console.WriteLine(enabled ? "Decision model enabled and saved." : "Decision model disabled and saved.");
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

    private static void WriteMenuOption(string label, params string[] descriptionLines)
    {
        Console.ForegroundColor = ConsoleColor.Gray;
        Console.WriteLine(label);

        if (descriptionLines.Length > 0)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            foreach (string line in descriptionLines)
            {
                Console.WriteLine($"   {line}");
            }
        }
    }

    private static DecisionModelSettings? GetDecisionModelSettings(IConfiguration configuration)
    {
        string? endpoint = configuration["DecisionModelEndpoint"];
        string? apiKey = configuration["DecisionModelEndpointAPIKey"];
        string? deploymentName = configuration["DecisionModelDeploymentName"];

        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(apiKey) ||
            string.IsNullOrWhiteSpace(deploymentName))
        {
            Console.WriteLine("Set DecisionModelEndpoint, DecisionModelEndpointAPIKey, and " +
                "DecisionModelDeploymentName user secrets before classifying images.");
            return null;
        }

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? endpointUri) || endpointUri.Scheme != Uri.UriSchemeHttps)
        {
            Console.WriteLine("The Decision model endpoint must be a valid HTTPS URL.");
            return null;
        }

        if (!double.TryParse(configuration["DecisionModel:DataVisualizationClassifierThreshhold"] ?? "0.7",
            NumberStyles.Float, CultureInfo.InvariantCulture, out double classificationThreshold) ||
            !double.IsFinite(classificationThreshold) || classificationThreshold is < 0 or > 1)
        {
            Console.WriteLine("DecisionModel:DataVisualizationClassifierThreshhold must be a finite number between 0 and 1.");
            return null;
        }

        if (!double.TryParse(configuration["DecisionModel:DataVisualizationClippingThreshold"] ?? "0.7",
            NumberStyles.Float, CultureInfo.InvariantCulture, out double clippingThreshold) ||
            !double.IsFinite(clippingThreshold) || clippingThreshold is < 0 or > 1)
        {
            Console.WriteLine("DecisionModel:DataVisualizationClippingThreshold must be a finite number between 0 and 1.");
            return null;
        }

        if (!double.TryParse(configuration["DecisionModel:DataVisualizationAdditionalPaddingPercent"] ?? "5",
            NumberStyles.Float, CultureInfo.InvariantCulture, out double paddingPercent) ||
            !double.IsFinite(paddingPercent) || paddingPercent <= 0)
        {
            Console.WriteLine("DecisionModel:DataVisualizationAdditionalPaddingPercent must be a finite, positive number.");
            return null;
        }

        return new DecisionModelSettings(endpointUri, apiKey, deploymentName, classificationThreshold,
            new DataVisualizationCropRepairOptions(clippingThreshold, paddingPercent));
    }

    private static bool? ReadDecisionModelPreference(string? path)
    {
        if (path is null)
        {
            return null;
        }

        try
        {
            if (bool.TryParse(File.ReadAllText(path), out bool enabled))
            {
                return enabled;
            }

            Console.WriteLine("Warning: The saved Decision model preference must be true or false. Using the configured default.");
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"Warning: Could not read the saved Decision model preference. Using the configured default. {exception.Message}");
        }

        return null;
    }

    private static bool TrySaveDecisionModelPreference(string? path, bool enabled)
    {
        if (path is null)
        {
            Console.WriteLine("Could not save the Decision model preference: the user application data folder is unavailable.");
            return false;
        }

        string? temporaryPath = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(temporaryPath, enabled ? "true" : "false");
            File.Move(temporaryPath, path, overwrite: true);
            temporaryPath = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"Could not save the Decision model preference: {exception.Message}");
            return false;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    Console.WriteLine($"Warning: Could not remove the temporary Decision model preference. {exception.Message}");
                }
            }
        }
    }

    private sealed record DecisionModelSettings(Uri Endpoint, string ApiKey, string DeploymentName,
        double ClassificationThreshold, DataVisualizationCropRepairOptions CropRepairOptions);
}
