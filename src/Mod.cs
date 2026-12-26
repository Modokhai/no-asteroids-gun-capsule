using System;
using System.Reflection;
using HarmonyLib;
using Il2CppNoAsteroids;
using MelonLoader;
using UnityEngine;
using UnityEngine.UIElements;

[assembly: MelonInfo(typeof(GunCapsule.Mod), "Gun Capsule", "0.6.1", "Local mod")]
[assembly: MelonGame("Unruled Games", "No Asteroids")]

namespace GunCapsule
{
    public class Mod : MelonMod
    {
        internal static MelonLogger.Instance Log;
        internal static MelonPreferences_Entry<string> LaunchKey;
        internal static MelonPreferences_Entry<float> Speed, Assist;
        internal static MelonPreferences_Entry<bool> UnlockAll;

        internal static Onboard Aboard;     // set while seated at a post
        static bool ready, labelBroken, keysBroken, keysDone;
        static Label label;
        static string shown = "";
        static (int kind, int speed, int ship, bool dock, string notice) seen;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            var c = MelonPreferences.CreateCategory("GunCapsule", "Gun Capsule");
            LaunchKey = c.CreateEntry("LaunchDockKey", "KeyG", "Launch and dock key", "Key code such as KeyG. The seat already uses B, C, E, F, H, J, Q, V and X.");
            Speed = c.CreateEntry("Speed", 1f, "Speed multiplier");
            Assist = c.CreateEntry("Assist", 1f, "Braking assist", "0 = pure drift, 1 = gentle, 4 = arcade");

            UnlockAll = c.CreateEntry("UnlockAll", false, "Unlock every upgrade level", "For testing: all levels without buying them");

            // All or nothing: a half-patched gun would be worse than none.
            try
            {
                Patch(typeof(SeatPlay), nameof(SeatPlay.Tick), nameof(SeatTick), nameof(SeatTickDone));
                Patch(typeof(SeatPlay), nameof(SeatPlay.StandUp), nameof(StandUp), null);
                Patch(typeof(GunCamera), nameof(GunCamera.Look), nameof(CameraLook), null);
                Patch(typeof(GunCamera), nameof(GunCamera.View), null, nameof(CameraView));
                Patch(typeof(OnboardSeam), nameof(OnboardSeam.SteerRock), nameof(SteerRock), null);
                Patch(typeof(GunFire), nameof(GunFire.FireModule), nameof(AutoFire), null);
                Patch(typeof(Ship), nameof(Ship.OnAim), null, nameof(OnAim));
                Patch(typeof(Ship), nameof(Ship.Muzzle), null, nameof(Muzzle));
                Patch(typeof(Ship), nameof(Ship.MuzzleAt), null, nameof(MuzzleAt));
                Patch(typeof(ShipHud), nameof(ShipHud.SetKeys), nameof(SetKeys), null);
                Patch(typeof(State), nameof(State.SlotOn), null, nameof(SlotOn));
                Patch(typeof(State), nameof(State.SlotFire), null, nameof(SlotFire));
                Patch(typeof(GunPost), nameof(GunPost.Switches), nameof(Switches), null);
                Patch(typeof(EngineeringShop), nameof(EngineeringShop.Upgrades), null, nameof(ShopList));
                Patch(typeof(EngineeringShop), nameof(EngineeringShop.Effect), null, nameof(ShopEffect));
                Patch(typeof(EngineeringStation), nameof(EngineeringStation.Act), nameof(ShopAct), null);
                Patch(typeof(CoopGame), nameof(CoopGame.Frame), null, nameof(CrewFrame));
                Patch(typeof(CoopHostWords), nameof(CoopHostWords.FromClient), nameof(FromGuest), null);
                Patch(typeof(CoopGuestSide), nameof(CoopGuestSide.FromHost), nameof(FromHost), null);
                Patch(typeof(GunSeat), nameof(GunSeat.Assign), nameof(AssignStart), nameof(AssignDone));
                Patch(typeof(GunSeat), nameof(GunSeat.AtSeat), null, nameof(AtSeat));
                ready = true;
                Log.Msg("All 21 patches applied. Buy the capsule in the engineering bay, take the ship's gun controls and press " + LaunchKey.Value + ".");
            }
            catch (Exception e)
            {
                HarmonyInstance.UnpatchSelf();
                Log.Error("This game version does not match, so the capsule is off. " + e);
            }
        }

