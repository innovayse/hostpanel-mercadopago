using System.Text;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>
/// Finds and reads the files of the repository that the release and listing tests check, and reads the size of a WebP
/// image, in one place.
/// </summary>
internal static class PluginFiles
{
    /// <summary>
    /// The shortest valid WebP file: the 12 byte RIFF header, a chunk header and the size fields read below.
    /// </summary>
    private const int MinWebpLength = 30;

    /// <summary>Where the format tag <c>WEBP</c> starts in the RIFF header.</summary>
    private const int WebpFormatOffset = 8;

    /// <summary>Where the tag of the first chunk starts.</summary>
    private const int WebpChunkOffset = 12;

    /// <summary>
    /// Where the width of a lossy (<c>VP8 </c>) image starts, as a 16 bit value with 14 significant bits.
    /// </summary>
    private const int LossyWidthOffset = 26;

    /// <summary>
    /// Where the height of a lossy (<c>VP8 </c>) image starts, as a 16 bit value with 14 significant bits.
    /// </summary>
    private const int LossyHeightOffset = 28;

    /// <summary>
    /// Where the packed size of a lossless (<c>VP8L</c>) image starts: 14 bits of width minus one, then height.
    /// </summary>
    private const int LosslessSizeOffset = 21;

    /// <summary>
    /// Where the 24 bit width minus one of an extended (<c>VP8X</c>) image starts; the height follows it.
    /// </summary>
    private const int ExtendedWidthOffset = 24;

    /// <summary>Where the 24 bit height minus one of an extended (<c>VP8X</c>) image starts.</summary>
    private const int ExtendedHeightOffset = 27;

    /// <summary>The mask of the 14 significant bits of a lossy or lossless size field.</summary>
    private const int SizeMask = 0x3FFF;

    /// <summary>How many bits the height is shifted by in the packed size of a lossless image.</summary>
    private const int LosslessHeightShift = 14;

    /// <summary>
    /// Finds the repository root: the nearest folder above the test output that holds a solution file.
    /// </summary>
    /// <returns>The repository root folder.</returns>
    /// <exception cref="InvalidOperationException">No solution file was found above the test output.</exception>
    public static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }

    /// <summary>Reads the text of the manifest as written in the repository.</summary>
    /// <returns>The content of <c>plugin.json</c>.</returns>
    public static string ReadManifestText()
    {
        return File.ReadAllText(
            Path.Combine(RepositoryRoot(), "src", "Innovayse.Hostpanel.Plugins.MercadoPago", "plugin.json"));
    }

    /// <summary>Reads the manifest as written in the repository.</summary>
    /// <returns>The parsed manifest; the caller disposes it.</returns>
    public static JsonDocument ReadManifest()
    {
        return JsonDocument.Parse(ReadManifestText());
    }

    /// <summary>Reads the pixel size of a WebP image from its header.</summary>
    /// <param name="bytes">The file content.</param>
    /// <returns>
    /// The width and height, or <see langword="null"/> when the content is not a lossy, lossless or extended WebP image
    /// with a readable header.
    /// </returns>
    public static (int Width, int Height)? ReadWebpSize(byte[] bytes)
    {
        if (bytes.Length < MinWebpLength
            || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF"
            || Encoding.ASCII.GetString(bytes, WebpFormatOffset, 4) != "WEBP")
        {
            return null;
        }

        switch (Encoding.ASCII.GetString(bytes, WebpChunkOffset, 4))
        {
            case "VP8 ":
                return (
                    BitConverter.ToUInt16(bytes, LossyWidthOffset) & SizeMask,
                    BitConverter.ToUInt16(bytes, LossyHeightOffset) & SizeMask);
            case "VP8L":
                var bits = BitConverter.ToUInt32(bytes, LosslessSizeOffset);
                return ((int)(bits & SizeMask) + 1, (int)((bits >> LosslessHeightShift) & SizeMask) + 1);
            case "VP8X":
                return (ReadUInt24(bytes, ExtendedWidthOffset) + 1, ReadUInt24(bytes, ExtendedHeightOffset) + 1);
            default:
                return null;
        }
    }

    /// <summary>Reads a 24 bit little endian value.</summary>
    /// <param name="bytes">The file content.</param>
    /// <param name="offset">Where the three bytes start.</param>
    /// <returns>The value.</returns>
    private static int ReadUInt24(byte[] bytes, int offset)
    {
        return bytes[offset] | (bytes[offset + 1] << 8) | (bytes[offset + 2] << 16);
    }
}
