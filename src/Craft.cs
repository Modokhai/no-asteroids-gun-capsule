using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppNoAsteroids;
using UnityEngine;

namespace GunCapsule
{
    /// <summary>
    /// The capsule you see leave and return: a small pod with a copy of the ship's gun slung under it.
    /// Looks only. If it cannot be built, the flight works without it.
    /// </summary>
    internal static class Craft
    {
        static GameObject root;
        static readonly List<Mesh> meshes = new List<Mesh>();
        static readonly Dictionary<string, Material> paints = new Dictionary<string, Material>();

        /// <summary>Where the gun sits on the ship, in the game's space.</summary>
        public static D3 Mount { get; private set; }
        /// <summary>Longest side of the gun, world units. The pod and the launch path scale from it.</summary>
        public static double Size { get; private set; } = 12;

        public static void Build(Ship ship, State state, int weapons, D3 eye, D3 fwd, D3 up)
        {
            Remove();
            Size = 12;
            Mount = eye + fwd * 10 - up * 10;
            try
            {
                root = new GameObject("GunCapsule");
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                int layer = ship.@object.gameObject.layer;
                var hung = new List<Hung>();
                for (int slot = 0; slot < weapons; slot++)
                {
                    Transform gun = State.GunSlot(state, slot) ? ship.SlotModel(slot) : null;
                    if (gun == null) continue;
                    if (hung.Count == 0)
                    {
                        Mount = D3.FromUnity(gun.position);
                        layer = gun.gameObject.layer;
                    }
                    hung.Add(HangGun(ship, gun, slot, fwd));
                }
                double longest = 0;
                foreach (Hung h in hung) longest = Math.Max(longest, Math.Max(h.Hi.x - h.Lo.x, Math.Max(h.Hi.y - h.Lo.y, h.Hi.z - h.Lo.z)));
                if (double.IsFinite(longest) && longest > 0.01) Size = longest;
                foreach (Hung h in hung)
                {
                    // Top of the gun tucked into the hull. A pair sits side by side, slot 1 on the left.
                    double half = (h.Hi.x - h.Lo.x) / 2;
                    double x = hung.Count < 2 ? 0 : Math.Max(half * 1.05, 0.2 * Size) * (h.Slot == 0 ? -1 : 1);
                    h.Gun.localPosition = new Vector3((float)x - (h.Lo.x + h.Hi.x) / 2, (float)(-0.10 * Size) - h.Hi.y, -(h.Lo.z + h.Hi.z) / 2);
                }
                Pod((float)Size, layer);
                Show(false);
                Mod.Log.Msg($"Capsule built: {hung.Count} gun(s), size {Size:0.0}, mount {Mount}");
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Capsule model is off, flight still works: " + e);
                Remove();
            }
        }

        struct Hung { public Transform Gun; public int Slot; public Vector3 Lo, Hi; }

        /// <summary>Copies one gun onto the capsule, barrel forward, and measures it.</summary>
        static Hung HangGun(Ship ship, Transform gun, int slot, D3 fwd)
        {
            // Direction the barrel points now. By hand the guns follow the crosshair, so of the reading
            // and its mirror image, the one nearer the crosshair is in the right space.
            Vector3 barrel = fwd.Unity();
            if (ship.BarrelDir(slot, out Vector3 dir) && dir.sqrMagnitude > 0.5f)
            {
                D3 a = new D3(dir.x, dir.y, dir.z).Unit(), b = new D3(-dir.x, dir.y, dir.z).Unit();
                barrel = (D3.Dot(a, fwd) >= D3.Dot(b, fwd) ? a : b).Unity();
            }
            // Underslung: the gun's own up points down from the pod.
            Quaternion facing = Quaternion.LookRotation(barrel, gun.rotation * Vector3.down);
            Quaternion turn = Quaternion.Inverse(facing) * gun.rotation;
            Vector3 scale = gun.lossyScale;

            GameObject copy = UnityEngine.Object.Instantiate(gun.gameObject);
            Transform t = copy.transform;
            t.SetParent(root.transform, false);
            t.localScale = scale;
            t.SetLocalPositionAndRotation(Vector3.zero, turn);
            copy.SetActive(true);

            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                Bounds b = r.bounds;
                lo = Vector3.Min(lo, b.min);
                hi = Vector3.Max(hi, b.max);
            }
            return new Hung { Gun = t, Slot = slot, Lo = lo, Hi = hi };
        }

