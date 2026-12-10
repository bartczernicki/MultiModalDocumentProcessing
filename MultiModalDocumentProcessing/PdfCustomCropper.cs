using System.Drawing;
using PDFtoImage;

namespace MultiModalDocumentProcessing;

internal readonly record struct PdfCropRegion(
    int PageNumber,
    RectangleF BoundsInInches,
    bool IsWholePage = false);

internal readonly record struct PdfImageCrop(int PageNumber, RectangleF BoundsInPoints);

internal sealed class PdfCustomCropper
{
    private readonly Stream stream;
    private (double Width, double Height)[]? pageSizes;

    public PdfCustomCropper(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        this.stream = stream;
    }

    // Optional caption/footnote regions must overlap a real page before expanding the crop.
    public bool IsUsableRegion(PdfCropRegion region)
    {
        if (region.IsWholePage || !HasValidBounds(region.BoundsInInches) ||
            !TryGetPageSize(region.PageNumber, out double width, out double height))
        {
            return false;
        }

        RectangleF bounds = region.BoundsInInches;
        return bounds.X * 72d < width && bounds.Y * 72d < height &&
            ((double)bounds.X + bounds.Width) * 72 > 0 &&
            ((double)bounds.Y + bounds.Height) * 72 > 0;
    }

    // Combine same-page regions and render a padded crop from the original PDF.
    public void SavePng(string imagePath, PdfCropRegion figureRegion,
        IEnumerable<PdfCropRegion> associatedRegions, double paddingPoints)
    {
        SavePng(imagePath, ResolveCrop(figureRegion, associatedRegions, paddingPoints));
    }

    // Retain the exact padded, page-clamped rectangle for later directional repairs.
    public PdfImageCrop ResolveCrop(PdfCropRegion figureRegion,
        IEnumerable<PdfCropRegion> associatedRegions, double paddingPoints)
    {
        if (!double.IsFinite(paddingPoints) || paddingPoints < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(paddingPoints),
                "Padding must be a finite, nonnegative number.");
        }

        if (!TryGetPageSize(figureRegion.PageNumber, out double width, out double height))
        {
            throw new InvalidDataException("A figure has an invalid page or source region.");
        }

        RectangleF clipped;

        if (figureRegion.IsWholePage)
        {
            clipped = RectangleF.FromLTRB(0, 0, (float)width, (float)height);
        }
        else
        {
            RectangleF bounds = figureRegion.BoundsInInches;

            if (!HasValidBounds(bounds))
            {
                throw new InvalidDataException("A figure has an invalid page or source region.");
            }

            double left = bounds.X;
            double top = bounds.Y;
            double right = (double)bounds.X + bounds.Width;
            double bottom = (double)bounds.Y + bounds.Height;

            foreach (PdfCropRegion associatedRegion in associatedRegions)
            {
                if (associatedRegion.PageNumber != figureRegion.PageNumber || !IsUsableRegion(associatedRegion))
                {
                    continue;
                }

                RectangleF associatedBounds = associatedRegion.BoundsInInches;
                left = Math.Min(left, associatedBounds.X);
                top = Math.Min(top, associatedBounds.Y);
                right = Math.Max(right, (double)associatedBounds.X + associatedBounds.Width);
                bottom = Math.Max(bottom, (double)associatedBounds.Y + associatedBounds.Height);
            }

            // Convert inches to PDF points, pad every edge, then clip to the page.
            left = Math.Clamp(left * 72 - paddingPoints, 0, width);
            top = Math.Clamp(top * 72 - paddingPoints, 0, height);
            right = Math.Clamp(right * 72 + paddingPoints, 0, width);
            bottom = Math.Clamp(bottom * 72 + paddingPoints, 0, height);
            clipped = RectangleF.FromLTRB((float)left, (float)top, (float)right, (float)bottom);
        }

        if (!float.IsFinite(clipped.Width) || !float.IsFinite(clipped.Height) ||
            clipped.Width <= 0 || clipped.Height <= 0)
        {
            throw new InvalidDataException("A figure crop is empty after clamping to the PDF page.");
        }

