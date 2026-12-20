namespace StrafeTrainer.Core.Geometry;

/// <summary>
/// An immutable 2D vector in the horizontal (X/Y) plane of the game world, in Hammer units.
/// </summary>
/// <param name="X">Component along world +X (yaw 0).</param>
/// <param name="Y">Component along world +Y (yaw 90).</param>
public readonly record struct Vector2D(double X, double Y)
{
    /// <summary>The zero vector.</summary>
    public static Vector2D Zero => default;

    /// <summary>Euclidean length.</summary>
    public double Length => Math.Sqrt(LengthSquared);

    /// <summary>Squared Euclidean length.</summary>
    public double LengthSquared => (X * X) + (Y * Y);

    /// <summary>
    /// Direction of the vector as a yaw angle in degrees (-180, 180], counter-clockwise from +X.
    /// Returns 0 for the zero vector.
    /// </summary>
    public double HeadingDegrees => Angles.Wrap180(Angles.ToDegrees(Math.Atan2(Y, X)));

    /// <summary>Creates a unit vector pointing along the given yaw.</summary>
    /// <param name="yawDegrees">Yaw in degrees, counter-clockwise from +X.</param>
    /// <returns>A vector of length 1.</returns>
    public static Vector2D FromYaw(double yawDegrees)
    {
        var radians = Angles.ToRadians(yawDegrees);
        return new Vector2D(Math.Cos(radians), Math.Sin(radians));
    }

    /// <summary>Creates a vector from a length and a yaw.</summary>
    /// <param name="length">Length of the vector.</param>
    /// <param name="yawDegrees">Yaw in degrees, counter-clockwise from +X.</param>
    /// <returns>The vector <c>length · FromYaw(yaw)</c>.</returns>
    public static Vector2D FromPolar(double length, double yawDegrees) => FromYaw(yawDegrees) * length;

    /// <summary>Dot product.</summary>
    /// <param name="other">The other vector.</param>
    /// <returns><c>X·other.X + Y·other.Y</c>.</returns>
    public double Dot(Vector2D other) => (X * other.X) + (Y * other.Y);

    /// <summary>
    /// Z component of the 3D cross product; positive when <paramref name="other"/> is
    /// counter-clockwise from this vector.
    /// </summary>
    /// <param name="other">The other vector.</param>
    /// <returns><c>X·other.Y − Y·other.X</c>.</returns>
    public double Cross(Vector2D other) => (X * other.Y) - (Y * other.X);

    /// <summary>
    /// Returns the vector scaled to length 1, or <see cref="Zero"/> when the length is zero.
    /// </summary>
    /// <returns>The normalized vector.</returns>
    public Vector2D Normalized()
    {
        var length = Length;
        return length > 0.0 ? this / length : Zero;
    }

    /// <summary>Rotates the vector counter-clockwise.</summary>
    /// <param name="degrees">Rotation in degrees; negative rotates clockwise.</param>
    /// <returns>The rotated vector.</returns>
    public Vector2D Rotate(double degrees)
    {
        var radians = Angles.ToRadians(degrees);
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        return new Vector2D((X * cos) - (Y * sin), (X * sin) + (Y * cos));
    }

    /// <summary>Component-wise addition.</summary>
    /// <param name="a">Left operand.</param>
    /// <param name="b">Right operand.</param>
    /// <returns>The sum.</returns>
    public static Vector2D operator +(Vector2D a, Vector2D b) => new(a.X + b.X, a.Y + b.Y);

    /// <summary>Component-wise subtraction.</summary>
    /// <param name="a">Left operand.</param>
    /// <param name="b">Right operand.</param>
    /// <returns>The difference.</returns>
    public static Vector2D operator -(Vector2D a, Vector2D b) => new(a.X - b.X, a.Y - b.Y);

    /// <summary>Negation.</summary>
    /// <param name="a">The vector.</param>
    /// <returns>The vector pointing the opposite way.</returns>
    public static Vector2D operator -(Vector2D a) => new(-a.X, -a.Y);

    /// <summary>Scalar multiplication.</summary>
    /// <param name="a">The vector.</param>
    /// <param name="scale">The scale factor.</param>
    /// <returns>The scaled vector.</returns>
    public static Vector2D operator *(Vector2D a, double scale) => new(a.X * scale, a.Y * scale);

    /// <summary>Scalar multiplication.</summary>
    /// <param name="scale">The scale factor.</param>
    /// <param name="a">The vector.</param>
    /// <returns>The scaled vector.</returns>
    public static Vector2D operator *(double scale, Vector2D a) => a * scale;

    /// <summary>Scalar division.</summary>
    /// <param name="a">The vector.</param>
    /// <param name="divisor">The divisor.</param>
    /// <returns>The scaled vector.</returns>
    public static Vector2D operator /(Vector2D a, double divisor) => new(a.X / divisor, a.Y / divisor);
}