        static void Pod(float s, int layer)
        {
            Material hull = Paint("hull", new Color(0.82f, 0.84f, 0.86f), 0.45f, 0.35f, Color.black, 0),
                     dark = Paint("dark", new Color(0.10f, 0.11f, 0.13f), 0.55f, 0.6f, Color.black, 0),
                     trim = Paint("trim", new Color(0.95f, 0.42f, 0.10f), 0.5f, 0.2f, Color.black, 0),
                     glass = Paint("glass", new Color(0.02f, 0.30f, 0.36f), 0.08f, 0.4f, new Color(0.0f, 0.25f, 0.32f), 0.6f),
                     glow = Paint("glow", new Color(0.5f, 0.95f, 1f), 0.5f, 0f, new Color(0.35f, 0.9f, 1f), 4f);

            Box("body", hull, layer, s, 0.42, 0.30, 0.95, 0.14, 0, 0.06, 0);
            Box("belt", trim, layer, s, 0.435, 0.07, 0.60, 0.03, 0, 0.06, -0.08);
            Box("canopy", glass, layer, s, 0.25, 0.18, 0.42, 0.085, 0, 0.185, 0.16);
            Box("spine", dark, layer, s, 0.12, 0.10, 0.40, 0.04, 0, 0.20, -0.24);
            foreach (int side in new[] { -1, 1 })
            {
                Box("strut", dark, layer, s, 0.22, 0.05, 0.18, 0.02, side * 0.28, 0.06, -0.20);
                Box("engine", hull, layer, s, 0.17, 0.17, 0.52, 0.08, side * 0.41, 0.06, -0.20);
                Box("intake", trim, layer, s, 0.18, 0.18, 0.07, 0.03, side * 0.41, 0.06, -0.04);
                Box("jet", glow, layer, s, 0.10, 0.10, 0.05, 0.02, side * 0.41, 0.06, -0.465);
            }
            Box("mainjet", glow, layer, s, 0.18, 0.12, 0.05, 0.02, 0, 0.06, -0.48);
        }

        static Material Paint(string name, Color color, float rough, float metal, Color emissive, float power)
        {
            // Kept for the next launch; made again if the game has thrown it away.
            if (paints.TryGetValue(name, out Material kept) && kept != null) return kept;
            var p = new Mat.StandardParams();
            p.name = "GunCapsule " + name;
            p.color = color;
            p.roughness = rough;
            p.metalness = metal;
            p.emissive = emissive;
            p.emissiveIntensity = power;
            return paints[name] = Mat.Standard(p);
        }

        static void Box(string name, Material mat, int layer, float s, double w, double h, double d, double round,
                        double x, double y, double z)
        {
            Mesh mesh = RoundedBoxGeometry.Build(w * s, h * s, d * s, 4, round * s, "GunCapsule " + name);
            meshes.Add(mesh);
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3((float)x * s, (float)y * s, (float)z * s);
            go.AddComponent(Il2CppType.Of<MeshFilter>()).Cast<MeshFilter>().sharedMesh = mesh;
            go.AddComponent(Il2CppType.Of<MeshRenderer>()).Cast<MeshRenderer>().sharedMaterial = mat;
        }

        public static void Place(D3 at, Quaternion facing)
        {
            if (root != null) root.transform.SetPositionAndRotation(at.Unity(), facing);
        }

        public static void Show(bool on)
        {
            if (root != null && root.activeSelf != on) root.SetActive(on);
        }

        public static void Remove()
        {
            try
            {
                if (root != null) UnityEngine.Object.Destroy(root);
                foreach (Mesh m in meshes) if (m != null) UnityEngine.Object.Destroy(m);
            }
            catch (Exception e) { Mod.Log.Warning("Capsule model not cleared: " + e.Message); }
            root = null;
            meshes.Clear();
        }
    }
}
