# MultiModalDocumentProcessing

A .NET console application for extracting figures from PDFs with Azure Document Intelligence or Azure Content Understanding. Compare each service's layout results, include captions and footnotes with custom PDF crops, and use a Decision model to identify data visualizations and recover content clipped at crop edges.

## Getting started

### 1. Prerequisites

- Install the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). The project targets `net11.0`.
- Use Windows, Linux, or macOS for PDF rendering. Rendering uses PDFtoImage, PDFium, and SkiaSharp through the project's NuGet dependencies.
- Have an endpoint and API key for the extraction service you want to try:
  - [Azure Document Intelligence setup](https://learn.microsoft.com/azure/ai-services/document-intelligence/quickstarts/get-started-sdks-rest-api?view=doc-intel-4.0.0): the app uses `prebuilt-layout` with API version `2024-11-30`.
  - [Azure Content Understanding setup](https://learn.microsoft.com/azure/ai-services/content-understanding/quickstart/use-rest-api): the app uses `prebuilt-layout` with API version `2026-06-01-preview`. This [prebuilt analyzer](https://learn.microsoft.com/azure/ai-services/content-understanding/concepts/prebuilt-analyzers#prebuilt-layout) does not require a separate language or embedding model deployment.
- For the default classification and crop-repair workflow, have a compatible Decision model deployment with image support and `noul` and `choice` questions. See [deploy and use Microsoft Decision in Foundry](https://learn.microsoft.com/azure/foundry/foundry-models/how-to/use-foundry-models-microsoft-decision).

The app uses API-key authentication. It sends PDFs to the selected extraction service and, when enabled, figure images to the Decision model. Choose input documents accordingly; service usage can incur Azure charges.

### 2. Clone and build

```sh
git clone https://github.com/bartczernicki/MultiModalDocumentProcessing.git
cd MultiModalDocumentProcessing
dotnet restore MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj
dotnet build MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj --no-restore
```

Run all commands below from this repository root.

### 3. Configure secrets

Store credentials in .NET user secrets, outside the repository. The project already has a `UserSecretsId`; no `dotnet user-secrets init` step is needed. Replace every placeholder below with your own resource values. Keep credentials out of `appsettings.json` and commits.

| Secret name | Purpose | Required when |
| --- | --- | --- |
| `DocIntelAndContentUnderstandingEndpoint` | HTTPS resource endpoint for Document Intelligence and, optionally, Content Understanding | Options 1/2; also 3/4 when no dedicated Content Understanding pair is set |
| `DocIntelAndContentUnderstandingEndpointAPIKey` | API key for that resource | Used with the shared endpoint above |
| `ContentUnderstandingEndpoint` | Dedicated Content Understanding HTTPS resource endpoint | Options 3/4 when using a separate resource |
| `ContentUnderstandingAPIKey` | API key for the dedicated Content Understanding resource | Used with the dedicated endpoint above |
| `DecisionModelEndpoint` | Complete HTTPS Decision inference URL, including its required path and query parameters | Classification is enabled, which is the default |
| `DecisionModelEndpointAPIKey` | API key for the Decision inference endpoint | Classification is enabled |
| `DecisionModelDeploymentName` | Deployment name sent in the Decision request's `model` field | Classification is enabled |

For Document Intelligence, or a shared resource that supports both extraction services:

```sh
dotnet user-secrets set "DocIntelAndContentUnderstandingEndpoint" "<https-resource-endpoint>" --project MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj
dotnet user-secrets set "DocIntelAndContentUnderstandingEndpointAPIKey" "<resource-api-key>" --project MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj
```

For the default Decision workflow:

```sh
dotnet user-secrets set "DecisionModelEndpoint" "<complete-https-decision-inference-url>" --project MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj
dotnet user-secrets set "DecisionModelEndpointAPIKey" "<decision-api-key>" --project MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj
dotnet user-secrets set "DecisionModelDeploymentName" "<decision-deployment-name>" --project MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj
```

The app posts directly to `DecisionModelEndpoint` without adding a route or API version. Copy the complete Decision inference URL for your deployment. It must accept the Decision API request format (`model`, `state`, `assets`, `questions`); a chat-completions URL is incompatible.

If Content Understanding uses a separate resource, configure both of these values:

```sh
dotnet user-secrets set "ContentUnderstandingEndpoint" "<https-content-understanding-resource-endpoint>" --project MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj
dotnet user-secrets set "ContentUnderstandingAPIKey" "<content-understanding-api-key>" --project MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj
```

Options 3/4 use the dedicated pair if either dedicated setting exists, so supply both. If neither exists, they use the shared pair. A dedicated Document Intelligence resource may not support Content Understanding. If you only use Content Understanding with its dedicated pair, the shared secrets are unnecessary.

**For extraction only:** choose option `5` and enter `false`. This disables both classification and clipping repair for all four processing options, without requiring Decision model credentials.

### 4. Add PDFs and run

Put PDFs directly in [MultiModalDocumentProcessing/Docs/](MultiModalDocumentProcessing/Docs/), alongside or in place of the bundled documents. The project copies `Docs/` into the build output. At runtime, the app processes top-level `.pdf` files in filename order; it does not scan subfolders.

```sh
dotnet run --project MultiModalDocumentProcessing/MultiModalDocumentProcessing.csproj
```

Choose option `1`, `2`, `3`, or `4` to process every PDF, then inspect the output folders described below. The console reports each saved figure, classification result, crop assessment, and a final processing summary. Enter `0` to exit.

## Menu options

All four processing options use `prebuilt-layout`. When the Decision workflow is enabled, classification and clipping repair follow extraction in **all four options**.

| Option | Menu | What it does | Output folder |
| --- | --- | --- | --- |
| `1` | Azure Document Intelligence (Layout API) | Downloads the figure PNGs returned by Document Intelligence. | `AzureDocumentIntelligence` |
| `2` | Azure Document Intelligence (Layout API with custom padding and footnotes) | Uses Document Intelligence figure regions to render custom crops from the original PDF, including enabled captions, footnotes, and padding. | `AzureDocumentIntelligenceLayoutWithCustom` |
| `3` | Content Understanding (Layout API) | Downloads the figure images returned by Content Understanding as-is, without local cropping. | `ContentUnderstandingLayout` |
| `4` | Content Understanding (Layout API with custom padding and footnotes) | Uses Content Understanding figure regions to render custom crops with enabled captions, footnotes, and padding. | `ContentUnderstandingLayoutWithCustom` |
| `5` | Configure Decision Model Settings | Shows the current setting. Enter `true` to enable classification and clipping repair after extraction, or `false` for extraction only. The choice applies to options 1–4 and is saved for future runs. | — |
| `0` | Exit | Closes the application. | — |

### Where results are saved

Paths are relative to the executable's directory. With the default Debug run above, the output is:

```text
MultiModalDocumentProcessing/bin/Debug/net11.0/
├── Docs/
└── <output-folder>/
    └── Images/
        └── <PDF-name-without-extension>/
            ├── figure-<id>.png
            └── DataVisualizations/
                ├── figure-<id>.png
                └── ReProcessedWithAdditionalPadding/
                    └── figure-<id>.png
```

Every extracted figure is retained in the PDF's image folder. `DataVisualizations/` contains accepted copies at their original extracted resolution. `ReProcessedWithAdditionalPadding/` contains figures whose PDF crop was successfully expanded. These subfolders are created as needed. Figures with multiple rendered source regions receive suffixes such as `-1` and `-2`.

On reruns with the Decision workflow enabled, the app clears generated `figure-*.png` accepted copies and repairs for each processed PDF before rebuilding them. Extracted images are overwritten by matching filename, but their folder is not fully cleaned; old extracted files can remain. The runtime `Docs/` folder can also retain PDFs removed from the source folder; remove stale build-output copies when changing the input set.

## Configuration

Edit [MultiModalDocumentProcessing/appsettings.json](MultiModalDocumentProcessing/appsettings.json) for processing behavior. These are the checked-in settings:

```json
{
  "CustomCrop": {
    "PaddingPoints": 12,
    "IncludeCaption": true,
    "IncludeFootnotes": true
  },
  "DecisionModel": {
    "DataVisualizationClassifier": true,
    "DataVisualizationClassifierThreshhold": 0.7,
    "DataVisualizationClippingThreshold": 0.7,
    "DataVisualizationAdditionalPaddingPercent": 5
  }
}
```

| Setting | Effect |
| --- | --- |
| `CustomCrop:PaddingPoints` | Adds this many PDF points to every crop edge in options 2/4. One point is 1/72 inch; 12 points is 1/6 inch. Must be finite and nonnegative. |
| `CustomCrop:IncludeCaption` | Includes service-identified caption regions on the figure's page in options 2/4. |
| `CustomCrop:IncludeFootnotes` | Includes service-identified footnote regions on the figure's page in options 2/4. |
| `DecisionModel:DataVisualizationClassifier` | Default for classification and the second-pass clipping assessment across all processing options, unless overridden by a saved choice from option `5`. |
| `DecisionModel:DataVisualizationClassifierThreshhold` | An image is accepted only when its data-visualization probability is strictly greater than this value. Must be between 0 and 1. Preserve the existing spelling `Threshhold`. |
| `DecisionModel:DataVisualizationClippingThreshold` | A crop edge is expanded only when its `cut_off` probability is strictly greater than this value. Must be between 0 and 1. |
| `DecisionModel:DataVisualizationAdditionalPaddingPercent` | Percentage of the current crop's height or width added to each flagged edge. Must be finite and positive. |

The app loads `appsettings.json` from the executable directory, then user secrets. User secrets override service and Decision settings. Custom crop settings are read separately from `appsettings.json` only. `.env` files and environment variables are not loaded as application configuration. After editing source settings, restart with `dotnet run` so the updated file is copied to the output.

Option `5` saves only the `true` or `false` choice in `MultiModalDocumentProcessing/decision-model-enabled.txt` under the OS's per-user local application data directory. The saved choice overrides `DecisionModel:DataVisualizationClassifier` from both `appsettings.json` and user secrets. Delete the preference file to return to the configured default. Enabling checks the Decision endpoint, key, deployment name, thresholds, and padding locally before saving; it doesn't send a request. The menu doesn't change credentials or edit `appsettings.json`.

## How custom padding works

Options 2/4 start with each figure's bounds and combine them with its enabled caption and footnote regions on the same PDF page. The app converts those bounds to PDF points, expands all four edges by `PaddingPoints`, limits the result to the page boundaries, and renders that rectangle from the original PDF at 300 DPI.

This recovers surrounding PDF content, such as labels or footnotes close to a detected figure. Caption and footnote inclusion depends on associations returned by the extraction service; the app does not search nearby prose for missing associations. Invalid associated regions are skipped with warnings.

## Decision model workflow

```text
PDF → layout analysis → saved figure PNGs → classify each figure
    → accepted copies in DataVisualizations/
    → assess four crop edges → expand flagged edges from the PDF once
    → ReProcessedWithAdditionalPadding/
```

1. **Classify each extracted image.** The app sends the figure with a `noul` yes/no question asking whether it visibly contains a data visualization, quantitative table, or financial analytical visual. Charts, numeric tables, financial statements, and labeled KPI dashboards can qualify. Photos, logos, prose, and diagrams without quantitative data generally do not.
2. **Keep accepted copies.** The response's `answers.data_visualization.noul` value is treated as `P(Yes)`. With the default threshold, only values **greater than 0.7** qualify; exactly `0.7` does not. Accepted figures are copied into `DataVisualizations/`. All extracted originals remain available.
3. **Assess clipping after classification for that PDF finishes.** For each accepted image with usable source PDF geometry, a second request asks four independent `choice` questions: is important content visibly cut off at the top, bottom, left, or right edge? Each question returns probabilities for `cut_off` and `not_cut_off`. Multiple edges can be flagged.
4. **Expand flagged edges once.** An edge is flagged only when `P(cut_off)` exceeds `DataVisualizationClippingThreshold`. The app expands top/bottom by the configured percentage of the current crop's height, and left/right by that percentage of its width. For example, a flagged right edge on a 400-point-wide crop adds 20 points at the default 5%. Expansion stops at the PDF page boundary.
5. **Save the repaired crop separately.** The app renders the expanded rectangle from the original PDF at 300 DPI into `DataVisualizations/ReProcessedWithAdditionalPadding/`. It preserves both the extracted image and its accepted copy. Repair is a single pass, with no reclassification or repeated expansion. If the page boundary prevents any growth, no repaired file is saved.

For model requests, the app normalizes image dimensions to 280–1568 pixels while preserving aspect ratio and uses white margins for very wide or tall figures when needed. It tells the model where the original content sits so those transport margins can be ignored during clipping assessment. This preparation affects the API image only; saved extracted and accepted images keep their original resolution.

The prompts and criteria live in [DataVisualizationClassifier.cs](MultiModalDocumentProcessing/DataVisualizationClassifier.cs) and [DataVisualizationCropRepair.cs](MultiModalDocumentProcessing/DataVisualizationCropRepair.cs). No separate prompt files or model training step are required to run this workflow.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| The selected run asks for missing secrets | Configure the exact names above. Decision settings are required for every option unless classification is disabled. For dedicated Content Understanding settings, provide both endpoint and key. |
| Invalid endpoint, HTTP 401/403, or HTTP 404 | Use an HTTPS endpoint and the key belonging to that resource. Confirm the resource supports the selected service and API version. For Decision requests, verify the complete inference URL and deployment name. |
| `Docs folder was not found` or no PDFs are found | Put PDFs directly in the project's `Docs/` folder and build/run again. Check `bin/Debug/net11.0/Docs/`, which is the default runtime input folder. |
| Figures are saved, but none appear in `DataVisualizations/` | Check classification messages. Images may be below the threshold, or the request/response may have failed. Per-image classification failures preserve the extracted image and processing continues. |
| An accepted figure has no repaired copy | No edge may exceed the clipping threshold, page bounds may prevent expansion, or source geometry may be missing/ambiguous. A downloaded figure needs unambiguous bounds on one page for repair. Check crop-assessment and repair messages. |
| PDF rendering fails | Check native PDFium/SkiaSharp loading and platform compatibility, especially in containers. Local rendering is used by custom crops (options 2 and 4) and optional crop repair, not by the initial downloads in options 1 and 3. |

Classification and repair failures are logged per image; repair failures preserve the extracted and accepted copies. A document extraction failure is reported for that PDF, and the app continues with the remaining PDFs. After correcting configuration, restart and rerun the same menu option to verify that figures are saved and, when enabled, classification and crop assessment complete.
