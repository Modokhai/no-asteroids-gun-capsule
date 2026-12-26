using System;
using Il2CppNoAsteroids;
using Unity.Mathematics;
using UnityEngine;

namespace GunCapsule
{
    /// <summary>
    /// The flying gun. It is the ship's own gun with its viewpoint and muzzle moved, so weapon,
    /// upgrades, damage, ore and battery all stay the ship's.
    /// </summary>
    internal static class Capsule
    {
        public static bool Out { get; private set; }
        public static D3 Pos, Vel, Fwd, Up;
        public static D3 Right => D3.Cross(Fwd, Up).Unit();

        /// <summary>Distance from the ship to the rock at launch. Speeds and limits scale from it.</summary>
        public static double Reach { get; private set; }
        public static double ShipDistance { get; private set; }
        public static double DockRadius => Math.Max(12, Reach * 0.25);
        public static bool CanDock => ShipDistance <= DockRadius;
        public static string Notice { get; private set; } = "";

        const double Radius = 2.0;      // capsule size against the rock, world units
        static double noticeLeft, recallHeld;
        public static D3 ShipEye, ShipFwd, ShipUp;     // the ship's own gun view now, in the game's space
        static int feeler;
        static bool wasAuto;

        /// <summary>Upgrade level this flight was launched with.</summary>
        static int level;
        /// <summary>The capsule carries the gun in ship slot 1 (left click), later also slot 2 (right click).</summary>
        public static int Weapons => WeaponsAt(level);
        public static int Level => level;
        public static int WeaponsAt(int l) => l >= Upgrade.TwinMount ? 2 : 1;
        public static bool ShipFires => level >= Upgrade.FireControl;
        public static bool CanBoost => level >= Upgrade.Thrusters;

        public static bool HasGun(Onboard o, int slot)
        {
            var s = Guns(o)?.s?.state;
            return s != null && State.GunSlot(s, slot);
        }

        static ShipGuns Guns(Onboard o) => Seam(o)?.g?.shipGuns;
        static OnboardSeam Seam(Onboard o) => o?.host?.TryCast<OnboardSeam>();

        public static bool CanLaunch(Onboard o) => !Out && Blocker(o) == null;

        /// <summary>Why the capsule cannot launch, or null when it can.</summary>
        static string Blocker(Onboard o)
        {
            var post = o?.guns;
            var game = Seam(o)?.g;
            if (post?.cam == null || game?.s == null) return "The guns are not ready.";
            string crew = Crew.Blocker();
            if (crew != null) return crew;
            int owned = Crew.Level(game.s.state);
            if (owned < Upgrade.Pod)
                return Crew.IsGuest ? "The host has to buy the Gun Capsule first, in the engineering bay."
                                    : "Buy the Gun Capsule in the engineering bay, under Upgrades.";
            if (!post.live) return "Turn the ship's guns on first.";
            if (!post.cam.gunCam) return "Wait for the gun view.";
            if (!HasGun(o, 0) && (WeaponsAt(owned) < 2 || !HasGun(o, 1)))
                return WeaponsAt(owned) < 2 ? "Put a gun in ship slot 1 first." : "Put a gun in ship slot 1 or 2 first.";
            return null;
        }

        public static bool AtGuns(Onboard o)
        {
            var seat = o?.seats?.seat;
            return seat != null && SeatPlay.Pilot(seat);
        }

        public static void Launch(Onboard o)
        {
            level = Crew.Level(Guns(o).s.state);
            var cam = o.guns.cam;
            Pos = D3.From(cam.gunEye);
            Fwd = D3.From(cam.gunDir).Unit();
            Up = D3.From(cam.gunUp).Unit();
            Up = D3.Cross(D3.Cross(Fwd, Up).Unit(), Fwd).Unit();
            D3 rock = D3.From(Guns(o).GunRock());
            Reach = Math.Max(20, (rock - Pos).Length);
            ShipEye = Pos;
            ShipFwd = Fwd;
            ShipUp = Up;
            ShipDistance = 0;
            Vel = new D3(0, 0, 0);
            recallHeld = 0;
            wasAuto = o.guns.auto;
            o.guns.auto = false;    // the capsule is flown and fired by hand
            StartLeaving(o);
            Out = true;
            Say("");
            Mod.Log.Msg($"Launched at {Pos}, rock at {rock}, level {level}, reach {Reach:0.0}, top speed {TopSpeed:0.0}");
        }

