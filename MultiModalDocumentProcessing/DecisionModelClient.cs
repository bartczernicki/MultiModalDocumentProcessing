using System.Text;
using System.Text.Json;

namespace MultiModalDocumentProcessing;

internal sealed class DecisionModelClient
{
    private const string ImageReference = "[figure]";
    private readonly HttpClient httpClient;
    private readonly Uri endpoint;
    private readonly string apiKey;
    private readonly string deploymentName;

    public DecisionModelClient(HttpClient httpClient, Uri endpoint, string apiKey, string deploymentName)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentName);

        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The Decision model endpoint must be a valid HTTPS URL.", nameof(endpoint));
        }

        this.httpClient = httpClient;
        this.endpoint = endpoint;
        this.apiKey = apiKey;
        this.deploymentName = deploymentName;
    }

    public async Task<JsonDocument> AnalyzeImageAsync(byte[] imageBytes, object questions, string state)
    {
        PreparedDecisionModelImage image = DecisionModelImage.PrepareWithFrame(imageBytes);
        // Identify the source crop edges separately from any white margins added for the API.
        var frame = image.ContentBounds;
        string frameDescription = FormattableString.Invariant($"The source image occupies x={frame.Left:G} through {frame.Right:G} and y={frame.Top:G} through {frame.Bottom:G} in this {image.Width} by {image.Height} pixel image. White transport margins outside these original content bounds are not part of the source image.");
        var body = new
        {
            model = deploymentName,
            // The reference in state must match the asset key for Foundry to resolve the image.
            state = $"{state} {frameDescription} Visual evidence: {ImageReference}",
            assets = new Dictionary<string, object>
            {
                [ImageReference] = new
                {
                    type = "image",
                    format = "png",
                    data_base64 = Convert.ToBase64String(image.Bytes)
                }
            },
            questions
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("api-key", apiKey);
        using HttpResponseMessage response = await httpClient.SendAsync(request);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException("The Decision model request failed.", null, response.StatusCode);
        }

        await using Stream stream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(stream);
    }
}
