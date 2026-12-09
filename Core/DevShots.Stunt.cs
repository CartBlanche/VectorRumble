#if DEVSHOT
using System;
using System.Reflection;
using Microsoft.Xna.Framework;

namespace VectorRumble
{
    /// <summary>
    /// Scripted moments for the trailer, saved as numbered pictures with real slow motion: the game itself advances in smaller
    /// steps, so every picture is a true frame. Needs VR_LOCK=1 VR_OPEN=pick VR_AUTOSTART=1 VR_AI=3 and VR_SHIP=1 (the player flies the Destroyer).
    ///
    ///   VR_STUNT=rocket          the Defender chases Bat-ter Up, which hops the Destroyer's rocket so that it hits the Defender
    ///   VR_STUNT=mine            Michelangelo, chased by Raphael, hops Donatello's mine; Raphael flies into it
    ///   VR_STUNT_DIR=&lt;folder&gt;     where the pictures go (60 a second of video); the game quits when the stunt is over
    ///   VR_SLOW=&lt;0.05..1&gt;         how fast time runs in the slow parts (default 0.2)
    ///
    /// Lines "[STUNT] &lt;event&gt; frame &lt;n&gt;" say in which picture each sound belongs.
    /// </summary>
    sealed partial class DevShots
    {
        const float RocketHopLead = 100f;   // px between rocket and jumper at take-off: the last moment that still shows the lift
        const float ChaseGap = 165f;        // px the chaser keeps behind the jumper
        const float ChaseSpeed = 115f;      // px a second, towards the shooter
        const float MissAngle = 0.2f;       // radians the chaser's shots go wide, one side then the other
        const double FireRocketAt = 1.7;    // seconds into the stunt

        Ship shooter, jumper, victim;
        double stuntStart = -1, impactAt = -1, nextLaser = 0.35;
        bool rocketFired, hopped, victimHit;
        int stuntFrame, lasersFired;

        // the turtles' colours, from ShipPalette
        const int Blue = 6, Purple = 7, Red = 5, Orange = 0;

        Ship layer;     // the mine stunt: who drops the mine

        void RunStunt(double now)
        {
            string stunt = Env("VR_STUNT");
            if (stunt != "rocket" && stunt != "mine" || !autoStarted || now < matchStartedAt + 4)
            {
                return;
            }

            World world = FrameMenuScreen.World;
            Vector2 size = world.Dimensions;
            float line = size.Y * 0.5f;

            if (stunt == "mine")
            {
                RunMine(now, world, line);
                return;
            }

            if (stuntStart < 0)
            {
                shooter = Cast(world, "Destroyer", "Leonardo", Blue);
                jumper = Cast(world, "Bat-ter Up", "Donatello", Purple);
                victim = Cast(world, "Defender", "Raphael", Red);
                if (shooter == null || jumper == null || victim == null)
                {
                    return;
                }

                SetStage(world, shooter, jumper, victim);
                Place(shooter, new Vector2(size.X * 0.12f, line), Vector2.Zero, MathHelper.PiOver2);
                Place(jumper, new Vector2(size.X * 0.62f, line), new Vector2(-ChaseSpeed, 0f), -MathHelper.PiOver2);
                Place(victim, new Vector2(size.X * 0.62f + ChaseGap, line), new Vector2(-ChaseSpeed, 0f), -MathHelper.PiOver2);
                jumper.ScriptedThrust = victim.ScriptedThrust = true;
                Wound(victim);
                stuntStart = now;
                return;
            }

            double time = now - stuntStart;

            // drag would stop the ships, so their speed is held
            if (!victimHit)
            {
                shooter.Velocity = Vector2.Zero;
                jumper.Velocity = new Vector2(-ChaseSpeed, 0f);
                victim.Velocity = new Vector2(-ChaseSpeed, 0f);
            }

            // the chase: shots that just miss, stopping before the rocket arrives
            if (time >= nextLaser && time < FireRocketAt - 0.1)
            {
                float side = lasersFired++ % 2 == 0 ? 1f : -1f;
                victim.FireRemote(WeaponKind.Laser, new Vector2(-(float)Math.Cos(MissAngle), side * (float)Math.Sin(MissAngle)));
                Mark("laser");
                nextLaser += 0.28;
            }

            if (!rocketFired && time >= FireRocketAt)
            {
                rocketFired = true;
                shooter.FireRemote(WeaponKind.Rocket, Vector2.UnitX);
                Mark("fire");
            }

            RocketProjectile rocket = null;
            foreach (var actor in world.Actors)
            {
                if (actor is RocketProjectile found && !found.Dead)
                {
                    rocket = found;
                }
            }

            float slow = (float)Math.Clamp(Seconds("VR_SLOW", 0.2), 0.05, 1);
            TimeScale = 1f;

            if (rocket != null)
            {
                float toJumper = jumper.Position.X - rocket.Position.X;
                if (!hopped && toJumper <= RocketHopLead)
                {
                    hopped = jumper.TryHop();
                    Mark("hop");
                }

                // slow from just before the take-off until the hit
                if (toJumper < RocketHopLead + 90f)
                {
                    TimeScale = slow;
                }
            }

            Hit(now, slow);
            EndFrame(now, time);
        }

