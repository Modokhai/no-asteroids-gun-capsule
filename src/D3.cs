using System;
using Unity.Mathematics;
using UnityEngine;

namespace GunCapsule
{
    /// <summary>
    /// Vector in the game's own right-handed space. Unity's x is the negative of this x
    /// (see RefSpace.ToUnity / FromUnity in the game).
    /// </summary>
    internal struct D3
    {
        public double X, Y, Z;
        public D3(double x, double y, double z) { X = x; Y = y; Z = z; }

        public static D3 operator +(D3 a, D3 b) => new D3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static D3 operator -(D3 a, D3 b) => new D3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static D3 operator *(D3 a, double k) => new D3(a.X * k, a.Y * k, a.Z * k);

        public double Length => Math.Sqrt(Dot(this, this));
        public bool Finite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);

        public D3 Unit()
        {
            double l = Length;
            return l > 1e-9 ? this * (1 / l) : new D3(0, 0, 0);
        }

        public static double Dot(D3 a, D3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static D3 Cross(D3 a, D3 b) =>
            new D3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        /// <summary>Right-handed rotation about a unit axis.</summary>
        public D3 Turned(D3 axis, double angle)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return this * c + Cross(axis, this) * s + axis * (Dot(axis, this) * (1 - c));
        }

        /// <summary>Unity's mirror of this vector, and back. For scene objects only.</summary>
        public Vector3 Unity() => new Vector3((float)-X, (float)Y, (float)Z);
        public static D3 FromUnity(Vector3 v) => new D3(-v.x, v.y, v.z);

        public static D3 From(double3 v) => new D3(v.x, v.y, v.z);

        public double3 Game()
        {
            double3 v = default;
            v.x = X; v.y = Y; v.z = Z;
            return v;
        }

        /// <summary>Same space, single precision. Ship.Muzzle and MuzzleAt answer in the game's space, not Unity's.</summary>
        public Vector3 Vector() => new Vector3((float)X, (float)Y, (float)Z);

        public override string ToString() => $"({X:0.0}, {Y:0.0}, {Z:0.0})";
    }
}
