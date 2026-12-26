using System;
using System.Collections.Generic;
using System.IO;
using Il2CppNoAsteroids;
using MelonLoader.Utils;

namespace GunCapsule
{
    /// <summary>
    /// The capsule as a ship upgrade with four levels, sold in the engineering bay's Upgrades tab.
    /// Money is the game's. Which level a career owns is kept in the mod's own file, not in the save.
    /// </summary>
    internal static class Upgrade
    {
        public const string Id = "guncapsule";
        public const int Pod = 1, TwinMount = 2, FireControl = 3, Thrusters = 4, Max = 4;

        static readonly double[] Prices = { 0.5e6, 1e6, 4e6, 7e6 };
        static readonly string[] Next =
        {
            "Gun Capsule: fly the gun in ship slot 1 around the asteroid. The ship's guns are off while you fly.",
            "Twin Mount: the capsule also carries the gun in ship slot 2, on right click.",
            "Fire Control: the ship's other guns fire on their own while you fly.",
            "Thrusters: a faster capsule, with boost.",
        };

        static string PathNow => Path.Combine(MelonEnvironment.UserDataDirectory, "GunCapsuleUpgrades.txt");
        static Dictionary<string, int> owned;

        /// <summary>Level owned in this career, 0 to 4.</summary>
        public static int Level(State s)
        {
            if (Mod.UnlockAll.Value) return Max;
            return s != null && Owned.TryGetValue(Career(s), out int n) ? n : 0;
        }

        static string Career(State s) =>
            string.IsNullOrEmpty(s.runId) ? "seed " + s.seed.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : s.runId;

        static Dictionary<string, int> Owned
        {
            get
            {
                if (owned != null) return owned;
                var read = new Dictionary<string, int>();
                if (File.Exists(PathNow))
                    foreach (string line in File.ReadAllLines(PathNow))
                    {
                        int tab = line.LastIndexOf('\t');
                        if (tab > 0 && int.TryParse(line.Substring(tab + 1), out int n))
                            read[line.Substring(0, tab)] = Math.Max(0, Math.Min(Max, n));
                    }
                return owned = read;
            }
        }

        static void Store(State s, int level)
        {
            var next = new Dictionary<string, int>(Owned) { [Career(s)] = level };
            var lines = new List<string>();
            foreach (var kv in next) lines.Add(kv.Key + "\t" + kv.Value);
            // Written beside, then swapped in, so a crash cannot leave half a file.
            string temp = PathNow + ".new";
            File.WriteAllLines(temp, lines);
            File.Move(temp, PathNow, true);
            owned = next;
        }

        /// <summary>Challenges have fixed rules and shared scores, so the capsule is not sold there.</summary>
        static bool ForSale(HubData d) =>
            d?.state != null && !d.guest && !Mod.UnlockAll.Value && ChallengeRules.Current == null;

        public static void AddOffer(HubData d, Il2CppSystem.Collections.Generic.List<EngineeringShop.UpOffer> list)
        {
            if (list == null || !ForSale(d)) return;
            int level = Level(d.state);
            double price = Prices[Math.Min(level, Max - 1)];
            list.Add(new EngineeringShop.UpOffer(Id, "Gun Capsule", level, Max, price, "up", Id));
        }

        /// <summary>What the next level brings, or null when there is none; the game then shows "Max".</summary>
        public static string Effect(HubData d, out int level)
        {
            level = Level(d?.state);
            return level < Max ? Next[level] : null;
        }

        public static void Buy(EngineeringStation station)
        {
            var ctx = station.ctx;
            var shop = ctx?.actions?.TryCast<HubSeam>()?.shop;
            State s = ctx?.data?.state;
            station.v.up = Id;
            bool bought = false;
            if (shop == null || s == null) Mod.Log.Error("Capsule upgrade: the shop was not found, nothing was charged.");
            else if (Crew.IsGuest) Mod.Log.Msg("The host buys capsule upgrades.");
            else if (ForSale(ctx.data) && Level(s) < Max)
            {
                int level = Level(s);
                double price = Prices[level], before = s.credits;
                Store(s, level + 1);        // first, so a file problem stops the sale before money moves
                try { bought = shop.Spend(price, true); }
                finally { if (!bought) Store(s, level); }
                if (bought) shop.Changed(); // saves the game and refreshes the shop
                Mod.Log.Msg(bought
                    ? $"Capsule upgrade: level {level + 1} for {price:0}, credits {before:0} to {s.credits:0}"
                    : $"Capsule upgrade: level {level + 1} not bought, {before:0} of {price:0}");
            }
            station.Grew(Id, bought);
        }
    }
}
