using System;
using System.Globalization;

namespace SeamlessIVA.Core
{
    /// <summary>2D vector (door-plane coordinates: u right, v up, metres).</summary>
    public struct V2
    {
        public double X, Y;
        public V2(double x, double y) { X = x; Y = y; }
        public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Y + b.Y);
        public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Y - b.Y);
        public static V2 operator *(V2 a, double s) => new V2(a.X * s, a.Y * s);
        public static double Cross(V2 a, V2 b) => a.X * b.Y - a.Y * b.X;
        public static double Dot(V2 a, V2 b) => a.X * b.X + a.Y * b.Y;
        public double Length => Math.Sqrt(X * X + Y * Y);
        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###})", X, Y);
    }

    /// <summary>3D vector in Unity's conventions (left-handed; the cross product is the usual formula).</summary>
    public struct V3
    {
        public double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static readonly V3 Zero = new V3(0, 0, 0);
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator -(V3 a) => new V3(-a.X, -a.Y, -a.Z);
        public static V3 operator *(V3 a, double s) => new V3(a.X * s, a.Y * s, a.Z * s);
        public static V3 operator *(double s, V3 a) => new V3(a.X * s, a.Y * s, a.Z * s);
        public static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public V3 Normalized(V3 fallback)
        {
            double l = Length;
            return l > 1e-12 && !double.IsNaN(l) ? this * (1.0 / l) : fallback;
        }
        public V3 Normalized() => Normalized(new V3(0, 1, 0));
        public static V3 Lerp(V3 a, V3 b, double t) => a + (b - a) * t;

        /// <summary>Rotates v about the unit axis by angle radians (right-hand rule in the formula; in Unity's
        /// left-handed space a positive angle turns clockwise looking down the axis).</summary>
        public static V3 Rotate(V3 v, V3 axis, double angle)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return v * c + Cross(axis, v) * s + axis * (Dot(axis, v) * (1 - c));
        }

        public static V3 Parse(string text)
        {
            var p = Numbers.Parse(text);
            if (p.Length != 3) throw new FormatException("expected x, y, z: '" + text + "'");
            return new V3(p[0], p[1], p[2]);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###}, {2:0.###})", X, Y, Z);
    }

    public struct V4
    {
        public double X, Y, Z, W;
        public V4(double x, double y, double z, double w) { X = x; Y = y; Z = z; W = w; }
        public static V4 operator +(V4 a, V4 b) => new V4(a.X + b.X, a.Y + b.Y, a.Z + b.Z, a.W + b.W);
        public static V4 operator *(V4 a, double s) => new V4(a.X * s, a.Y * s, a.Z * s, a.W * s);
    }

    /// <summary>Affine transform: p' = M p + T (rows R0..R2 of the 3x3 part, then the translation).</summary>
    public struct Affine
    {
        public V3 R0, R1, R2, T;

        public static readonly Affine Identity = new Affine
        {
            R0 = new V3(1, 0, 0), R1 = new V3(0, 1, 0), R2 = new V3(0, 0, 1), T = V3.Zero
        };

        public V3 Point(V3 p) => new V3(V3.Dot(R0, p), V3.Dot(R1, p), V3.Dot(R2, p)) + T;
        public V3 Vector(V3 v) => new V3(V3.Dot(R0, v), V3.Dot(R1, v), V3.Dot(R2, v));

        /// <summary>Normals transform by the inverse transpose.</summary>
        public V3 Normal(V3 n) => Inverse().TransposedVector(n);

        V3 TransposedVector(V3 v) => R0 * v.X + R1 * v.Y + R2 * v.Z;

        public double Determinant => V3.Dot(R0, V3.Cross(R1, R2));

        public Affine Inverse()
        {
            double det = Determinant;
            if (Math.Abs(det) < 1e-15) throw new InvalidOperationException("singular transform");
            // inverse of a 3x3 by rows: columns of the inverse are the cross products of rows / det
            V3 c0 = V3.Cross(R1, R2) * (1 / det), c1 = V3.Cross(R2, R0) * (1 / det), c2 = V3.Cross(R0, R1) * (1 / det);
            var inv = new Affine
            {
                R0 = new V3(c0.X, c1.X, c2.X),
                R1 = new V3(c0.Y, c1.Y, c2.Y),
                R2 = new V3(c0.Z, c1.Z, c2.Z),
            };
            inv.T = -inv.Vector(T);
            return inv;
        }

        public static Affine operator *(Affine a, Affine b)
        {
            // (a*b)(p) = a(b(p))
            V3 bc0 = new V3(b.R0.X, b.R1.X, b.R2.X), bc1 = new V3(b.R0.Y, b.R1.Y, b.R2.Y), bc2 = new V3(b.R0.Z, b.R1.Z, b.R2.Z);
            return new Affine
            {
                R0 = new V3(V3.Dot(a.R0, bc0), V3.Dot(a.R0, bc1), V3.Dot(a.R0, bc2)),
                R1 = new V3(V3.Dot(a.R1, bc0), V3.Dot(a.R1, bc1), V3.Dot(a.R1, bc2)),
                R2 = new V3(V3.Dot(a.R2, bc0), V3.Dot(a.R2, bc1), V3.Dot(a.R2, bc2)),
                T = a.Point(b.T),
            };
        }

        /// <summary>Translation, then rotation by a Unity quaternion (x, y, z, w), then scale: p' = T + R (S p).</summary>
        public static Affine TRS(V3 t, V4 q, V3 s)
        {
            double x = q.X, y = q.Y, z = q.Z, w = q.W;
            var r0 = new V3(1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w));
            var r1 = new V3(2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w));
            var r2 = new V3(2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y));
            return new Affine
            {
                R0 = new V3(r0.X * s.X, r0.Y * s.Y, r0.Z * s.Z),
                R1 = new V3(r1.X * s.X, r1.Y * s.Y, r1.Z * s.Z),
                R2 = new V3(r2.X * s.X, r2.Y * s.Y, r2.Z * s.Z),
                T = t,
            };
        }
    }

    public static class Numbers
    {
        /// <summary>Numbers separated by commas and/or spaces, invariant culture.</summary>
        public static double[] Parse(string text)
        {
            var parts = (text ?? "").Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var r = new double[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                r[i] = double.Parse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture);
            return r;
        }

        public static string Format(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
