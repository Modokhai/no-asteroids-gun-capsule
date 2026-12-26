using System;
using System.Collections.Generic;
using System.Diagnostics;
using Il2CppNoAsteroids;
using Unity.Mathematics;
using UnityEngine;

namespace GunCapsule
{
    /// <summary>
    /// Co-op. One capsule for the whole crew. The host's game owns the money, the level and the shots; it
    /// decides who has the capsule. Each copy of the mod talks over the game's own connection, in one message
    /// type the game does not use, so a crewmate without the mod is not disturbed.
    ///
    /// Positions travel in the rock's own grid, because each player's scene is placed differently around it.
    /// </summary>
    internal static class Crew
    {
        const int Message = 0xC7;       // the game uses 0x10 to 0x55 and skips types it does not know
        const int Version = 1;          // raise when the messages change; both players need the same

        const int Hello = 1;            // guest: I have the mod
        const int Status = 2;           // host: capsule level, who flies it
        const int Ask = 3;              // guest: may I launch?
        const int Pose = 4;             // the pilot's capsule, many times a second
        const int Release = 5;          // guest: docked

        const int Nobody = -1;
        const double PoseEvery = 0.05, StatusEvery = 2, HelloEvery = 4, HeardFor = 12, PilotLost = 3, AskFor = 3;

        static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        // ---- what this copy knows -------------------------------------------

        static CoopGame coop;
        static ShipGuns guns;
        static CrewPlay play;
        static bool wasPlaying, wasClient, broken;
        static double helloAt, statusAt, poseAt, askedAt, heardAt;

        static readonly Dictionary<int, double> modded = new Dictionary<int, double>();  // host: guests with the mod
        static bool mismatch;               // the other side runs another version of the mod
        static int hostLevel, hostPilot = Nobody;

        // The game's own "playing" is only ever true for a guest.
        static bool Playing => coop != null && (coop.client ? coop.playing : coop.hosting);
        static bool Client => coop != null && coop.client;
        static bool HostHeard => Now - heardAt < HeardFor && !mismatch;

        public static bool IsGuest => Playing && Client;

        /// <summary>The level this ship owns. In someone else's game that is the host's.</summary>
        public static int Level(State s) => IsGuest ? (HostHeard ? hostLevel : 0) : Upgrade.Level(s);

        /// <summary>Why co-op stops a launch now, or null.</summary>
        public static string Blocker()
        {
            if (!Playing) return null;
            if (broken) return Client || coop.crewSize > 0 ? "The capsule's co-op link failed. See the log." : null;
            if (Client && mismatch) return "You and the host need the same version of the Gun Capsule mod.";
            if (Client && !HostHeard) return "The host does not have the Gun Capsule mod.";
            if (Remote) return "Your crewmate is flying the capsule.";
            if (Client && hostPilot != Nobody && hostPilot != coop.myId) return "Your crewmate is flying the capsule.";
            return null;
        }

        /// <summary>A guest asks first, so two people cannot launch the same capsule.</summary>
        public static bool MustAsk => IsGuest;

        public static void AskLaunch()
        {
            askedAt = Now;
            Send(Begin(Ask), true);
        }

        /// <summary>True once, when the host has given this guest the capsule.</summary>
        public static bool Granted()
        {
            if (askedAt <= 0 || !IsGuest) return false;
            if (Now - askedAt > AskFor) { askedAt = 0; return false; }
            if (hostPilot != coop.myId) return false;
            askedAt = 0;
            return true;
        }

        public static void Docked()
        {
            if (!Playing) return;
            try
            {
                if (Client) { hostPilot = Nobody; Send(Begin(Release), true); }
                else SendStatus();
            }
            catch (Exception e) { Failed("dock message", e); }
        }

        // ---- the crewmate's capsule -----------------------------------------

        /// <summary>A crewmate is flying the capsule.</summary>
        public static bool Remote { get; private set; }
        static int remoteId = Nobody, remoteLevel;
        static bool remoteFlying, remoteKnown, craftUp;
        static double remoteAt;
        static D3 gridPos, gridFwd, gridUp;         // last told, in the rock's grid
        static D3 seenPos, seenFwd, seenUp;         // eased, for the eye
        static D3 pos, fwd, up;                     // last told, in this scene now