        public static void Dock(Onboard o, string why)
        {
            if (!Out) return;
            Out = false;
            Craft.Remove();
            Crew.Docked();
            Say("");
            Mod.Log.Msg("Docked: " + why);
            try
            {
                // The gun camera's own near plane; when it is already off, the game restored its own.
                if (o?.guns?.cam != null && o.guns.cam.gunCam) o.host.camera.nearClipPlane = 5f;
                if (o?.guns != null) o.guns.auto = wasAuto;
            }
            catch (Exception e) { Mod.Log.Warning("Near plane not restored: " + e.Message); }
        }

        // ---- launch and dock sequences -------------------------------------

        enum Phase { Leaving, Flying, Returning }
        static Phase phase;
        public static bool Flying => Out && phase == Phase.Flying;

        const double LeaveTime = 2.8, ReturnTime = 2.6;
        static double clock;
        static D3 pathFrom, pathVia, pathTo, viewFrom;
        static Quaternion bodyFrom, bodyTo, lookFrom;

        static D3 bodyAt;
        static Quaternion bodyTurn;

        /// <summary>Where the capsule itself is, which is not where you look from while it leaves or returns.</summary>
        public static void Body(out D3 at, out D3 fwd, out D3 up)
        {
            at = Pos; fwd = Fwd; up = Up;
            if (Flying) return;
            at = bodyAt;
            fwd = D3.FromUnity(bodyTurn * Vector3.forward).Unit();
            up = D3.FromUnity(bodyTurn * Vector3.up).Unit();
        }

        static Quaternion Facing(D3 fwd, D3 up) => Quaternion.LookRotation(fwd.Unity(), up.Unity());
        static double Ease(double t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }
        static D3 Mix(D3 a, D3 b, double k) => a * (1 - k) + b * k;
        static D3 Path(double k) => Mix(Mix(pathFrom, pathVia, k), Mix(pathVia, pathTo, k), k);

        static void SetView(Quaternion q)
        {
            Fwd = D3.FromUnity(q * Vector3.forward).Unit();
            Up = D3.FromUnity(q * Vector3.up).Unit();
        }

        static void StartLeaving(Onboard o)
        {
            phase = Phase.Leaving;
            clock = 0;
            Craft.Build(o.host.ship, Guns(o).s.state, Weapons, ShipEye, ShipFwd, ShipUp);
            double size = Craft.Size, ahead = Math.Max(30, Math.Min(Reach * 0.22, size * 6));
            pathFrom = Craft.Mount;
            pathVia = Craft.Mount + ShipUp * (size * 1.5) + ShipFwd * (size * 0.8);
            pathTo = ShipEye + ShipFwd * ahead;
            bodyFrom = bodyTo = Facing(ShipFwd, ShipUp);
            bodyAt = pathFrom;
            bodyTurn = bodyFrom;
        }

        static void StartReturning(string why)
        {
            Mod.Log.Msg("Returning: " + why);
            phase = Phase.Returning;
            clock = 0;
            double size = Craft.Size, far = (Pos - ShipEye).Length;
            pathTo = Craft.Mount;
            pathVia = Craft.Mount + ShipUp * (size * 1.5) + ShipFwd * (size * 0.8);
            if (far <= DockRadius)
            {
                pathFrom = Pos;
                bodyFrom = lookFrom = Facing(Fwd, Up);
            }
            else
            {
                // Recalled from afar: watch it come in from the ship instead of crossing the rock.
                D3 dir = (Pos - ShipEye).Unit();
                if (D3.Dot(dir, ShipFwd) < 0.5) dir = (dir + ShipFwd * 1.5).Unit();
                pathFrom = ShipEye + dir * Math.Max(30, Math.Min(Reach * 0.22, size * 6));
                Pos = ShipEye;
                bodyFrom = Facing((pathTo - pathFrom).Unit(), ShipUp);
                lookFrom = Facing(ShipFwd, ShipUp);
            }
            viewFrom = Pos;
            bodyTo = Facing(ShipFwd, ShipUp);
            bodyAt = pathFrom;
            bodyTurn = bodyFrom;
            Vel = new D3(0, 0, 0);
        }

