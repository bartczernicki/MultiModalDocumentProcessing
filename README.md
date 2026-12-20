# MultiModal Document Processing

**Table of contents**

- [Examples of improved Data Visualization Extraction](#examples-of-improved-data-visualization-extraction)
- [Getting started](#getting-started)
- [Menu options](#menu-options)
- [Configuration](#configuration)
- [How custom padding works](#how-custom-padding-works)
- [Decision model workflow](#decision-model-workflow)
- [Troubleshooting](#troubleshooting)

Document segmentation patterns in services like Azure Document Intelligence / Content Understanding can detect charts, figures, and infographics in documents. Sometime the logic can return the segment without capturing the complete image and return a cropped image. If the crop cuts off a title, axis label, legend, or footnote, search systems can miss the right figure or retrieve it without the context needed to interpret it accurately.

This .NET console app compares figure extraction with Azure Document Intelligence and Azure Content Understanding. It makes enhancements to the default processing by: 
* Using custom padding to preserve the full image
* Includes detected captions and footnotes and add these to the image for additional context
* Can use a Decision model to both classify an incomplete data visualization & which image sides should be expanded for repair 

## Examples of improved Data Visualization Extraction

Keeping chart titles, labels, units, legends, and footnotes with the figure preserves context for search. When the figures are indexed with image descriptions or multimodal embeddings, tools like [Foundry IQ](https://learn.microsoft.com/azure/search/multimodal-search-overview) can use that context to find relevant charts and retrieve the details that explain them.

Find each figure in `Images/<PDF-name-without-extension>/` inside the [option's output folder](#menu-options) under `MultiModalDocumentProcessing/bin/Debug/net11.0/`. Decision repairs are saved under `DataVisualizations/ReProcessedWithAdditionalPadding/` in the same document folder.

### Page 18: Gross leverage ratio bridge (`figure-18.1.png`)

Source: [1Q25 Earnings Presentation](MultiModalDocumentProcessing/Docs/1Q25%20Earnings%20Presentation%20-%20FINAL.pdf).

| Saved output | Local preview | What changed |
| --- | --- | --- |
| **1. Document Intelligence** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/AzureDocumentIntelligence/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/figure-18.1.png" width="204" alt="Opening 3.6x bar only"> | Captures only the opening `3.6x` bar, without the rest of the bridge or the financial rows below it. |
| **2. Document Intelligence with custom padding and footnotes** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/AzureDocumentIntelligenceLayoutWithCustom/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/figure-18.1.png" width="360" alt="Chart title above the opening bar"> | Restores the title relative to option 1 but still shows only the opening bar. |
| **3. Content Understanding** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayout/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/figure-18.1.png" width="360" alt="Full bridge chart and financial rows without the title"> | Captures the full bridge and the gross debt and EBITDA rows, but not the chart title. |
| **4. Content Understanding with custom padding and footnotes** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayoutWithCustom/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/figure-18.1.png" width="360" alt="Padded bridge chart with the title clipped at the top"> | Adds space around the chart and financial rows, but the top edge still cuts off the title. |
| **Decision repair after option 4** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayoutWithCustom/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/DataVisualizations/ReProcessedWithAdditionalPadding/figure-18.1.png" width="360" alt="Full bridge chart with the restored Gross Leverage Ratio Bridge title"> | Expands the top edge enough to restore the full **Gross Leverage Ratio Bridge** title. |

### Page 13: Annualized SaaS revenue (`figure-13.2.png`)

Source: [1Q25 Earnings Presentation](MultiModalDocumentProcessing/Docs/1Q25%20Earnings%20Presentation%20-%20FINAL.pdf).

| Saved output | Local preview | What changed |
| --- | --- | --- |
| **1. Document Intelligence** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/AzureDocumentIntelligence/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/figure-13.2.png" width="360" alt="Revenue bars without the growth callout and with part of a neighboring row"> | Captures the bars but misses the `+14%` growth callout and includes part of a neighboring percentage row. |
| **2. Document Intelligence with custom padding and footnotes** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/AzureDocumentIntelligenceLayoutWithCustom/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/figure-13.2.png" width="360" alt="Revenue bars with the full growth arrow but a clipped callout"> | Includes the full growth arrow and part of the callout, but still clips the callout and includes part of the neighboring percentage row. |
| **3. Content Understanding** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayout/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/figure-13.2.png" width="360" alt="Revenue bars with the full 14% growth callout but no title"> | Captures the full growth callout and leaves out the neighboring percentage row. The chart title is still missing. |
| **4. Content Understanding with custom padding and footnotes** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayoutWithCustom/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/figure-13.2.png" width="360" alt="Padded revenue chart with the title clipped at the top"> | Adds space around the plot and reaches the bottom of the chart title, which remains clipped. |
| **Decision repair after option 4** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayoutWithCustom/Images/1Q25%20Earnings%20Presentation%20-%20FINAL/DataVisualizations/ReProcessedWithAdditionalPadding/figure-13.2.png" width="360" alt="Revenue chart with the restored Annualized SaaS Revenue title and units"> | Expands the top edge enough to restore the full **Annualized SaaS Revenue (US$ millions)** title, including the units. |

### Page 25: NVIDIA performance/cost frontier (`figure-25.1.png`)

Source: [NVIDIA Fall 2026 presentation](MultiModalDocumentProcessing/Docs/NVIDIA_Fall-2026-NDR_Final.pdf).

| Saved output | Local preview | What changed |
| --- | --- | --- |
| **1. Document Intelligence** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/AzureDocumentIntelligence/Images/NVIDIA_Fall-2026-NDR_Final/figure-25.1.png" width="360" alt="NVIDIA performance/cost plot without its title or subtitle"> | Captures the plot and axis labels but leaves out the title and subtitle. |
| **2. Document Intelligence with custom padding and footnotes** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/AzureDocumentIntelligenceLayoutWithCustom/Images/NVIDIA_Fall-2026-NDR_Final/figure-25.1.png" width="360" alt="NVIDIA chart with its title, subtitle, and Model Evaluation label"> | Includes the title and subtitle as well as the **Model Evaluation** section label above them. |
| **3. Content Understanding** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayout/Images/NVIDIA_Fall-2026-NDR_Final/figure-25.1.png" width="360" alt="Content Understanding crop of the NVIDIA plot without the heading"> | Also captures the plot without the title or subtitle. |
| **4. Content Understanding with custom padding and footnotes** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayoutWithCustom/Images/NVIDIA_Fall-2026-NDR_Final/figure-25.1.png" width="360" alt="NVIDIA crop with the subtitle visible and the title clipped"> | Includes the **Performance to API Price** subtitle, but still clips the title at the top. |
| **Decision repair after option 4** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayoutWithCustom/Images/NVIDIA_Fall-2026-NDR_Final/DataVisualizations/ReProcessedWithAdditionalPadding/figure-25.1.png" width="360" alt="NVIDIA chart with the restored Breaking the Performance/Cost Frontier title"> | Expands the top edge to restore the full **Breaking the Performance/Cost Frontier** title. |

### Page 3: Amazon net sales and foreign-exchange footnote (`figure-3.1.png`)

Source: [Amazon Q3 Earnings](MultiModalDocumentProcessing/Docs/Amazon%20Q3%20Earnings.pdf).

| Saved output | Local preview | What changed |
| --- | --- | --- |
| **1. Document Intelligence** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/AzureDocumentIntelligence/Images/Amazon%20Q3%20Earnings/figure-3.1.png" width="360" alt="Amazon net sales bars and segment pie without the foreign-exchange footnote"> | Captures the bars and segment pie together. The growth callout references a footnote that is outside the crop. |
| **2. Document Intelligence with custom padding and footnotes** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/AzureDocumentIntelligenceLayoutWithCustom/Images/Amazon%20Q3%20Earnings/figure-3.1.png" width="360" alt="Amazon net sales charts with the foreign-exchange footnote below them"> | Keeps both charts and includes the footnote explaining how the foreign-exchange adjustment is calculated. |
| **3. Content Understanding** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayout/Images/Amazon%20Q3%20Earnings/figure-3.1.png" width="360" alt="Amazon net sales bar chart with the growth callout"> | Isolates the quarterly bars and growth callout. The segment pie is a separate `figure-3.2.png`. |
| **4. Content Understanding with custom padding and footnotes** | <img src="MultiModalDocumentProcessing/bin/Debug/net11.0/ContentUnderstandingLayoutWithCustom/Images/Amazon%20Q3%20Earnings/figure-3.1.png" width="360" alt="Amazon net sales bars with the right edge of the segment pie clipped"> | Expands into the segment pie, but leaves out the rightmost segment value and the footnote. |

No Decision repair was saved for the Amazon example. Option 2 is an alternative to option 4, not another step after it. To reproduce a repair comparison, enable the Decision model with option 5 before running the corresponding processing option. A repair is saved only if a flagged edge can be expanded.

### Additional examples from public PDFs

Each example shows all four processing options. Decision repair appears as a separate row only when the app saved a repaired copy. The previews come from the app's saved output; the bundled source PDFs are unchanged:

- National Center for Health Statistics, July 2024: [Walking for Leisure and Transportation Among Adults: United States, 2022](MultiModalDocumentProcessing/Docs/NCHS-Data-Brief-504-Walking.pdf) ([original PDF](https://www.cdc.gov/nchs/data/databriefs/db504.pdf), [public-domain record](https://stacks.cdc.gov/view/cdc/158783)).
- U.S. Energy Information Administration, January 2020: [Annual Energy Outlook 2020 Infographics](MultiModalDocumentProcessing/Docs/EIA-Annual-Energy-Outlook-2020-Infographics.pdf) ([original PDF](https://www.eia.gov/outlooks/aeo/pdf/AEO2020%20Full%20Infographics.pdf), [reuse policy](https://www.eia.gov/about/copyrights_reuse.php)).

#### NCHS page 1: Walking for leisure by demographic group (`figure-1.1.png`)

| Saved output | Preview | What changed |
| --- | --- | --- |
| **1. Document Intelligence** | <img src="docs/figure-examples/nchs-figure-1.1-option-1.png" width="360" alt="Bar chart with footnote markers but no title or notes"> | Keeps the bars and superscripts but omits the title and the notes that explain the statistical comparisons. |
| **2. Document Intelligence with custom padding and footnotes** | <img src="docs/figure-examples/nchs-figure-1.1-option-2.png" width="360" alt="Bar chart with the statistical notes restored and the first line of the title clipped"> | Includes the significance notes and survey source, but the first line of the title is still clipped. |
| **3. Content Understanding** | <img src="docs/figure-examples/nchs-figure-1.1-option-3.png" width="360" alt="Demographic bar chart without its title or significance notes"> | Also keeps the bars and superscripts without the title or the notes below the chart. |
| **4. Content Understanding with custom padding and footnotes** | <img src="docs/figure-examples/nchs-figure-1.1-option-4.png" width="360" alt="Demographic bar chart with the full title, significance notes, and survey source"> | Captures the full title, significance notes, and survey source in the initial crop. |
| **Decision repair after option 2** | <img src="docs/figure-examples/nchs-figure-1.1-option-2-repair.png" width="360" alt="Bar chart with its full walking-for-leisure title and statistical notes"> | Restores the full title, including what was measured: walking for leisure in the preceding seven days. |

#### NCHS page 2: Walking for leisure by income and education (`figure-2.1.png`)

| Saved output | Preview | What changed |
| --- | --- | --- |
| **1. Document Intelligence** | <img src="docs/figure-examples/nchs-figure-2.1-option-1.png" width="360" alt="Income and education bars without the title or federal poverty level definition"> | Keeps the bars and category labels but omits the title and the definition of `FPL`. |
| **2. Document Intelligence with custom padding and footnotes** | <img src="docs/figure-examples/nchs-figure-2.1-option-2.png" width="360" alt="Income and education bar chart with the title and footnotes"> | Includes the full title, the definition of `FPL`, and the significance notes for both trends. |
| **3. Content Understanding** | <img src="docs/figure-examples/nchs-figure-2.1-option-3.png" width="360" alt="Bars labeled with FPL percentages without the caption or FPL definition"> | Shows income and education groups, but the reader cannot tell what `FPL` means from the image. |
| **4. Content Understanding with custom padding and footnotes** | <img src="docs/figure-examples/nchs-figure-2.1-option-4.png" width="360" alt="Bar chart with its full title and the definition of federal poverty level below it"> | Keeps the title and footnotes, including the definition of `FPL` (federal poverty level) and the significance of the two trends. |

#### EIA page 3: Natural gas trade (`figure-3.7.png`)

| Saved output | Preview | What changed |
| --- | --- | --- |
| **1. Document Intelligence** | <img src="docs/figure-examples/eia-figure-3.7-option-1.png" width="360" alt="Natural gas trade chart with the export callout cut off at the top and right"> | Keeps the chart, but the top and right edges cut off the explanation for projected export growth. |
| **2. Document Intelligence with custom padding and footnotes** | <img src="docs/figure-examples/eia-figure-3.7-option-2.png" width="360" alt="Natural gas trade chart with the right edge of the callout recovered but its opening missing"> | Recovers the right edge of the callout, including the explanation that export facilities deliver domestic production to global markets. Its opening is still missing. |
| **3. Content Understanding** | <img src="docs/figure-examples/eia-figure-3.7-option-3.png" width="360" alt="Natural gas trade plot without the title or units and with only the end of the callout"> | Shows the plot and series labels but omits the title and units and leaves only the last line of the callout. |
| **4. Content Understanding with custom padding and footnotes** | <img src="docs/figure-examples/eia-figure-3.7-option-4.png" width="360" alt="Natural gas trade plot with more of the callout but no title or units"> | Includes more of the callout, but not its opening or the chart title and units. |
| **Decision repair after option 2** | <img src="docs/figure-examples/eia-figure-3.7-option-2-repair.png" width="360" alt="Natural gas trade chart with the opening about net exports visible at the top edge"> | Recovers enough of the opening to identify the callout as being about U.S. net exports, though the top of the first line remains clipped. |
| **Decision repair after option 4** | <img src="docs/figure-examples/eia-figure-3.7-option-4-repair.png" width="360" alt="Natural gas trade plot with another partial line of the callout visible"> | Recovers part of another line about export facilities. The opening, chart title, and units remain outside the crop. |

#### EIA page 4: Energy-related carbon dioxide emissions by sector (`figure-4.3.png`)

| Saved output | Preview | What changed |
| --- | --- | --- |
| **1. Document Intelligence** | <img src="docs/figure-examples/eia-figure-4.3-option-1.png" width="360" alt="Stacked emissions bars without the title or units and with clipped sector labels"> | Omits the title and units and cuts off the ends of the transportation and electric power labels. |
| **2. Document Intelligence with custom padding and footnotes** | <img src="docs/figure-examples/eia-figure-4.3-option-2.png" width="360" alt="Emissions chart with full sector labels and readable units but no title"> | Recovers the full sector labels and makes the units readable at the top. The title remains outside the crop. |
| **3. Content Understanding** | <img src="docs/figure-examples/eia-figure-4.3-option-3.png" width="360" alt="Emissions plot without the title or units and with clipped sector labels"> | Keeps the stacked bars and the 2050 callout, but omits the title and units and clips the same right-hand labels. |
| **4. Content Understanding with custom padding and footnotes** | <img src="docs/figure-examples/eia-figure-4.3-option-4.png" width="360" alt="Emissions chart with units and sector labels restored but the title clipped"> | Preserves the full sector labels and the unit, billion metric tons of carbon dioxide. The title is still clipped. |
| **Decision repair after option 2** | <img src="docs/figure-examples/eia-figure-4.3-option-2-repair.png" width="360" alt="Document Intelligence emissions chart with the full end-use sector title restored"> | Restores the full title above the units and sector labels. |
| **Decision repair after option 4** | <img src="docs/figure-examples/eia-figure-4.3-option-4-repair.png" width="360" alt="Emissions chart with the full end-use sector title, units, and labels"> | Restores the complete title, making it clear that the chart groups energy-related emissions by end-use sector. |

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