        // Donatello drops a mine and flies on; Michelangelo, chased by Raphael, hops it, and Raphael does not
        void RunMine(double now, World world, float line)
        {
            const float speed = 190f, gap = 125f, hopLead = 75f;

            if (stuntStart < 0)
            {
                layer = Cast(world, "Destroyer", "Donatello", Purple);
                jumper = Cast(world, "Bat-ter Up", "Michelangelo", Orange);
                victim = Cast(world, "Defender", "Raphael", Red);
                shooter = Array.Find(world.Ships, s => s.Playing && s.Name == "Nimble");
                if (layer == null || jumper == null || victim == null)
                {
                    return;
                }

                SetStage(world, layer, jumper, victim);
                Place(layer, new Vector2(600f, line), new Vector2(170f, 0f), MathHelper.PiOver2);
                Place(jumper, new Vector2(250f, line), new Vector2(speed, 0f), MathHelper.PiOver2);
                Place(victim, new Vector2(250f - gap, line), new Vector2(speed, 0f), MathHelper.PiOver2);
                layer.ScriptedThrust = jumper.ScriptedThrust = victim.ScriptedThrust = true;
                Wound(victim);
                nextLaser = 0.2;
                stuntStart = now;
                return;
            }

            double time = now - stuntStart;
            if (!victimHit)
            {
                jumper.Velocity = new Vector2(speed, 0f);
                victim.Velocity = new Vector2(speed, 0f);
            }

            layer.Velocity = layer.Position.X < 1130f ? new Vector2(170f, 0f) : Vector2.Zero;

            if (!rocketFired && time >= 0.45)
            {
                rocketFired = true;     // here: the mine is down
                layer.FireRemote(WeaponKind.Mine, -Vector2.UnitX);
                Mark("fire");
            }

            MineProjectile mine = null;
            foreach (var actor in world.Actors)
            {
                if (actor is MineProjectile found && !found.Dead)
                {
                    mine = found;
                }
            }

            // stop shooting well before the mine, which a stray shot would set off
            if (time >= nextLaser && (mine == null || mine.Position.X - victim.Position.X > 320f) && time < 1.3)
            {
                float side = lasersFired++ % 2 == 0 ? 1f : -1f;
                victim.FireRemote(WeaponKind.Laser, new Vector2((float)Math.Cos(MissAngle), side * (float)Math.Sin(MissAngle)));
                Mark("laser");
                nextLaser += 0.28;
            }

            float slow = (float)Math.Clamp(Seconds("VR_SLOW", 0.2), 0.05, 1);
            TimeScale = 1f;

            if (mine != null && time > 0.8)
            {
                float toJumper = mine.Position.X - jumper.Position.X;
                if (!hopped && toJumper <= hopLead)
                {
                    hopped = jumper.TryHop();
                    Mark("hop");
                }

                if (toJumper < hopLead + 70f)
                {
                    TimeScale = slow;
                }
            }

            Hit(now, slow);
            EndFrame(now, time);
        }

        void Hit(double now, float slow)
        {
            if (rocketFired && !victimHit && victim.Dead)
            {
                victimHit = true;
                impactAt = now;
                jumper.ScriptedThrust = false;
                Mark("explosion");
            }

            if (victimHit && now - impactAt < 0.45)
            {
                TimeScale = slow;
            }
        }