        /// <summary>In flight, whoever flies it.</summary>
        public static bool AnyOut => Capsule.Out || Remote;
        public static bool AnyFlying => Capsule.Out ? Capsule.Flying : Remote && remoteFlying && remoteKnown;
        public static bool ShipFires => Capsule.Out ? Capsule.ShipFires : remoteLevel >= Upgrade.FireControl;
        public static int Weapons => Capsule.Out ? Capsule.Weapons : Capsule.WeaponsAt(remoteLevel);

        /// <summary>Is this slot's gun away from the ship, on the capsule?</summary>
        public static bool Carried(int slot) => AnyOut && slot >= 0 && slot < Weapons;

        public static D3 Muzzle(int slot) => Capsule.Out
            ? Capsule.Muzzle(slot)
            : remoteKnown ? Capsule.MuzzleOf(pos, fwd, up, slot) : D3.From(guns.GunRock());

        static void SetRemote(int id, int level)
        {
            if (Remote && remoteId == id) { remoteLevel = level; return; }
            ClearRemote();
            Remote = true;
            remoteId = id;
            remoteLevel = level;
            remoteAt = Now;
            Mod.Log.Msg($"Crewmate {id} has the capsule, level {level}");
        }

        static void ClearRemote()
        {
            if (Remote) Mod.Log.Msg($"Crewmate {remoteId} no longer has the capsule");
            Remote = remoteFlying = remoteKnown = false;
            remoteId = Nobody;
            if (craftUp) Craft.Remove();
            craftUp = false;
        }

        static void ShowRemote(double dt)
        {
            if (!remoteKnown) return;
            var m = new Grid(guns);
            if (!m.Ok) return;
            pos = m.Place(gridPos);
            fwd = m.Turn(gridFwd).Unit();
            up = m.Turn(gridUp).Unit();
            if (!craftUp)
            {
                craftUp = true;
                seenPos = gridPos; seenFwd = gridFwd; seenUp = gridUp;
                Ship ship = guns.parts?.TryCast<SessionActors>()?.ship;
                if (ship != null) Craft.Build(ship, guns.s.state, Capsule.WeaponsAt(remoteLevel), pos, fwd, up);
                Craft.Show(true);
            }
            double k = 1 - Math.Exp(-14 * Math.Min(dt, 0.2));
            seenPos += (gridPos - seenPos) * k;
            seenFwd = (seenFwd + (gridFwd - seenFwd) * k).Unit();
            seenUp = (seenUp + (gridUp - seenUp) * k).Unit();
            D3 f = m.Turn(seenFwd).Unit(), u = m.Turn(seenUp).Unit();
            if (f.Length > 0.5 && u.Length > 0.5)
                Craft.Place(m.Place(seenPos), Quaternion.LookRotation(f.Unity(), u.Unity()));
        }

        /// <summary>The scene as the rock's grid sees it, and back.</summary>
        struct Grid
        {
            readonly D3 cx, cy, cz, c0;
            readonly double scale;
            public readonly bool Ok;
            public Grid(ShipGuns g)
            {
                double4x4 m = g.ctx.toGrid;
                cx = new D3(m.c0.x, m.c0.y, m.c0.z);
                cy = new D3(m.c1.x, m.c1.y, m.c1.z);
                cz = new D3(m.c2.x, m.c2.y, m.c2.z);
                c0 = new D3(m.c3.x, m.c3.y, m.c3.z);
                scale = D3.Dot(cx, cx);
                Ok = scale > 1e-12;
            }
            public D3 ToTurn(D3 v) => (cx * v.X + cy * v.Y + cz * v.Z).Unit();
            public D3 ToPlace(D3 v) => cx * v.X + cy * v.Y + cz * v.Z + c0;
            // The columns are square to each other and equally long, so the way back is the transpose.
            public D3 Turn(D3 g) => new D3(D3.Dot(cx, g), D3.Dot(cy, g), D3.Dot(cz, g)) * (1 / scale);
            public D3 Place(D3 g) => Turn(g - c0);
        }

        // ---- every frame ----------------------------------------------------

        public static void Tick(CoopGame c, double dt)
        {
            coop = c;
            if (broken) return;
            try
            {
                bool client = c.client, playing = Playing;
                if (playing != wasPlaying || client != wasClient)
                {
                    wasPlaying = playing;
                    wasClient = client;
                    Reset();
                    if (playing) Mod.Log.Msg(client ? "Co-op: joined a crew" : "Co-op: hosting a crew");
                }
                if (!playing) return;
                var p = c.game?.TryCast<CoopSeam>()?.cp;
                if (p == null) return;
                play = p;
                guns = p.shipGuns;
                if (guns == null) return;
                if (client) GuestTick(); else HostTick();
                if (Remote) ShowRemote(dt);
            }
            catch (Exception e) { Failed("co-op", e); }
        }