        static void Sequence(Onboard o, double dt)
        {
            clock += dt;
            bool leaving = phase == Phase.Leaving;
            double t = clock / (leaving ? LeaveTime : ReturnTime);
            D3 body = Path(Ease(leaving ? t : (t - 0.2) / 0.8));
            Quaternion ship = Facing(ShipFwd, ShipUp);
            double ride;            // 1 = your view is in the capsule, 0 = at the ship's gun
            if (leaving)
            {
                ride = Ease((t - 0.45) / 0.55);
                Pos = Mix(ShipEye, body, ride);
            }
            else
            {
                double back = Ease(t / 0.55);
                ride = 1 - back;
                Pos = Mix(viewFrom, ShipEye, back);
            }

            // Keep an eye on the capsule while you are outside it, settling on the straight-ahead view.
            Quaternion ahead = leaving ? ship : Quaternion.Slerp(lookFrom, ship, (float)Ease(t / 0.8));
            D3 to = body - Pos;
            double settle = leaving ? Ease(t / 0.3) * (1 - ride) : Ease(t / 0.4) * (1 - Ease((t - 0.7) / 0.3));
            float watch = (float)(to.Length > Craft.Size ? 0.55 * settle : 0);
            SetView(watch > 0 ? Quaternion.Slerp(ahead, Facing(to.Unit(), ShipUp), watch) : ahead);

            bodyAt = body;
            bodyTurn = Quaternion.Slerp(bodyFrom, bodyTo, (float)Ease(t));
            Craft.Place(bodyAt, bodyTurn);
            Craft.Show(to.Length > Craft.Size * 1.1);
            ShipDistance = (body - ShipEye).Length;
            o.host.camera.nearClipPlane = 0.3f;

            if (t < 1) return;
            if (!leaving) { Dock(o, "home"); return; }
            Craft.Show(false);
            Pos = pathTo;
            Fwd = ShipFwd;
            Up = ShipUp;
            Vel = Fwd * (TopSpeed * 0.35);
            phase = Phase.Flying;
        }

        /// <summary>Metres a second: 50 to start with; Thrusters are faster, and faster still around a big rock.</summary>
        static double TopSpeed => (CanBoost ? Math.Max(75, Reach * 0.14) : 50) * Mod.Speed.Value;

        static void Say(string s) { Notice = s; noticeLeft = 2.5; }

        /// <summary>Launch and dock trigger. Swap this out to launch from a shop item or elsewhere.</summary>
        public static void Trigger(Onboard o, GameInput inp, double dt)
        {
            string key = Mod.LaunchKey.Value;
            if (!Out)
            {
                if (noticeLeft > 0 && (noticeLeft -= dt) <= 0) Notice = "";
                if (Crew.Granted())
                {
                    if (AtGuns(o) && Blocker(o) == null) Launch(o); else Crew.Docked();
                    return;
                }
                if (!inp.pressed.Contains(key) || !AtGuns(o)) return;
                string why = Blocker(o);
                Mod.Log.Msg("Launch key: " + (why ?? "ok") + $" (live {o.guns.live}, view {o.guns.cam.gunCam}, auto {o.guns.auto})");
                if (why != null) Say(why);
                else if (Crew.MustAsk) Crew.AskLaunch();
                else Launch(o);
                return;
            }
            if (!Flying) return;
            if (inp.pressed.Contains(key))
            {
                if (CanDock) { StartReturning("at the ship"); return; }
                Say("Too far to dock. Fly to the ship, or hold the key to recall.");
            }
            recallHeld = inp.keys.Contains(key) ? recallHeld + dt : 0;
            if (recallHeld > 1.5) StartReturning("recalled");
        }

        /// <summary>Mouse look, replacing the gun camera's narrow swing. Same scale as the game's own look.</summary>
        public static void Look(Onboard o, GameInput inp)
        {
            if (!inp.locked || !Flying) return;
            double k = 0.0022 * o.walker.sensitivity;
            Fwd = Fwd.Turned(Up, -inp.mouseDX * k).Unit();
            D3 right = Right;
            double pitch = -inp.mouseDY * k;
            Fwd = Fwd.Turned(right, pitch).Unit();
            Up = D3.Cross(right, Fwd).Unit();
        }

