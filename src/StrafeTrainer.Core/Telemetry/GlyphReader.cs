using System.Diagnostics.CodeAnalysis;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Reads the fixed-pitch 2560x1440 showpos HUD from an unscaled grayscale crop.</summary>
public static class GlyphReader
{
    /// <summary>Top of the crop in physical client pixels. The left edge is zero.</summary>
    public const int Top = 340;
    /// <summary>Number of bytes in each packed grayscale row.</summary>
    public const int Width = 760;
    /// <summary>Number of rows, excluding the player name and optional clock.</summary>
    public const int Height = 128;

    private const int Pitch = 23;
    private const int Area = Pitch * 24;
    private const string Alphabet = "0123456789.-()pav";
    private static readonly int[][] Ink = LoadMasks();

    /// <summary>Reads a packed crop. Confidence is the weakest accepted glyph correlation, not a probability.</summary>
    public static bool TryRead(ReadOnlySpan<byte> pixels, double timestamp, MovementSample? previous,
        [NotNullWhen(true)] out MovementSample? sample, out double confidence)
    {
        sample = null;
        confidence = 0;
        if (pixels.Length != Width * Height)
        {
            return false;
        }

        Span<char> text = stackalloc char[100];
        var length = 0;
        var minimum = 1.0;
        for (var row = 0; row < 3; row++)
        {
            var start = (13 + 43 * row) * Width + 2;
            if (Recognize(pixels, start, out var labelScore) != "pav"[row])
            {
                return false;
            }

            minimum = Math.Min(minimum, labelScore);
            var label = row switch { 0 => "pos: ", 1 => "\nang: ", _ => "\nvel: " };
            label.CopyTo(text[length..]);
            length += label.Length;
            for (var column = 6; column < 32; column++)
            {
                var glyph = Recognize(pixels, start + column * Pitch, out var score);
                if (glyph == ' ')
                {
                    if (text[length - 1] == ' ')
                    {
                        break;
                    }
                }
                else
                {
                    minimum = Math.Min(minimum, score);
                }

                text[length++] = glyph;
                if (glyph == ')')
                {
                    break;
                }
            }

            if (text[length - 1] == ' ')
            {
                length--;
            }
        }

        if (!ShowposParser.TryParse(new string(text[..length]), timestamp, previous, out sample))
        {
            return false;
        }

        confidence = minimum;
        return true;
    }

    private static char Recognize(ReadOnlySpan<byte> pixels, int start, out double score)
    {
        Span<int> values = stackalloc int[Area];
        var sum = 0;
        var squares = 0;
        for (var i = 0; i < Area; i++)
        {
            var index = start + i / Pitch * Width + i % Pitch;
            var value = Math.Max(0, pixels[index] - 100);
            values[i] = value;
            sum += value;
            squares += value * value;
        }

        score = 0;
        var variance = squares - (double)sum * sum / Area;
        if (variance < 25000)
        {
            return ' ';
        }

        // Centered correlation with a binary mask needs only the sum over its ink pixels.
        var best = ' ';
        var second = 0.0;
        for (var i = 0; i < Ink.Length; i++)
        {
            var mask = Ink[i];
            var inkSum = 0;
            foreach (var index in mask)
            {
                inkSum += values[index];
            }

            var fraction = (double)mask.Length / Area;
            var similarity = (inkSum - sum * fraction) / Math.Sqrt(variance * mask.Length * (1 - fraction));
            if (similarity > score)
            {
                second = score;
                score = similarity;
                best = Alphabet[i];
            }
            else
            {
                second = Math.Max(second, similarity);
            }
        }

        return score < 0.52 || score - second < 0.06 ? ' ' : best;
    }

    private static int[][] LoadMasks()
    {
        using var stream = typeof(GlyphReader).Assembly.GetManifestResourceStream(
            "StrafeTrainer.Core.Telemetry.Showpos1440.mask") ?? throw new InvalidDataException("Missing HUD masks.");
        var mask = new byte[Area];
        var result = new int[Alphabet.Length][];
        for (var i = 0; i < result.Length; i++)
        {
            stream.ReadExactly(mask);
            result[i] = Enumerable.Range(0, Area).Where(j => mask[j] != 0).ToArray();
        }

        return result;
    }
}
