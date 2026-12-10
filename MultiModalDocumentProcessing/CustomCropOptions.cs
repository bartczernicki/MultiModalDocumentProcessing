using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace MultiModalDocumentProcessing;

internal sealed record CustomCropOptions(
    double PaddingPoints = 6,
    bool IncludeCaption = true,
    bool IncludeFootnotes = true)
{
    // Validate shared crop settings before the custom modes make an analysis request.
    public static CustomCropOptions FromConfiguration(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection("CustomCrop");
        double padding = 6;
        string? paddingValue = section[nameof(PaddingPoints)];

        if (paddingValue is not null &&
            (!double.TryParse(paddingValue, NumberStyles.Float, CultureInfo.InvariantCulture, out padding) ||
             !double.IsFinite(padding) || padding < 0))
        {
            throw new FormatException("CustomCrop:PaddingPoints must be a finite, nonnegative number.");
        }

        return new CustomCropOptions(padding,
            ReadBoolean(section, nameof(IncludeCaption)),
            ReadBoolean(section, nameof(IncludeFootnotes)));
    }

    private static bool ReadBoolean(IConfigurationSection section, string name)
    {
        string? value = section[name];

        if (value is null)
        {
            return true;
        }

        if (!bool.TryParse(value, out bool enabled))
        {
            throw new FormatException($"CustomCrop:{name} must be true or false.");
        }

        return enabled;
    }
}