        void EndFrame(double now, double time)
        {
            if (Env("VR_STUNT_DIR") is string dir)
            {
                System.IO.Directory.CreateDirectory(dir);
                Screenshots.Save(device, System.IO.Path.Combine(dir, $"frame{stuntFrame:D4}.png"));
            }

            // where everyone is, for the camera in the edit
            Console.WriteLine(FormattableString.Invariant($"[STUNT] at {stuntFrame} jumper {jumper.Position.X:F0} victim {victim.Position.X:F0}"));
            stuntFrame++;

            if (victimHit && now - impactAt > 1.4 || time > 8)
            {
                Console.WriteLine($"[STUNT] done, {stuntFrame} frames, victim destroyed: {victimHit}, jumper alive: {!jumper.Dead}");
                exit();
            }
        }

        // only the cast is left in the match, on the empty arena, with no power-ups and crisp outlines
        static void SetStage(World world, params Ship[] cast)
        {
            foreach (Ship other in world.Ships)
            {
                if (other.Playing && Array.IndexOf(cast, other) < 0)
                {
                    other.Pilot = null;
                    other.Selected = false;
                    typeof(Ship).GetField("playing", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(other, false);   // off the scoreboard too
                    world.Actors.Remove(other);   // hidden is not enough: it could still be hit
                }
            }

            typeof(World).GetField("powerUpTimer", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(world, 1000f);

            // set here rather than trusted to the pick screen, which the player's saved choices can overrule
            world.SelectedArena = Array.Find(world.ArenaManager.Arenas, a => a.Name == "Empty");

            // blur smears the ships' outlines; shots, made later, keep their trails
            foreach (Ship ship in cast)
            {
                typeof(VectorEngine.Simulation.Actor).GetField("useMotionBlur", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(ship, false);
            }
        }

        // already hurt, so one hit is enough
        static void Wound(Ship ship)
        {
            SetField(ship, "shieldStrength", 0f);
            SetField(ship, "shieldRechargeTimer", 60f);
        }

        static Ship Cast(World world, string shipName, string pilot, int colour)
        {
            Ship ship = Array.Find(world.Ships, s => s.Playing && s.Name == shipName);
            if (ship != null)
            {
                ship.Pilot = null;
                ship.Controls = null;
                ship.PilotName = pilot;
                ship.SetColor(ShipPalette.Colours[colour]);
            }

            return ship;
        }

        /// <summary>For an edit made from captured pictures: which sound started when, and where across the screen.</summary>
        public static void LogSound(string cue, float across) =>
            Console.WriteLine(FormattableString.Invariant($"[SOUND] {tick.TotalGameTime.TotalSeconds:F4} {cue} {across:F2}"));

        /// <summary>For picking the moments worth showing.</summary>
        public static void LogKill(string pilot, Vector2 at) =>
            Console.WriteLine(FormattableString.Invariant($"[KILL] {tick.TotalGameTime.TotalSeconds:F4} {at.X:F0} {at.Y:F0} {pilot}"));

        bool turtlesNamed;

        // VR_TURTLES=<arena name>: an ordinary match, with the four ships named and coloured as the turtles, on that arena
        void RunTurtles(double now)
        {
            if (Env("VR_TURTLES") is not string arena || turtlesNamed || !autoStarted || now < matchStartedAt + 0.1)
            {
                return;
            }

            World world = FrameMenuScreen.World;
            Ship[] playing = Array.FindAll(world.Ships, s => s.Playing);
            if (playing.Length < 4)
            {
                return;
            }

            turtlesNamed = true;
            (string, int)[] turtles = { ("Leonardo", Blue), ("Donatello", Purple), ("Raphael", Red), ("Michelangelo", Orange) };
            for (int i = 0; i < turtles.Length; i++)
            {
                playing[i].PilotName = turtles[i].Item1;
                playing[i].SetColor(ShipPalette.Colours[turtles[i].Item2]);
            }

            world.SelectedArena = Array.Find(world.ArenaManager.Arenas, a => a.Name == arena) ?? world.SelectedArena;
        }

        void Mark(string what) => Console.WriteLine($"[STUNT] {what} frame {stuntFrame}");

        static void Place(Ship ship, Vector2 position, Vector2 velocity, float rotation)
        {
            ship.Position = position;
            ship.Velocity = velocity;
            ship.Rotation = rotation;
        }

        static void SetField(Ship ship, string name, float value) =>
            typeof(Ship).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(ship, value);
    }
}
#endif
