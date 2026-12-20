using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Validates Deadlock's three numeric showpos rows and their capture time.</summary>
public static partial class ShowposParser
{
    [GeneratedRegex(@"\Apos: +(-?[0-9]{1,5}\.[0-9]{2}) (-?[0-9]{1,5}\.[0-9]{2}) (-?[0-9]{1,5}\.[0-9]{2})\nang: +(-?[0-9]{1,3}\.[0-9]{2}) (-?[0-9]{1,3}\.[0-9]{2}) (-?[0-9]{1,3}\.[0-9]{2})\nvel: +([0-9]{1,4}\.[0-9]{2}) \(([0-9]{1,4}\.[0-9]{2})\)\z")]
    private static partial Regex Rows();

    /// <summary>Parses LF-separated rows, rejecting malformed, out-of-range or discontinuous frames.</summary>
    /// <param name="text">Position, angles and velocity rows, without the name or tick readout.</param>
    /// <param name="timestamp">Monotonic time in seconds.</param>
    /// <param name="previous">Last accepted sample from this capture, or null after a reset.</param>
    /// <param name="sample">Validated reading, or null on rejection.</param>
    public static bool TryParse(string text, double timestamp, MovementSample? previous,
        [NotNullWhen(true)] out MovementSample? sample)
    {
        sample = null;
        if (!double.IsFinite(timestamp) || timestamp < 0 || text.Length > 128)
        {
            return false;
        }

        var match = Rows().Match(text);
        if (!match.Success)
        {
            return false;
        }

        double Value(int i) => double.Parse(match.Groups[i].ValueSpan, CultureInfo.InvariantCulture);
        var position = new Vector3D(Value(1), Value(2), Value(3));
        var yaw = Value(5);
        if (Math.Abs(Value(4)) > 90 || Math.Abs(yaw) > 360 || Math.Abs(Value(6)) > 180)
        {
            return false;
        }

        if (previous is not null)
        {
            var dt = timestamp - previous.Timestamp;
            // Allow one tick of display jitter. Reacquire after a gap rather than following a teleport.
            if (dt <= 0 || (dt < 0.1 && (position - previous.Position).Length > 3000 * (dt + 1.0 / 64)))
            {
                return false;
            }
        }

        sample = new MovementSample(timestamp, position, Angles.Wrap180(yaw), null, Value(7))
        {
            ParenthesizedSpeed = Value(8),
        };
        return true;
    }
}