        static void Reset()
        {
            ClearRemote();
            modded.Clear();
            mismatch = false;
            hostLevel = 0;
            hostPilot = Nobody;
            helloAt = statusAt = poseAt = askedAt = 0;
            heardAt = double.NegativeInfinity;
        }

        static void GuestTick()
        {
            double now = Now;
            if (now - helloAt > HelloEvery) { helloAt = now; Send(Begin(Hello), true); }
            if (Capsule.Out)
            {
                if (hostPilot != coop.myId) Capsule.Dock(Mod.Aboard, "the host's game took the capsule back");
                else TellPose(coop.myId);
            }
            if (Remote && now - remoteAt > PilotLost * 2) ClearRemote();
        }

        static void HostTick()
        {
            double now = Now;
            if (Remote && (now - remoteAt > PilotLost || coop.Ready(remoteId) == null))
            {
                Mod.Log.Msg("Lost touch with the capsule's pilot");
                ClearRemote();
                SendStatus();
            }
            if (Capsule.Out) TellPose(coop.myId);
            if (now - statusAt > StatusEvery) SendStatus();
        }

        static void Failed(string where, Exception e)
        {
            broken = true;
            Mod.Log.Error("Capsule co-op is off, " + where + ": " + e);
            try { ClearRemote(); } catch { }
            if (Playing) Capsule.Dock(Mod.Aboard, "co-op error");
        }

        // ---- sending --------------------------------------------------------

        static Writer Begin(int kind) => coop.Word(Message).U8(kind).U8(Version);

        /// <summary>From a guest to the host, or from the host to every guest with the mod.</summary>
        static void Send(Writer w, bool reliable, int except = Nobody)
        {
            if (coop.client) { coop.ToHost(w, reliable); return; }
            foreach (int id in new List<int>(modded.Keys))
            {
                Peer peer = coop.Ready(id);
                if (peer == null) { if (Now - modded[id] > HeardFor) modded.Remove(id); }
                else if (id != except) coop.To(peer, w, reliable);
            }
        }

        static int Pilot => Capsule.Out ? coop.myId : Remote ? remoteId : Nobody;

        static void SendStatus()
        {
            statusAt = Now;
            if (modded.Count == 0 || guns == null) return;
            int level = Capsule.Out ? Capsule.Level : Remote ? remoteLevel : Upgrade.Level(guns.s.state);
            Send(Begin(Status).U8(level).U8(Pilot + 1), true);
        }

        static void TellPose(int id)
        {
            double now = Now;
            if (now - poseAt < PoseEvery) return;
            var m = new Grid(guns);
            if (!m.Ok) return;
            poseAt = now;
            Capsule.Body(out D3 p, out D3 f, out D3 u);
            SendPose(id, Capsule.Flying, m.ToPlace(p), m.ToTurn(f), m.ToTurn(u), Nobody);
        }

        static void SendPose(int id, bool flying, D3 p, D3 f, D3 u, int except)
        {
            Writer w = Begin(Pose).U8(id + 1).U8(flying ? 1 : 0);
            Put(w, p); Put(w, f); Put(w, u);
            Send(w, false, except);
        }

        static void Put(Writer w, D3 v) => w.F32(v.X).F32(v.Y).F32(v.Z);
        static D3 Take(Reader r) { double x = r.F32(), y = r.F32(), z = r.F32(); return new D3(x, y, z); }

        // ---- hearing --------------------------------------------------------

        /// <summary>A message from a guest, on the host. True when it was ours.</summary>
        public static bool FromGuest(Peer peer, int type, Reader r)
        {
            if (type != Message) return false;
            try
            {
                if (broken || !Playing || Client || peer == null || r.left < 2) return true;
                int kind = r.U8(), id = peer.id;
                if (r.U8() != Version)
                {
                    // Answer anyway, so the guest can say why it does not work.
                    if (kind == Hello) coop.To(peer, Begin(Status).U8(0).U8(0), true);
                    return true;
                }
                if (!modded.ContainsKey(id)) Mod.Log.Msg($"Crewmate {id} has the mod too");
                modded[id] = Now;
                switch (kind)
                {
                    case Hello:
                        SendStatus();
                        break;
                    case Ask:
                        int level = guns == null ? 0 : Upgrade.Level(guns.s.state);
                        if (Pilot == Nobody && level >= Upgrade.Pod) SetRemote(id, level);
                        SendStatus();
                        break;
                    case Release:
                        if (Remote && remoteId == id) { ClearRemote(); SendStatus(); }
                        break;
                    case Pose:
                        if (r.left < 38 || r.U8() != id + 1 || !Remote || remoteId != id) break;
                        if (HearPose(r)) SendPose(id, remoteFlying, gridPos, gridFwd, gridUp, id);
                        break;
                }
            }
            catch (Exception e) { Failed("message from a guest", e); }
            return true;
        }