        void Patch(Type type, string method, string prefix, string postfix)
        {
            HarmonyMethod Mine(string n) => n == null ? null : new HarmonyMethod(
                typeof(Mod).GetMethod(n, BindingFlags.Static | BindingFlags.NonPublic));
            var target = AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method);
            HarmonyInstance.Patch(target, Mine(prefix), Mine(postfix));
        }

        static void Failed(string where, Exception e)
        {
            Log.Error(where + ": " + e);
            Capsule.Dock(Aboard, "error");
        }

        // ---- the shop -----------------------------------------------------

        static bool shopBroken;

        static void ShopFailed(Exception e)
        {
            if (!shopBroken) Log.Error("Capsule upgrade is off the shelf: " + e);
            shopBroken = true;
        }

        static void ShopList(HubData d, Il2CppSystem.Collections.Generic.List<EngineeringShop.UpOffer> __result)
        {
            if (shopBroken) return;
            try { Upgrade.AddOffer(d, __result); }
            catch (Exception e) { ShopFailed(e); }
        }

        static void ShopEffect(HubData d, string up, ref int lvl, ref string __result)
        {
            if (shopBroken || up != Upgrade.Id) return;
            try { __result = Upgrade.Effect(d, out lvl); }
            catch (Exception e) { ShopFailed(e); }
        }

        static bool ShopAct(EngineeringStation __instance, string act, string arg)
        {
            if (act != "up" || arg != Upgrade.Id) return true;
            try { Upgrade.Buy(__instance); }
            catch (Exception e) { ShopFailed(e); }
            return false;
        }

        // ---- flight -------------------------------------------------------

        static readonly string[] FlightKeys = { "KeyQ", "KeyE", "KeyV", "KeyB", "Space" };
        static bool inSeatTick;

        static void SeatTick(SeatPlay __instance, double dt)
        {
            inSeatTick = true;
            keysDone = false;
            try
            {
                Aboard = __instance.o;
                var cam = Aboard.guns.cam;
                if (!cam.gunCam) Capsule.Dock(Aboard, "gun camera closed");
                var inp = Aboard.host.input;
                Capsule.Trigger(Aboard, inp, dt);
                if (!Capsule.Out) return;
                Capsule.Fly(Aboard, inp, dt);
                // Flight keys also have jobs at the seat (scanner, lean, stand up); hide those presses from it.
                foreach (var k in FlightKeys) inp.pressed.Remove(k);
            }
            catch (Exception e) { Failed("flight", e); }
        }

        static void SeatTickDone() => inSeatTick = false;

        // Movement keys normally get you out of the seat. Anything else that empties it ends the flight.
        static bool StandUp()
        {
            if (!Capsule.Out) return true;
            if (inSeatTick) return false;
            Capsule.Dock(Aboard, "left the seat");
            return true;
        }

        static bool CameraLook(GameInput inp)
        {
            if (!Capsule.Out) return true;
            try { Capsule.Look(Aboard, inp); }
            catch (Exception e) { Failed("look", e); }
            return false;
        }

        static void CameraView(GunCamera __instance, bool __result)
        {
            if (!Capsule.Out) return;
            if (__result)
            {
                // The ship's own view, freshly worked out.
                Capsule.ShipEye = D3.From(__instance.gunEye);
                Capsule.ShipFwd = D3.From(__instance.gunDir).Unit();
                Capsule.ShipUp = D3.From(__instance.gunUp).Unit();
            }
            __instance.gunEye = Capsule.Pos.Game();
            __instance.gunDir = Capsule.Fwd.Game();
            __instance.gunUp = Capsule.Up.Game();
        }

        // A and D fly the capsule, so they must not turn the rock at the same time.
        static void SteerRock(ref double ws, ref double ad) { if (Capsule.Out) ws = ad = 0; }

        // ---- co-op --------------------------------------------------------

        static bool crewBroken;

        static void CrewFailed(string where, Exception e)
        {
            if (!crewBroken) Log.Error("Capsule co-op, " + where + ": " + e);
            crewBroken = true;
        }

        static void CrewFrame(CoopGame __instance, double dt) => Crew.Tick(__instance, dt);
        static bool FromGuest(Peer peer, int type, Reader r) => !Crew.FromGuest(peer, type, r);
        static bool FromHost(int type, Reader r) => !Crew.FromHost(type, r);

        static void AssignStart(GunSeat __instance)
        {
            if (crewBroken) return;
            try { Crew.AssignStart(__instance); }
            catch (Exception e) { CrewFailed("gun seats", e); }
        }

        static void AtSeat(ref GunEye __result)
        {
            if (crewBroken) return;
            try { Crew.AtSeat(ref __result); }
            catch (Exception e) { CrewFailed("gun seats", e); }
        }

        static void AssignDone(GunSeat __instance)
        {
            if (crewBroken) return;
            try { Crew.AssignDone(__instance); }
            catch (Exception e) { CrewFailed("gun seats", e); }
        }

        // ---- the gun ------------------------------------------------------

        // The capsule's two guns only fire by hand. The others are the ship's, on automatic.
        static bool AutoFire(int slot, ref bool __result)
        {
            if (!Carried(slot)) return true;
            __result = false;
            return false;
        }

        // In co-op these answers matter on the host, whose game fires the guns, whoever is flying.
        static bool Carried(int slot) => Crew.Carried(slot);

        // In flight the capsule's guns are left click and right click. With Fire Control the rest fire from
        // the ship by themselves; without it they are off. The ship's own switches do not matter meanwhile.
        // Only the answers change; the ship's saved gun settings are never touched.
        // A crewmate at the ship's other gun seat keeps the ship's remaining guns as they are set.
        static void SlotOn(int i, ref bool __result)
        {
            if (!Crew.AnyOut) return;
            if (Carried(i)) __result = true;
            else if (!Crew.OtherGunner) __result = Crew.ShipFires;
        }

        internal const int Automatic = 2;     // the game's own fire mode for a gun nobody holds

        static void SlotFire(int i, ref int __result)
        {
            if (!Crew.AnyOut) return;
            if (Carried(i)) __result = i;
            else if (!Crew.OtherGunner) __result = Automatic;
        }

        // The number keys would save switches worked out from the answers above.
        static bool Switches() => !Crew.AnyOut;

        static void OnAim(int slot, ref bool __result) { if (Carried(slot)) __result = Crew.AnyFlying; }

        static void Muzzle(int slot, ref Vector3 __result)
        {
            if (Carried(slot)) __result = Crew.Muzzle(slot).Vector();
        }

        static void MuzzleAt(int slot, ref Vector3 __result)
        {
            if (Carried(slot)) __result = Crew.Muzzle(slot).Vector();
        }

        // ---- on-screen text -----------------------------------------------

        // The seat hands its key list to the HUD once a tick; add to it, or replace it in flight.
        static void SetKeys()
        {
            if (!inSeatTick || keysDone || keysBroken) return;
            try
            {
                keysDone = true;
                var seats = Aboard.seats;
                string key = LaunchKey.Value;
                if (Capsule.Out)
                {
                    seats.keysUp.Clear();
                    AddKey(seats, key, Capsule.CanDock ? "Dock" : "Hold to recall");
                    if (Capsule.HasGun(Aboard, 0)) AddKey(seats, "Mouse0", "Fire slot 1");
                    if (Capsule.Weapons > 1 && Capsule.HasGun(Aboard, 1)) AddKey(seats, "Mouse2", "Fire slot 2");
                    AddKey(seats, "Space", "Up");
                    AddKey(seats, "ControlLeft", "Down");
                    AddKey(seats, "KeyQ", "Roll left");
                    AddKey(seats, "KeyE", "Roll right");
                    if (Capsule.CanBoost) AddKey(seats, "ShiftLeft", "Boost");
                }
                else if (Capsule.AtGuns(Aboard) && Capsule.CanLaunch(Aboard)) AddKey(seats, key, "Launch capsule");
            }
            catch (Exception e)
            {
                keysBroken = true;
                Log.Warning("Key bar left as it was: " + e);
            }
        }

        // Straight into the list: the game's own helper throws on text it has no translation for.
        static void AddKey(SeatPlay seats, string code, string text)
        {
            if (!keyEntries.TryGetValue((code, text), out var entry))
                keyEntries[(code, text)] = entry = new Il2CppSystem.ValueTuple<string, string>(code, text);
            seats.keysUp.Add(entry);
        }

        static readonly System.Collections.Generic.Dictionary<(string, string), Il2CppSystem.ValueTuple<string, string>> keyEntries = new();

        public override void OnUpdate()
        {
            if (!ready || labelBroken || Aboard == null) return;
            try
            {
                // Work the text out again only when something it shows has changed.
                bool flying = Capsule.Flying;
                int kind = flying ? 1 : Capsule.Notice != "" ? 2
                    : keysBroken && Capsule.AtGuns(Aboard) && Capsule.CanLaunch(Aboard) ? 3 : 0;
                var now = (kind, flying ? (int)Math.Round(Capsule.Vel.Length) : 0,
                    flying ? (int)Math.Round(Capsule.ShipDistance) : 0, flying && Capsule.CanDock, Capsule.Notice);
                if (now.Equals(seen)) return;

                string text = "", key = LaunchKey.Value.Replace("Key", "");
                if (flying)
                    text = $"GUN CAPSULE   {Capsule.Vel.Length:0} m/s   ship {Capsule.ShipDistance:0} m\n" +
                           (Capsule.Notice != "" ? Capsule.Notice
                            : Capsule.CanDock ? $"[{key}] Dock" : $"Hold [{key}] to recall");
                else if (Capsule.Notice != "") text = Capsule.Notice;
                else if (kind == 3) text = $"[{key}] Launch gun capsule";

                if (text == shown) { seen = now; return; }
                var hud = Aboard.hud?.el;
                if (hud == null) return;
                if (label == null || label.parent == null || label.parent.Pointer != hud.Pointer)
                {
                    label?.RemoveFromHierarchy();
                    label = new Label { pickingMode = PickingMode.Ignore };
                    var st = label.style;
                    st.position = Position.Absolute;
                    st.left = 0f;
                    st.right = 0f;
                    st.top = new Length(70, LengthUnit.Percent);
                    st.fontSize = 22f;
                    st.color = Color.white;
                    st.unityTextAlign = TextAnchor.UpperCenter;
                    st.whiteSpace = WhiteSpace.Pre;
                    hud.Add(label);
                    Log.Msg("On-screen text attached.");
                }
                label.text = text;
                shown = text;
                seen = now;
            }
            catch (Exception e)
            {
                labelBroken = true;
                Log.Warning("On-screen text is off: " + e);
            }
        }
    }
}