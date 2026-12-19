using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>Hashes that decide whether media still fits its text and settings (Story-Media-Plan §5.3, §6.4).</summary>
public static partial class MediaHash
{
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    /// <summary>Line endings and spacing don't count as a change.</summary>
    public static string Normalize(string? text) => Spaces().Replace(text ?? "", " ").Trim();
    public static string OfText(string? text) => Of(Normalize(text));
    public static string Of(params string?[] parts) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))));
}