        /// <summary>A message from the host, on a guest. True when it was ours.</summary>
        public static bool FromHost(int type, Reader r)
        {
            if (type != Message) return false;
            try
            {
                if (broken || !IsGuest || r.left < 2) return true;
                int kind = r.U8();
                bool same = r.U8() == Version;
                if (!same || mismatch)
                {
                    if (mismatch != !same) Mod.Log.Msg(same ? "Mod versions match" : "The host has another version of the mod");
                    mismatch = !same;
                    if (!same) { ClearRemote(); return true; }
                }
                if (!(Now - heardAt < HeardFor)) Mod.Log.Msg("The host has the mod too");
                heardAt = Now;
                if (kind == Status && r.left >= 2)
                {
                    hostLevel = Math.Min(r.U8(), Upgrade.Max);
                    hostPilot = r.U8() - 1;
                    if (hostPilot == Nobody || hostPilot == coop.myId) ClearRemote();
                    else SetRemote(hostPilot, hostLevel);
                }
                else if (kind == Pose && r.left >= 38 && r.U8() - 1 == remoteId && Remote) HearPose(r);
            }
            catch (Exception e) { Failed("message from the host", e); }
            return true;
        }

        static bool HearPose(Reader r)
        {
            bool flying = r.U8() == 1;
            D3 p = Take(r), f = Take(r).Unit(), u = Take(r).Unit();
            if (!p.Finite || !f.Finite || !u.Finite || p.Length > 1e5 || f.Length < 0.5 || u.Length < 0.5) return false;
            gridPos = p;
            gridFwd = f;
            gridUp = u;
            remoteFlying = flying;
            remoteAt = Now;
            if (!remoteKnown)
            {
                // Shots may be asked for before the next frame.
                var m = new Grid(guns);
                if (!m.Ok) return false;
                pos = m.Place(p);
                fwd = m.Turn(f).Unit();
                up = m.Turn(u).Unit();
                remoteKnown = true;
            }
            return true;
        }

        // ---- sharing the guns between the two seats (host only) --------------

        static GunEye pilotEye, otherEye;
        static GunAssignment before;
        static bool assigning;

        /// <summary>Is someone other than the pilot holding the ship's guns? Their guns keep the ship's own settings.</summary>
        public static bool OtherGunner { get; private set; }

        static bool Sharing => Playing && !Client && AnyOut;

        public static void AssignStart(GunSeat seat)
        {
            assigning = Sharing;
            pilotEye = otherEye = null;
            if (assigning) before = seat.g.assignment; else OtherGunner = false;
        }

        /// <summary>The game splits guns between two gunners as it likes. The capsule's belong to its pilot, so
        /// while it is out the game only gets to see the pilot; the other gunner is seated afterwards.</summary>
        public static void AtSeat(ref GunEye eye)
        {
            if (!assigning || eye == null) return;
            if (eye.by == Pilot) pilotEye = eye;
            else { otherEye = eye; eye = null; }
        }

        public static void AssignDone(GunSeat seat)
        {
            if (!assigning) return;
            assigning = false;
            OtherGunner = otherEye != null;
            if (otherEye == null) return;
            ShipGuns g = seat.g;
            State s = g.s.state;
            int mask = 0;
            for (int i = Weapons; i < s.slots.Count; i++)
                if (State.GunSlot(s, i) && State.SlotOn(s, i) && State.SlotFire(s, i) != Mod.Automatic
                    && !g.Auto(i) && g.CanPowerShot(i, s.slots[i])) mask |= 1 << i;
            GunAssignment a = g.assignment;
            if (pilotEye == null) a = GunAssignment.Empty;
            g.assignment = pilotEye != null && a.left == pilotEye.by
                ? new GunAssignment(a.left, otherEye.by, a.leftSlots, mask, a.held)
                : new GunAssignment(otherEye.by, a.right, mask, a.rightSlots, a.held);
            seat.Prepare(otherEye, before);
        }
    }
}
