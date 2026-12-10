using System.Drawing;
using SkiaSharp;

namespace MultiModalDocumentProcessing;

internal sealed record PreparedDecisionModelImage(byte[] Bytes, int Width, int Height, RectangleF ContentBounds);

internal static class DecisionModelImage
{
    private const int MinimumDimension = 280;
    private const int MaximumDimension = 1568;

    public static byte[] Prepare(byte[] imageBytes) => PrepareWithFrame(imageBytes).Bytes;

    // Normalize model input only; retain the content rectangle for clipping assessments.
    public static PreparedDecisionModelImage PrepareWithFrame(byte[] imageBytes)
    {
        ReadOnlySpan<byte> pngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

        if (!imageBytes.AsSpan().StartsWith(pngSignature))
        {
            throw new InvalidDataException("The classification image must be a valid PNG.");
        }

        using SKData sourceData = SKData.CreateCopy(imageBytes);
        using SKCodec? codec = SKCodec.Create(sourceData);

        if (codec is null)
        {
            throw new InvalidDataException("The classification PNG could not be decoded.");
        }

        using SKBitmap? source = SKBitmap.Decode(codec);

        if (source is null || source.Width <= 0 || source.Height <= 0)
        {
            throw new InvalidDataException("The classification PNG could not be decoded.");
        }

        if (source.Width is >= MinimumDimension and <= MaximumDimension &&
            source.Height is >= MinimumDimension and <= MaximumDimension)
        {
            return new PreparedDecisionModelImage(imageBytes, source.Width, source.Height,
                new RectangleF(0, 0, source.Width, source.Height));
        }

        double scale = Math.Min((double)MaximumDimension / Math.Max(source.Width, source.Height),
            Math.Max(1, (double)MinimumDimension / Math.Min(source.Width, source.Height)));
        int width = Math.Clamp((int)Math.Round(source.Width * scale), 1, MaximumDimension);
        int height = Math.Clamp((int)Math.Round(source.Height * scale), 1, MaximumDimension);

        // Fit the API limits without cropping; white margins handle very wide or tall figures.
        int canvasWidth = Math.Max(MinimumDimension, width);
        int canvasHeight = Math.Max(MinimumDimension, height);
        using var bitmap = new SKBitmap(canvasWidth, canvasHeight);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using SKImage image = SKImage.FromBitmap(source);
        var destination = SKRect.Create((canvasWidth - width) / 2f, (canvasHeight - height) / 2f, width, height);
        canvas.DrawImage(image, destination, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        canvas.Flush();

        using SKImage preparedImage = SKImage.FromBitmap(bitmap);
        using SKData? encoded = preparedImage.Encode(SKEncodedImageFormat.Png, 100);
        byte[] preparedBytes = encoded?.ToArray() ??
            throw new InvalidDataException("The classification PNG could not be encoded.");
        return new PreparedDecisionModelImage(preparedBytes, canvasWidth, canvasHeight,
            new RectangleF(destination.Left, destination.Top, destination.Width, destination.Height));
    }
}