        return new PdfImageCrop(figureRegion.PageNumber, clipped);
    }

    // Use crop height for vertical padding and crop width for horizontal padding; clamp to the page.
    public PdfImageCrop ExpandCrop(PdfImageCrop crop, double topPercent, double bottomPercent,
        double leftPercent, double rightPercent)
    {
        ValidatePercentage(topPercent, nameof(topPercent));
        ValidatePercentage(bottomPercent, nameof(bottomPercent));
        ValidatePercentage(leftPercent, nameof(leftPercent));
        ValidatePercentage(rightPercent, nameof(rightPercent));
        ValidateCrop(crop, out double pageWidth, out double pageHeight);
        RectangleF bounds = crop.BoundsInPoints;
        float left = leftPercent == 0 ? bounds.Left
            : (float)Math.Clamp(bounds.X - bounds.Width * leftPercent / 100, 0, pageWidth);
        float top = topPercent == 0 ? bounds.Top
            : (float)Math.Clamp(bounds.Y - bounds.Height * topPercent / 100, 0, pageHeight);
        float right = rightPercent == 0 ? bounds.Right
            : (float)Math.Clamp((double)bounds.X + bounds.Width + bounds.Width * rightPercent / 100, 0, pageWidth);
        float bottom = bottomPercent == 0 ? bounds.Bottom
            : (float)Math.Clamp((double)bounds.Y + bounds.Height + bounds.Height * bottomPercent / 100, 0, pageHeight);

        // Preserve exact bounds when page limits block expansion, avoiding false repairs from rounding.
        if (left == bounds.Left && top == bounds.Top && right == bounds.Right && bottom == bounds.Bottom)
        {
            return crop;
        }

        RectangleF expanded = RectangleF.FromLTRB(left, top, right, bottom);
        if (left == bounds.Left && right == bounds.Right)
        {
            expanded.Width = bounds.Width;
        }
        if (top == bounds.Top && bottom == bounds.Bottom)
        {
            expanded.Height = bounds.Height;
        }
        return new PdfImageCrop(crop.PageNumber, expanded);
    }

    public void SavePng(string imagePath, PdfImageCrop crop)
    {
        ValidateCrop(crop, out _, out _);

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            stream.Position = 0;
            Conversion.SavePng(imagePath, stream, page: crop.PageNumber - 1, leaveOpen: true,
                options: new RenderOptions(Dpi: 300, Bounds: crop.BoundsInPoints, DpiRelativeToBounds: true));
            return;
        }

        throw new PlatformNotSupportedException("PDF figure rendering requires Windows, Linux, or macOS.");
    }

    private void ValidateCrop(PdfImageCrop crop, out double pageWidth, out double pageHeight)
    {
        RectangleF bounds = crop.BoundsInPoints;

        if (!TryGetPageSize(crop.PageNumber, out pageWidth, out pageHeight) || !HasValidBounds(bounds) ||
            bounds.X < 0 || bounds.Y < 0 ||
            (double)bounds.X + bounds.Width > pageWidth + 0.001 ||
            (double)bounds.Y + bounds.Height > pageHeight + 0.001)
        {
            throw new InvalidDataException("A figure crop must have valid bounds within its PDF page.");
        }
    }

    private static void ValidatePercentage(double value, string parameterName)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Padding percentages must be finite and nonnegative.");
        }
    }

    // Analysis page numbers are one-based; the cached page-size array is zero-based.
    private bool TryGetPageSize(int pageNumber, out double width, out double height)
    {
        width = 0;
        height = 0;

        if (pageNumber <= 0)
        {
            return false;
        }

        (double Width, double Height)[] sizes = GetPageSizes();

        if (pageNumber > sizes.Length)
        {
            return false;
        }

        (width, height) = sizes[pageNumber - 1];
        return double.IsFinite(width) && double.IsFinite(height) && width > 0 && height > 0;
    }

    // Read actual page dimensions once per PDF; rendering and clamping use the same units.
    private (double Width, double Height)[] GetPageSizes()
    {
        if (pageSizes is not null)
        {
            return pageSizes;
        }

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            stream.Position = 0;
            pageSizes = Conversion.GetPageSizes(stream, leaveOpen: true)
                .Select(size => ((double)size.Width, (double)size.Height))
                .ToArray();
            return pageSizes;
        }

        throw new PlatformNotSupportedException("PDF figure rendering requires Windows, Linux, or macOS.");
    }

    private static bool HasValidBounds(RectangleF bounds) =>
        float.IsFinite(bounds.X) && float.IsFinite(bounds.Y) &&
        float.IsFinite(bounds.Width) && float.IsFinite(bounds.Height) &&
        bounds.Width > 0 && bounds.Height > 0;
}
