namespace StrafeTrainer.Core.Geometry;

/// <summary>
/// An immutable 3D vector in game world space, in Hammer units (+Z is up).
/// </summary>
/// <param name="X">World X component.</param>
/// <param name="Y">World Y component.</param>
/// <param name="Z">World Z (vertical) component.</param>
public readonly record struct Vector3D(double X, double Y, double Z)
{
    /// <summary>The zero vector.</summary>
    public static Vector3D Zero => default;

    /// <summary>Euclidean length.</summary>
    public double Length => Math.Sqrt((X * X) + (Y * Y) + (Z * Z));

    /// <summary>The horizontal (X/Y) part of the vector.</summary>
    public Vector2D Horizontal => new(X, Y);

    /// <summary>Creates a 3D vector from a horizontal vector and a vertical component.</summary>
    /// <param name="horizontal">The X/Y part.</param>
    /// <param name="z">The vertical part.</param>
    /// <returns>The combined vector.</returns>
    public static Vector3D FromHorizontal(Vector2D horizontal, double z) => new(horizontal.X, horizontal.Y, z);

    /// <summary>Component-wise addition.</summary>
    /// <param name="a">Left operand.</param>
    /// <param name="b">Right operand.</param>
    /// <returns>The sum.</returns>
    public static Vector3D operator +(Vector3D a, Vector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    /// <summary>Component-wise subtraction.</summary>
    /// <param name="a">Left operand.</param>
    /// <param name="b">Right operand.</param>
    /// <returns>The difference.</returns>
    public static Vector3D operator -(Vector3D a, Vector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    /// <summary>Scalar multiplication.</summary>
    /// <param name="a">The vector.</param>
    /// <param name="scale">The scale factor.</param>
    /// <returns>The scaled vector.</returns>
    public static Vector3D operator *(Vector3D a, double scale) => new(a.X * scale, a.Y * scale, a.Z * scale);

    /// <summary>
    /// Linear interpolation between two points.
    /// </summary>
    /// <param name="from">Value at <paramref name="t"/> = 0.</param>
    /// <param name="to">Value at <paramref name="t"/> = 1.</param>
    /// <param name="t">Interpolation factor.</param>
    /// <returns><c>from + (to − from)·t</c>.</returns>
    public static Vector3D Lerp(Vector3D from, Vector3D to, double t) => from + ((to - from) * t);
}