        public static void Fly(Onboard o, GameInput inp, double dt)
        {
            dt = Math.Min(dt, 0.1);
            if (noticeLeft > 0 && (noticeLeft -= dt) <= 0) Notice = "";
            if (!Flying) { Sequence(o, dt); return; }

            double Axis(string plus, string minus) =>
                (inp.keys.Contains(plus) ? 1 : 0) - (inp.keys.Contains(minus) ? 1 : 0);

            double roll = Axis("KeyE", "KeyQ");
            if (roll != 0) Up = Up.Turned(Fwd, roll * 1.6 * dt).Unit();

            D3 right = Right;
            double boost = CanBoost && inp.keys.Contains("ShiftLeft") ? 2.2 : 1;
            double top = TopSpeed * boost, push = top * 1.4;
            double rise = Axis("Space", "ControlLeft");

            double was = Vel.Length;
            // Each axis thrusts on its own; the assist brakes only the axes you are not pushing.
            Vel = Drive(Vel, Fwd, Axis("KeyW", "KeyS"), push, dt);
            Vel = Drive(Vel, right, Axis("KeyD", "KeyA"), push, dt);
            Vel = Drive(Vel, Up, rise, push, dt);
            double speed = Vel.Length;
            // Thrust never passes the top speed; speed left over from a boost bleeds off.
            if (speed > top) Vel = Vel * (Math.Min(speed, Math.Max(top, was * Math.Exp(-1.5 * dt))) / speed);

            var guns = Guns(o);
            D3 rock = D3.From(guns.GunRock());
            Collide(guns, rock, dt);

            // Soft edge of the play area: beyond it, outward drift is bled off.
            D3 away = Pos - rock;
            if (away.Length > Reach * 2.2)
            {
                D3 n = away.Unit();
                double outward = D3.Dot(Vel, n);
                if (outward > 0) Vel -= n * (outward * Math.Min(1, 4 * dt));
                Say("Edge of range");
            }

            D3 next = Pos + Vel * dt;
            if (!next.Finite || !Fwd.Finite || !Up.Finite) { Dock(o, "bad position"); return; }
            Pos = next;
            ShipDistance = (Pos - ShipEye).Length;
            o.host.camera.nearClipPlane = 0.3f;
        }

        static D3 Drive(D3 vel, D3 axis, double input, double push, double dt)
        {
            if (input != 0) return vel + axis * (input * push * dt);
            double along = D3.Dot(vel, axis);
            return vel - axis * (along * (1 - Math.Exp(-1.3 * Mod.Assist.Value * dt)));
        }

        /// <summary>Feels for rock along the motion and, turn by turn, to each side; slides along what it meets.</summary>
        static void Collide(ShipGuns guns, D3 rock, double dt)
        {
            double4x4 m = guns.ctx.toGrid;
            D3 cx = new D3(m.c0.x, m.c0.y, m.c0.z), cy = new D3(m.c1.x, m.c1.y, m.c1.z),
               cz = new D3(m.c2.x, m.c2.y, m.c2.z), c0 = new D3(m.c3.x, m.c3.y, m.c3.z);
            double scale = cx.Length;   // voxels per world unit
            if (scale < 1e-9) return;
            D3 at = cx * Pos.X + cy * Pos.Y + cz * Pos.Z + c0;

            void Feel(D3 dir, double reach)
            {
                dir = dir.Unit();
                if (dir.Length < 0.5) return;
                D3 g = (cx * dir.X + cy * dir.Y + cz * dir.Z).Unit();
                D3 to = at + g * (reach * scale);
                var hit = guns.FirstOnLine(at.Game(), to.X, to.Y, to.Z);
                if (hit == null) return;
                double gap = (new D3(hit.x + 0.5, hit.y + 0.5, hit.z + 0.5) - at).Length / scale;
                if (gap > reach) return;
                double into = D3.Dot(Vel, dir);
                if (into > 0) Vel -= dir * (into * 1.15);
                if (gap < Radius) Pos -= dir * Math.Min(Radius - gap, 4 * dt);
            }

            Feel(Vel, Radius + Vel.Length * dt * 2);
            D3 r = Right;
            D3 side = (feeler = (feeler + 1) % 6) switch
            {
                0 => r, 1 => r * -1, 2 => Up, 3 => Up * -1, 4 => Fwd, _ => rock - Pos,
            };
            Feel(side, Radius);
        }

        /// <summary>Where shots leave the capsule: just ahead and below the eye, slot 1 on the left, slot 2 on the right.</summary>
        public static D3 Muzzle(int slot) => MuzzleOf(Pos, Fwd, Up, slot);
        public static D3 MuzzleOf(D3 pos, D3 fwd, D3 up, int slot) =>
            pos + fwd * 1.6 - up * 0.7 + D3.Cross(fwd, up).Unit() * (slot == 0 ? -0.6 : 0.6);
    }
}
