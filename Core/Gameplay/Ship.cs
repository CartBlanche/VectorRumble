#region File Description
//-----------------------------------------------------------------------------
// Ship.cs
//
// Microsoft XNA Community Game Platform
// Copyright (C) Microsoft Corporation. All rights reserved.
//-----------------------------------------------------------------------------
#endregion

#region Using Statements
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Input;
using VectorRumble.Networking;
#endregion

namespace VectorRumble
{
    /// <summary>
    /// The ship, which is the primary playing-piece in the game.
    /// </summary>
    internal class Ship : Actor
    {
        /// <summary>The Vector Rumble world that owns this actor.</summary>
        protected new World world => (World)base.world;

        /// <summary>The Vector Rumble world that owns this ship.</summary>
        public new World World
        {
            get { return (World)base.World; }
            set { base.World = value; }
        }

        #region Constants
        /// <summary>
        /// The value of the spawn timer set when the ship dies.
        /// </summary>
        const float respawnTimerOnDeath = 5f;

        /// <summary>
        /// How long, in seconds, for the ship to fade in.
        /// </summary>
        const float fadeInTimerMaximum = 0.5f;

        /// <summary>
        /// The maximum value of the "safe" timer.
        /// </summary>
        const float safeTimerMaximum = 4f;

        /// <summary>
        /// The amount of drag applied to velocity per second, 
        /// as a percentage of velocity.
        /// </summary>
        const float dragPerSecond = 0.9f;

        /// <summary>
        /// The amount that the right-stick must be pressed to fire, squared so that
        /// we can use LengthSquared instead of Length, which has a square-root in it.
        /// </summary>
        const float fireThresholdSquared = 0.25f;

        /// <summary>
        /// The number of radians that the ship can turn in a second at full left-stick.
        /// </summary>
        const float rotationRadiansPerSecond = 6f;

        /// <summary>
        /// The maximum length of the velocity vector on a ship.
        /// </summary>
        const float velocityLengthMaximum = 320f;

        /// <summary>
        /// The maximum strength of the shield.
        /// </summary>
        const float shieldMaximum = 100f;

        /// <summary>
        /// How much the shield recharges per second.
        /// </summary>
        const float shieldRechargePerSecond = 50f;

        /// <summary>
        /// The duration of the shield-recharge timer when the ship is hit.
        /// </summary>
        const float shieldRechargeTimerOnDamage = 2.5f;

        /// <summary>
        /// The amount at which to vibrate the large motor if the timer is active.
        /// </summary>
        const float largeMotorSpeed = 0.5f;

        /// <summary>
        /// The amount at which to vibrate the small motor if the timer is active.
        /// </summary>
        const float smallMotorSpeed = 0.5f;

        /// <summary>
        /// The number of radians that the shield rotates per second.
        /// </summary>
        const float shieldRotationPeriodPerSecond = 2f;

        /// <summary>
        /// The relationship between the shield rotation and it's scale.
        /// </summary>
        const float shieldRotationToScaleScalar = 0.025f;

        /// <summary>
        /// The relationship between the shield rotation and it's scale period.
        /// </summary>
        const float shieldRotationToScalePeriodScalar = 4f;

        /// <summary>
        /// Particle system colors for the ship-explosion effect.
        /// </summary>
        static readonly Color[] explosionColors = 
        { 
            Color.Red, Color.Red, Color.Silver, Color.Gray, Color.Orange, 
            Color.Yellow, Color.DarkGray, Color.DarkRed
        };
        #endregion

        #region Fields
        /// <summary>
        /// If true, this ship is active in-game.
        /// </summary>
        private bool playing;

        /// <summary>
        /// If true, this ship is selected on the selection screen.
        /// </summary>
        private bool selected;

        /// <summary>
        /// The current score for this ship.
        /// </summary>
        private int score = 0;

        /// <summary>
        /// The speed at which the ship moves.
        /// </summary>
        private float speed = 480f;

        /// <summary>
        /// The strength of the shield.
        /// </summary>
        private float shieldStrength = 0f;

        /// <summary>
        /// The rotation of the shield effect.
        /// </summary>
        private float shieldRotation = 0f;

        /// <summary>
        /// The polygon used to render the shield effect
        /// </summary>
        private VectorPolygon shieldPolygon = null;

        /// <summary>
        /// The ship's current weapon.
        /// </summary>
        private Weapon weapon = null;

        /// <summary>
        /// The ship's additional mine-laying weapon.
        /// </summary>
        private MineWeapon mineWeapon = null;

        /// <summary>
        /// The controls of the player on this machine who flies the ship; null for a ship the computer or another
        /// machine flies.
        /// </summary>
        public ShipControls Controls { get; set; }

        /// <summary>
        /// The computer's pilot, for a ship that flies itself; null for a ship a person (or the network) flies.
        /// It takes the place of <see cref="Controls"/>: the ship reads what it asks for like any player's input.
        /// </summary>
        internal AIPilot Pilot { get; set; }

        /// <summary>The shield, from 0 (gone) to 1 (full).</summary>
        public float ShieldFraction => shieldStrength / shieldMaximum;

        /// <summary>
        /// What the player asked of this ship at the last <see cref="ProcessInput"/>.
        /// </summary>
        public ShipInput Input { get; private set; }

        /// <summary>
        /// The player slot of this ship in a network match (the same on every machine), or -1.
        /// </summary>
        public int Slot { get; set; } = -1;

        /// <summary>
        /// True for a ship another machine flies in a LAN match. It takes no input here; its
        /// position comes from the network through <see cref="ApplyRemoteState"/>.
        /// </summary>
        public bool IsRemote { get; set; }

        /// <summary>
        /// True while a menu is over the game and the world carries on (a network match): the
        /// player's controls then steer the menu, not the ship.
        /// </summary>
        public bool InputSuspended { get; set; }

        /// <summary>
        /// Timer for how much longer to vibrate the small motor.
        /// </summary>
        private float smallMotorTimer = 0f;

        /// <summary>
        /// Timer for how much longer to vibrate the large motor.
        /// </summary>
        private float largeMotorTimer = 0f;

        /// <summary>
        /// Timer for how much longer the player has to wait for the ship to respawn.
        /// </summary>
        private float respawnTimer = 0f;

        /// <summary>
        /// Timer for how long until the shield starts to recharge.
        /// </summary>
        private float shieldRechargeTimer = 0f;

        /// <summary>
        /// Timer for how long the player is safe after spawning.
        /// </summary>
        private float safeTimer = 0f;

        /// <summary>
        /// Timer for how long the player has been spawned for, to fade in
        /// </summary>
        private float fadeInTimer = 0f;
        #endregion

        #region Properties
        /// <summary>Its pilot left this network match: no longer playing, but still on the scoreboard.</summary>
        public bool Left { get; internal set; }

        public bool Playing
        {
            get { return playing; }
        }

        public bool Selected
        {
            get { return selected; }
            set { selected = value; }
        }

        public bool Safe
        {
            get { return (safeTimer > 0f); }
            set {
                if (value)
                {
                    safeTimer = safeTimerMaximum;
                }
                else
                {
                    safeTimer = 0f;
                }
            }
        }

        public int Score
        {
            get { return score; }
            set { score = value; }
        }

        public string Name { get; set; }

        /// <summary>The pilot flying this ship, as the scoreboard names them. Empty: the ship's own name.</summary>
        public string PilotName { get; set; }

        /// <summary>What the scoreboard calls this ship: its pilot, or the ship when nobody has been named.</summary>
        public string ScoreName => string.IsNullOrEmpty(PilotName) ? Name : PilotName;

        public string PlayerIndex { get; set; }

        public PlayerIndex PlayerStringToIndex { get { return StringToPlayerIndexMapper[PlayerIndex]; } }

        private Dictionary<string, PlayerIndex> StringToPlayerIndexMapper = new Dictionary<string, PlayerIndex> {
            { "One", Microsoft.Xna.Framework.PlayerIndex.One },
            { "Two",  Microsoft.Xna.Framework.PlayerIndex.Two },
            { "Three", Microsoft.Xna.Framework.PlayerIndex.Three },
            { "Four",  Microsoft.Xna.Framework.PlayerIndex.Four }
        };
        #endregion

        #region Initialization

        /// <summary>
        /// Construct a new ship.
        /// </summary>
        public Ship()
        {
            Initialize();
        }

        internal void Initialize()
        {
            mass = 32f;
            playing = false;
            hullRadius = 20f * ActorScale.Value;
            radius = hullRadius;
            shieldPolygon = VectorPolygon.CreateCircle(Vector2.Zero, hullRadius, 16);
        }

        /// <summary>The collision radius with the shield up, in pixels (already scaled): the ship's own Radius from its file, kept in the editor's range. With the shield down it is 70% of this.</summary>
        float hullRadius = 20f;
        const float shieldDownRadiusRatio = 0.7f; // 14 px against 20, as it was before ships had a radius of their own

        /// <summary>Makes the outline as much bigger as <see cref="ActorScale"/> says. Call once, when the ship's file has been loaded.</summary>
        internal void ApplyScale()
        {
            thrusters = null;
            hullRadius = Math.Min(24f, Math.Max(12f, Radius)) * ActorScale.Value;
            radius = hullRadius;
            shieldPolygon = VectorPolygon.CreateCircle(Vector2.Zero, hullRadius, 16);
            if (ActorScale.Value == 1f || Shape == null) return;
            Vector2[] points = new Vector2[Shape.Points.Length];
            for (int i = 0; i < points.Length; i++) points[i] = Shape.Points[i] * ActorScale.Value;
            Shape = new VectorPolygon(points);
        }
        #endregion

        #region Hop
        /// <summary>How long a hop lasts, in seconds.</summary>
        public const float HopDuration = 0.7f;

        /// <summary>The time from one take-off to the next possible one, in seconds.</summary>
        public const float HopCooldown = 1.5f;

        /// <summary>How much bigger the ship is drawn at the top of a hop (0.4 is 40% bigger).</summary>
        public const float HopGrowth = 0.4f;

        /// <summary>How hard two ships are pushed apart when one lands on the other, in pixels a second.</summary>
        const float landingPush = 220f;

#if DEVSHOT
        float devClock;
        internal bool ScriptedThrust;   // a scripted stunt moves the ship itself, and still wants its flames
        Random demoRandom;
        float demoTimer, demoWaited;
        bool demoArmed;

        // The video: the computer's pilots on the copies of the game started with VR_DEMOHOP hop every 10 to 15 s. The hop is timed to clear a shot that
        // is about to reach the ship (a rocket, a laser, a mine drifting in), so the shot passes under it at the top of the
        // hop; if none comes within 6 s it hops anyway.
        void DemoHopUpdate(float elapsedTime)
        {
            if (demoRandom == null)
            {
                demoRandom = new Random((DevShots.Seed ?? 1) * 7 + (PilotName ?? "").Length);
            }

            if (!demoArmed)
            {
                demoArmed = true;
                demoTimer = 10f + (float)demoRandom.NextDouble() * 5f;
                demoWaited = 0f;
            }

            demoTimer -= elapsedTime;
            if (demoTimer > 0f || !CanHop)
            {
                return;
            }

            demoWaited += elapsedTime;
            Projectile over = ShotArrivingSoon();
            if (over != null || demoWaited > 6f)
            {
                Console.WriteLine("[DEVSHOT] demo hop, " + PilotName + (over != null ? " over a " + over.GetType().Name : " with nothing coming"));
                TryHop();
                demoArmed = false;
            }
        }

        // a shot that will pass within reach of the ship in 0.2 to 0.45 s (the top of a hop is at 0.35 s)
        Projectile ShotArrivingSoon()
        {
            foreach (Actor actor in world.Actors)
            {
                if (actor is Projectile shot && !shot.Dead && shot.Owner != this)
                {
                    Vector2 toMe = position - shot.Position;
                    Vector2 relative = shot.Velocity - velocity;
                    float speedSquared = relative.LengthSquared();
                    if (speedSquared < 1f)
                    {
                        continue;
                    }

                    float time = Vector2.Dot(toMe, relative) / speedSquared;
                    if (time < 0.2f || time > 0.45f)
                    {
                        continue;
                    }

                    if ((toMe - relative * time).Length() < radius + shot.Radius + 6f)
                    {
                        return shot;
                    }
                }
            }

            return null;
        }
#endif
        float hopTime = -1f;            // seconds since take-off, or -1 on the ground
        float hopCooldownLeft;
        Vector2[] hullBase;             // the outline at normal size, for drawing it bigger in the air
        VectorPolygon hullBaseOf;
        float hullScale = 1f;

        /// <summary>How high the ship is: 0 on the ground, 1 at the top of a hop.</summary>
        public float Height { get; private set; }

        /// <summary>True while the ship is in the air: shots and other ships pass under it, asteroids and walls still stop it.</summary>
        public bool Airborne => Height > 0f;

        /// <summary>True when a hop would start now: this machine's own live ship, on the ground, and rested.</summary>
        public bool CanHop => !IsRemote && selected && playing && !dead && hopTime < 0f && hopCooldownLeft <= 0f;

        /// <summary>The height as sent to the other machines: 0 on the ground, 1 to 255 in the air.</summary>
        internal byte HeightByte => Height <= 0f ? (byte)0 : (byte)Math.Max(1, Math.Round(Height * 255f));

        /// <summary>Starts a hop if one can start. Momentum is kept: a hop changes nothing but the height.</summary>
        public bool TryHop()
        {
            if (!CanHop)
            {
                return false;
            }

            hopTime = 0f;
            hopCooldownLeft = HopCooldown;
            Height = HopHeightAt(0f);
            world.PlaySound("hop", position);
            return true;
        }

        static float HopHeightAt(float time) =>
            Math.Max(0.02f, (float)Math.Sin(Math.PI * Math.Min(time, HopDuration) / HopDuration));

        void UpdateHop(float elapsedTime)
        {
            hopCooldownLeft = Math.Max(0f, hopCooldownLeft - elapsedTime);
            if (hopTime < 0f)
            {
                return;
            }

            hopTime += elapsedTime;
            if (hopTime >= HopDuration)
            {
                Land();
            }
            else
            {
                Height = HopHeightAt(hopTime);
            }
        }

        // down again: a ship that comes down on another is shoved clear of it, nobody is hurt
        void Land()
        {
            hopTime = -1f;
            Height = 0f;
            Shockwave.Emit(world.Particles, position, Shockwave.LandingRadius, new Color(color.R, color.G, color.B));
            foreach (Actor actor in world.Actors)
            {
                if (actor is Ship other && other != this && !other.Dead && other.Playing && !other.Airborne)
                {
                    Vector2 apart = position - other.Position;
                    float reach = radius + other.Radius;
                    if (apart.LengthSquared() < reach * reach)
                    {
                        apart = apart.LengthSquared() > 0.01f ? Vector2.Normalize(apart) : new Vector2((float)Math.Sin(rotation), -(float)Math.Cos(rotation));
                        velocity += apart * landingPush;
                        if (!other.IsRemote)
                        {
                            other.Velocity -= apart * landingPush;
                        }
                    }
                }
            }
        }

        // back on the ground, with the outline at its normal size
        void ResetHop()
        {
            hopTime = -1f;
            hopCooldownLeft = 0f;
            Height = 0f;
            SetHullScale(1f);
        }

        // the outline is drawn bigger at the top of a hop: the points are set from the normal ones, only when the size changes
        void SetHullScale(float scale)
        {
            if (Shape == null)
            {
                return;
            }

            if (hullBaseOf != Shape)
            {
                hullBase = (Vector2[])Shape.Points.Clone();
                hullBaseOf = Shape;
                hullScale = 1f;
            }

            if (scale == hullScale)
            {
                return;
            }

            for (int i = 0; i < hullBase.Length; i++)
            {
                Shape.Points[i] = hullBase[i] * scale;
            }

            hullScale = scale;
        }

        // a dim copy of the outline a little down and to the right: close under a ship on the ground, further away and fainter in the air
        void DrawShadow(LineBatch lineBatch)
        {
            if (Shape == null)
            {
                return;
            }

            Vector2 offset = new Vector2(3f + 20f * Height, 4f + 26f * Height) * ActorScale.Value;
            Shape.Transform(Matrix.CreateRotationZ(rotation) * Matrix.CreateTranslation(position.X + offset.X, position.Y + offset.Y, 0f));
            float alpha = (0.2f - 0.08f * Height) * color.A;
            lineBatch.DrawEmptyPolygon(Shape, new Color(color.R, color.G, color.B, (byte)alpha));
        }

        /// <summary>A ship in the air is not touched by other ships or by shots, and does not touch them.</summary>
        public override bool Touch(Actor target)
        {
            if (target is Ship other && (Airborne || other.Airborne))
            {
                return false;
            }

            if (Airborne && target is Projectile)
            {
                return false;
            }

            return base.Touch(target);
        }
        #endregion

        #region Update
        /// <summary>
        /// Update the ship.
        /// </summary>
        /// <param name="elapsedTime">The amount of elapsed time, in seconds.</param>
        public override void Update(float elapsedTime)
        {
            // process all input
            ProcessInput(elapsedTime, InputSuspended);

            // a remote ship is placed by the network, and is not simulated here beyond what
            // the screen shows: its own machine decides everything else and tells us
            if (IsRemote)
            {
                UpdateRemote(elapsedTime);
                base.Update(elapsedTime);
                return;
            }

            // if this player hasn't joined the game, then quit now
            if (!selected)
            {
                return;
            }

            if (dead)
            {
                // if we've died, then we're counting down to respawning
                if (respawnTimer > 0f)
                {
                    respawnTimer = Math.Max(respawnTimer - elapsedTime, 0f);
                }
                if (respawnTimer <= 0f)
                {
                    Spawn(true);
                }
            }
            else
            {
                UpdateHop(elapsedTime);
#if DEVSHOT
                devClock += elapsedTime;
                if (DevShots.HopAt is float at && devClock >= at && (devClock - at) % 2f < elapsedTime)
                {
                    TryHop();
                }
                if (DevShots.DemoHop && Pilot != null)
                {
                    DemoHopUpdate(elapsedTime);
                }
                if (DevShots.DieAt is float dieAt && devClock >= dieAt && devClock < dieAt + elapsedTime * 1.5f)
                {
                    Die(null);
                }
#endif
                // apply drag to the velocity
                velocity -= velocity * (elapsedTime * dragPerSecond);
                if (velocity.LengthSquared() <= 0f)
                {
                    velocity = Vector2.Zero;
                }
                // decrement the heal timer if necessary
                if (shieldRechargeTimer > 0f)
                {
                    shieldRechargeTimer = Math.Max(shieldRechargeTimer - elapsedTime,
                        0f);
                }
                // recharge the shields if the timer has come up
                if (shieldRechargeTimer <= 0f)
                {
                    if (shieldStrength < 100f)
                    {
                        shieldStrength = Math.Min(100f,
                            shieldStrength + shieldRechargePerSecond * elapsedTime);
                    }
                }
            }

            // update the weapons
            if (weapon != null)
            {
                weapon.Update(elapsedTime);
            }
            if (mineWeapon != null)
            {
                mineWeapon.Update(elapsedTime);
            }

            // decrement the safe timer
            if (safeTimer > 0f)
            {
                safeTimer = Math.Max(safeTimer - elapsedTime, 0f);
            }

            // update the radius based on the shield
            radius = (shieldStrength > 0f) ? hullRadius : hullRadius * shieldDownRadiusRatio;

            // update the spawn-in timer
            if (fadeInTimer < fadeInTimerMaximum)
            {
                fadeInTimer = Math.Min(fadeInTimer + elapsedTime,
                    fadeInTimerMaximum);
            }

            // update and apply the vibration
            smallMotorTimer -= elapsedTime;
            largeMotorTimer -= elapsedTime;

            // only the ship a player flies shakes a pad (the computer's ships have no controls, and so shake none)
            if (!VectorEngine.Platform.IsMobile && Controls != null)
            {
                GamePad.SetVibration(Controls.Pad,
                    (largeMotorTimer > 0f) ? largeMotorSpeed : 0f,
                    (smallMotorTimer > 0f) ? smallMotorSpeed : 0f);
            }
            
            base.Update(elapsedTime);
        }
        #endregion


        #region Thrusters
        // The thrust flame: a filled triangle at each thruster, longer and brighter the harder the ship pushes, flickering.
        // For now a thruster sits at each of the outline's rearmost points (up to 3); a ship file will say where they go.
        const int maxThrusters = 3;
        const float flameLength = 6f;        // px at scale 1
        const float flameHalfWidth = 2.5f;
        const float flameRampPerSecond = 8f; // how fast the flame grows and dies away
        const float turnFlameSwing = 0.4f;   // how much stronger the outer flames get, and the inner ones weaker, in a full-rate turn
        const float turnPuffStrength = 0.75f; // the size of the puff a turn alone gives, against a full flame
        const float turnPuffOffset = 3f;      // px at scale 1 that a middle thruster's puff sits to the outer side
        const float turnFlameSpan = 8f;      // px at scale 1 from the middle at which a thruster takes the full swing

        /// <summary>True while the ship is pushing: a person or an AI thrusting, or a remote ship moving the way it faces.</summary>
        bool thrustWanted;
        float thrustLevel;
        float flameTime;
        float lastFlameRotation, turnLevel; // turnLevel: -1 (full left) to 1 (full right), smoothed
        Thruster[] thrusters;
        VectorPolygon flameOuter, flameInner;
        readonly Random flameRandom = new Random();

        /// <summary>The flame is amber, unless the ship is a red, orange or yellow one that an amber flame would vanish against: then it is ice blue.</summary>
        static Color FlameColour(Color ship)
        {
            int max = Math.Max(ship.R, Math.Max(ship.G, ship.B)), min = Math.Min(ship.R, Math.Min(ship.G, ship.B));
            Color amber = new Color(255, 160, 0);
            if (max - min < 60) return amber; // grey or white: amber shows
            float hue;
            if (max == ship.R) hue = 60f * (((ship.G - ship.B) / (float)(max - min) + 6f) % 6f);
            else if (max == ship.G) hue = 60f * ((ship.B - ship.R) / (float)(max - min) + 2f);
            else hue = 60f * ((ship.R - ship.G) / (float)(max - min) + 4f);
            float apart = Math.Abs((hue - 30f + 540f) % 360f - 180f); // degrees from amber, round the colour wheel
            return apart < 60f ? new Color(110, 200, 255) : amber;
        }

        Thruster[] FindThrusters()
        {
            // the file's own thrusters, moved out with the outline
            if (Thrusters != null)
            {
                var placed = new Thruster[Thrusters.Length];
                for (int i = 0; i < placed.Length; i++) placed[i] = new Thruster(Thrusters[i].At * ActorScale.Value, Thrusters[i].Size);
                return placed;
            }

            // the file says nothing: a flame at each of the outline's rearmost points
            if (Shape == null || Shape.Points.Length == 0) return new Thruster[0];
            float rear = float.MinValue;
            foreach (Vector2 p in Shape.Points) rear = Math.Max(rear, p.Y);
            var found = new List<Thruster>();
            foreach (Vector2 p in Shape.Points)
            {
                if (p.Y >= rear - 1f * ActorScale.Value && found.Count < maxThrusters) found.Add(new Thruster(p, 1f));
            }
            return found.ToArray();
        }

        void DrawThrusters(float elapsedTime, LineBatch lineBatch)
        {
            float step = flameRampPerSecond * elapsedTime;
            thrustLevel = thrustWanted ? Math.Min(1f, thrustLevel + step) : Math.Max(0f, thrustLevel - step);

            // how hard the ship is turning, from how its heading changed (so a remote ship shows it too)
            float spin = elapsedTime > 0f ? MathHelper.WrapAngle(rotation - lastFlameRotation) / elapsedTime / rotationRadiansPerSecond : 0f;
            lastFlameRotation = rotation;
            turnLevel += (MathHelper.Clamp(spin, -1f, 1f) - turnLevel) * Math.Min(1f, 10f * elapsedTime);
            if (thrustLevel <= 0f && Math.Abs(turnLevel) < 0.05f) return;

            thrusters ??= FindThrusters();
            if (flameOuter == null)
            {
                flameOuter = new VectorPolygon(new[] { new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(-1f, 0f) });
                flameInner = new VectorPolygon(new[] { new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(-1f, 0f) });
            }

            flameTime += elapsedTime;
            float scale = ActorScale.Value;
            Matrix placeOnShip = Matrix.CreateScale(1f + HopGrowth * Height) * Matrix.CreateRotationZ(rotation) * Matrix.CreateTranslation(position.X, position.Y, 0f);
            Color flame = FlameColour(color);
            Color flameCore = Color.Lerp(flame, Color.White, 0.7f);
            foreach (Thruster thruster in thrusters)
            {
                Vector2 at = thruster.At;
                float side = MathHelper.Clamp(at.X / (turnFlameSpan * scale), -1f, 1f);

                // turning on its own: only the outer thrusters puff (a middle one puffs from its outer side)
                float puff = 0f;
                if (Math.Abs(side) < 0.2f)
                {
                    puff = Math.Abs(turnLevel) * turnPuffStrength;
                    at.X -= turnLevel * (1f - thrustLevel) * turnPuffOffset * scale; // none while thrusting: the flame stays centred
                }
                else if (side * turnLevel < 0f)
                {
                    puff = Math.Abs(turnLevel) * turnPuffStrength;
                }

                float level = Math.Max(thrustLevel, puff);
                float alpha = level * color.A / 255f;
                float flicker = 1f + 0.25f * (float)Math.Sin(flameTime * 40f + at.X) + 0.2f * (float)flameRandom.NextDouble();
                // turning right is the left flames pushing harder (and the right ones easing), and the other way round
                float turning = thrustLevel > 0f ? 1f - turnFlameSwing * turnLevel * side : 1f;
                float length = flameLength * scale * thruster.Size * level * flicker * turning;
                float half = flameHalfWidth * scale * thruster.Size * (0.8f + 0.2f * level);
                Matrix toThruster = Matrix.CreateTranslation(at.X, at.Y, 0f) * placeOnShip;

                flameOuter.Transform(Matrix.CreateScale(half, length, 1f) * toThruster);
                lineBatch.DrawFilledPolygon(flameOuter, flame * (0.4f * alpha));
                lineBatch.DrawEmptyPolygon(flameOuter, flame * alpha);
                flameInner.Transform(Matrix.CreateScale(half * 0.5f, length * 0.6f, 1f) * toThruster);
                lineBatch.DrawFilledPolygon(flameInner, flameCore * (0.9f * alpha));
            }
        }
        #endregion
        #region Drawing
        /// <summary>
        /// Render the ship.
        /// </summary>
        /// <param name="elapsedTime">The amount of elapsed time, in seconds.</param>
        /// <param name="lineBatch">The LineBatch to render to.</param>
        public override void Draw(float elapsedTime, LineBatch lineBatch)
        {
            // if the ship isn't in the game, or it's dead, don't draw
            if ((!selected) || (dead))
            {
                return;
            }

            DrawShadow(lineBatch);
            SetHullScale(1f + HopGrowth * Height);

            // We won't have shields during selection
            if (shieldPolygon != null)
            {
                // update the shield rotation
                shieldRotation += elapsedTime * shieldRotationPeriodPerSecond;

                // calculate the current color
                color = new Color(color.R, color.G, color.B, (byte)(255f * fadeInTimer /
                    fadeInTimerMaximum));

                // transform the shield polygon
                Matrix translationMatrix = Matrix.CreateTranslation(position.X,
                    position.Y, 0f);

                shieldPolygon.Transform(Matrix.CreateScale((1f + HopGrowth * Height) * (1f + shieldRotationToScaleScalar
                    * (float)Math.Cos(shieldRotation * shieldRotationToScalePeriodScalar))) *
                    Matrix.CreateRotationZ(shieldRotation) * translationMatrix);

                // draw the shield
                if (Safe)
                {
                    lineBatch.DrawEmptyPolygon(shieldPolygon, color);
                }
                else if (shieldStrength > 0f)
                {
                    lineBatch.DrawEmptyPolygon(shieldPolygon, new Color(color.R, color.G,
                        color.B, (byte)(255f * shieldStrength / shieldMaximum)), true);
                }
            }
            base.Draw(elapsedTime, lineBatch);
            DrawThrusters(elapsedTime, lineBatch);

            if (Pilot != null && AIPilot.ShowDebug && !dead)
            {
                Pilot.DebugDraw(lineBatch);
            }
        }
        #endregion

        #region Interaction
        /// <summary>
        /// Takes the ship out of the last match, so that <see cref="PlayGame"/> starts it afresh: no score, and spawned anew
        /// with a full shield and the first weapon.
        /// </summary>
        internal void ResetForNewGame()
        {
            Left = false;
            playing = false;
            dead = true;
            respawnTimer = 0f;
        }

        /// <summary>
        /// Set the ship up to play the game, if it's not in it already.
        /// </summary>
        public void PlayGame()
        {
            if (!playing)
            {
                playing = true;
                score = 0;
                Spawn(true);
            }
        }


        /// <summary>The weapon the ship fires now (a laser until it picks up another), for the computer's pilots to judge a power-up by.</summary>
        internal Weapon CurrentWeapon => weapon;

        /// <summary>
        /// Assigns the new weapon to the ship.
        /// </summary>
        /// <param name="weapon">The new weapon.</param>
        public void SetWeapon(Weapon weapon)
        {
            if (weapon != null)
            {
                this.weapon = weapon;
            }
        }


        /// <summary>
        /// Damage this ship by the amount provided.
        /// </summary>
        /// <remarks>
        /// This function is provided in lieu of a Life mutation property to allow 
        /// classes of objects to restrict which kinds of objects may damage them,
        /// and under what circumstances they may be damaged.
        /// </remarks>
        /// <param name="source">The actor responsible for the damage.</param>
        /// <param name="damageAmount">The amount of damage.</param>
        /// <returns>If true, this object was damaged.</returns>
        public override bool Damage(Actor source, float damageAmount)
        {
            // shots, mines and rockets (and their blasts) pass under a ship in the air
            if (Airborne && source is Projectile)
            {
                return false;
            }

            // in a network match the host decides what hits which ship and tells the ship's owner
            NetworkMatch match = world.Match;
            if (match != null)
            {
                return match.RouteDamage(this, source, damageAmount);
            }

            return ApplyDamage(source, damageAmount);
        }


        /// <summary>
        /// Hurts this ship: the shield takes the damage first, then life.
        /// </summary>
        /// <returns>If true, the ship was damaged.</returns>
        internal bool ApplyDamage(Actor source, float damageAmount)
        {
            // if the safe timer hasn't yet gone off, then the ship can't be hurt
            if (safeTimer > 0f)
            {
                return false;
            }

            // tickle the gamepad vibration motors
            FireGamepadMotors(0f, 0.25f);

            // a computer's pilot turns to whoever shot it
            Pilot?.Hurt((source as Projectile)?.Owner ?? source as Ship);

            // once you're hit, the shield-recharge timer starts over
            shieldRechargeTimer = 2.5f;

            // damage the shield first, then life
            if (shieldStrength <= 0f)
            {
                life -= damageAmount;
            }
            else
            {
                shieldStrength -= damageAmount;
                if (shieldStrength < 0f)
                {
                    // shield has the overflow value as a negative value, just add it
                    life += shieldStrength;
                    shieldStrength = 0f;
                }
            }

            // if the ship is out of life, it dies
            if (life < 0f)
            {
                Die(source);
            }

            return true;
        }


        /// <summary>
        /// Kills this ship, in response to the given actor.
        /// </summary>
        /// <param name="source">The actor responsible for the kill.</param>
        public override void Die(Actor source)
        {
            if (dead == false)
            {
#if DEVSHOT
                DevShots.LogKill(PilotName, position);
#endif
                // hit the gamepad vibration motors
                FireGamepadMotors(0.75f, 0.25f);
                // play several explosion cues
                world.PlaySound("playerDeath", this.position);
                // add several particle systems for effect
                world.Particles.Emit(ParticleEffects.Burst(128, 64f, 256f, 3f, 0.05f, explosionColors), this.position);
                world.Particles.Emit(ParticleEffects.Burst(64, 256f, 1024f, 3f, 0.05f, explosionColors), this.position);
                Shockwave.Emit(world.Particles, this.position, Shockwave.ShipRadius, new Color(color.R, color.G, color.B));
                // reset the respawning timer
                respawnTimer = respawnTimerOnDeath;

                NetworkMatch match = world.Match;
                if (match != null)
                {
                    // in a network match the host keeps the score; a ship that is flown on another
                    // machine is shown exploding because that machine said so
                    if (!IsRemote)
                    {
                        match.OnShipDestroyed(this, source);
                    }
                }
                else
                {
                    // change the score
                    Ship ship = source as Ship;
                    if (ship == null)
                    {
                        Projectile projectile = source as Projectile;
                        if (projectile != null)
                        {
                            ship = projectile.Owner;
                        }
                    }
                    if (ship != null)
                    {
                        if (ship == this)
                        {
                            // reduce the score, since i blew myself up
                            ship.Score--;
                        }
                        else
                        {
                            // add score to the ship who shot this object
                            ship.Score++;
                        }
                    }
                    else
                    {
                        // if it wasn't a ship, then this object loses score
                        this.Score--;
                    }
                }

                // ships should not be added to the garbage list, so just set dead
                ResetHop();
                dead = true;
            }
        }


        /// <summary>
        /// Place this ship in the world.
        /// </summary>
        /// <param name="findSpawnPoint">
        /// If true, the actor's position is changed to a valid, non-colliding point.
        /// </param>
        public override void Spawn(bool findSpawnPoint)
        {
            // do not call the base Spawn, as the actor never is added or removed when
            // dying or respawning, because we always need to be processing input
            // respawn this actor
            if (dead == true)
            {
                // I LIVE
                dead = false;
                // find a new spawn point if requested
                if (findSpawnPoint)
                {
                    position = world.FindSpawnPoint(this);
                }
                // reset the velocity
                velocity = Vector2.Zero;
                // reset the shield and life values
                life = 25f;
                shieldStrength = shieldMaximum;
                // reset the safety timers
                safeTimer = safeTimerMaximum;
                // create the default weapons
                ResetHop();
                weapon = new LaserWeapon(this);
                mineWeapon = new MineWeapon(this);
                // play the ship-spawn cue
                world.PlaySound("playerSpawn", this.position);
                // add a particle effect at the ship's new location
                world.Particles.Emit(ParticleEffects.Burst(32, 32f, 64f, 2f, 0.1f, new Color[] { this.color }), this.position);
                // remind the player that we're spawning
                FireGamepadMotors(0.25f, 0f);
            }
        }

        /// <summary>
        /// The timers a remote ship needs to be shown right: its respawn, and the fade-in and
        /// safe time after it.
        /// </summary>
        private void UpdateRemote(float elapsedTime)
        {
            if (!selected)
            {
                return;
            }

            if (dead)
            {
                // the ship's machine respawns it at the same moment; the network then places it
                respawnTimer = Math.Max(respawnTimer - elapsedTime, 0f);
                if (respawnTimer <= 0f)
                {
                    Spawn(false);
                }
            }

            if (safeTimer > 0f)
            {
                safeTimer = Math.Max(safeTimer - elapsedTime, 0f);
            }
            if (fadeInTimer < fadeInTimerMaximum)
            {
                fadeInTimer = Math.Min(fadeInTimer + elapsedTime, fadeInTimerMaximum);
            }
            radius = (shieldStrength > 0f) ? hullRadius : hullRadius * shieldDownRadiusRatio;

            // a remote ship's controls are not here: it is pushing if it is moving the way it faces
            Vector2 heading = new Vector2((float)Math.Sin(Rotation), -(float)Math.Cos(Rotation));
            thrustWanted = !dead && velocity.LengthSquared() > 40f * 40f && Vector2.Dot(Vector2.Normalize(velocity), heading) > 0.5f;
        }

        /// <summary>
        /// A remote ship fires: make the same shots its machine made.
        /// </summary>
        internal void FireRemote(WeaponKind kind, Vector2 direction)
        {
            if (dead || !selected)
            {
                return;
            }

            Weapon shooter;
            if (kind == WeaponKind.Mine)
            {
                shooter = mineWeapon;
            }
            else
            {
                if (weapon == null || weapon.Kind != kind)
                {
                    weapon = Weapon.Create(kind, this);
                }
                shooter = weapon;
            }
            shooter?.Shoot(direction);
        }

        /// <summary>
        /// The player left the match: the ship is gone for good.
        /// </summary>
        internal void Depart()
        {
            Left = true;
            playing = false;
            selected = false;
            ResetHop();
            dead = true;
        }

        /// <summary>
        /// Place a remote ship where the network says it is.
        /// </summary>
        internal void ApplyRemoteState(Vector2 newPosition, float newRotation, Vector2 newVelocity, byte shield, byte height)
        {
            // a remote ship coming down: its own machine made the landing, this one only draws the ring
            if (Height > 0f && height == 0)
            {
                Shockwave.Emit(world.Particles, newPosition, Shockwave.LandingRadius, new Color(color.R, color.G, color.B));
            }

            Height = height / 255f;
            position = newPosition;
            rotation = newRotation;
            velocity = newVelocity;
            shieldStrength = shield;
        }

        /// <summary>
        /// The state of this ship to send to the other machines.
        /// </summary>
        internal ShipStatePacket CaptureState(int slot, ushort sequence)
        {
            return new ShipStatePacket
            {
                Slot = (byte)slot,
                Sequence = sequence,
                Position = position,
                Rotation = rotation,
                Velocity = velocity,
                Shield = (byte)MathHelper.Clamp(shieldStrength, 0f, shieldMaximum),
                Height = HeightByte,
            };
        }

        /// <summary>
        /// Gives the ship the colour its player chose.
        /// </summary>
        internal void SetColor(Color newColor)
        {
            color = newColor;
        }

        internal void ChangeColor()
        {
            color = new Color(System.Random.Shared.Next(256), System.Random.Shared.Next(256), System.Random.Shared.Next(256));
        }
        #endregion

        #region Input Methods
        /// <summary>
        /// Vibrate the gamepad motors for the given period of time.
        /// </summary>
        /// <param name="largeMotorTime">The time to run the large motor.</param>
        /// <param name="smallMotorTime">The time to run the small motor.</param>
        public void FireGamepadMotors(float largeMotorTime, float smallMotorTime)
        {
            if (!VectorEngine.Platform.IsMobile)
            {
                // use the maximum timer value
                this.largeMotorTimer = Math.Max(this.largeMotorTimer, largeMotorTime);
                this.smallMotorTimer = Math.Max(this.smallMotorTimer, smallMotorTime);
            }
        }


        /// <summary>
        /// How far (radians, signed by <paramref name="facing"/>: 1 turns right, -1 left) the nose turns in one update towards a heading
        /// <paramref name="angleDiff"/> away: a full step, or less when that would pass the heading. A turn to the left used to take the
        /// full step whatever the angle, so the nose overshot and swung back every frame.
        /// </summary>
        internal static float TurnStep(float angleDiff, float facing, float elapsedTime) =>
            facing * Math.Min(angleDiff, elapsedTime * rotationRadiansPerSecond);

        /// <summary>
        /// Process the input for this ship, from the gamepad assigned to it.
        /// </summary>
        /// <param name="elapsedTime">The amount of elapsed time, in seconds.</param>
        /// <para
        public virtual void ProcessInput(float elapsedTime, bool overlayPresent)
        {
            // A remote ship is not flown from this machine's devices
            if (IsRemote)
            {
                return;
            }

            // If this Ship doesn't have a PlayerIndex set, it is spare
            if (!string.IsNullOrEmpty(PlayerIndex))
            {
                if (Pilot != null)
                {
                    // nothing to think about while a menu is over the game
                    Input = overlayPresent ? default(ShipInput) : Pilot.Think(elapsedTime);
                }
                else
                {
                    Input = Controls != null ? Controls.Read() : default(ShipInput);
                }

                // a menu over the game, a ship not in the match, or a dead one: nothing to steer
                thrustWanted = false;
                if (overlayPresent || !selected || !playing || dead)
                {
                    return;
                }
                thrustWanted = Input.Thrust || Input.Move.LengthSquared() > 0f;
#if DEVSHOT
                thrustWanted |= ScriptedThrust;
#endif

                // the ship is alive, so process movement and firing
                // calculate the current forward vector
                Vector2 forward = new Vector2((float)Math.Sin(Rotation),
                    -(float)Math.Cos(Rotation));
                Vector2 right = new Vector2(-forward.Y, forward.X);
                // calculate the current left stick value
                Vector2 leftStick = Input.Move;

                if (leftStick.LengthSquared() > 0f)
                {
                    Vector2 wantedForward = Vector2.Normalize(leftStick);
                    float angleDiff = (float)Math.Acos(
                        Vector2.Dot(wantedForward, forward));
                    float facing = (Vector2.Dot(wantedForward, right) > 0f) ?
                        1f : -1f;
                    if (angleDiff > 0f)
                    {
                        Rotation += TurnStep(angleDiff, facing, elapsedTime);
                    }
                    // add velocity
                    Velocity += leftStick * (elapsedTime * speed);
                    if (Velocity.Length() > velocityLengthMaximum)
                    {
                        Velocity = Vector2.Normalize(Velocity) *
                            velocityLengthMaximum;
                    }

                }
                else
                {
                    // Rotate left or right
                    Rotation += Input.Turn * elapsedTime * rotationRadiansPerSecond;

                    //create some velocity if the thrust is down
                    Vector2 shipVelocityAdd = Vector2.Zero;

                    if (Input.Thrust)
                    {
                        //find out what direction we should be thrusting, using rotation
                        shipVelocityAdd.X = (float)Math.Sin(Rotation);
                        shipVelocityAdd.Y = (float)-Math.Cos(Rotation);

                        shipVelocityAdd = shipVelocityAdd / elapsedTime * MathHelper.ToRadians(9.0f);
                    }

                    //finally, add this vector to our velocity.
                    Velocity += shipVelocityAdd;
                }

                if (Input.Hop)
                {
                    TryHop();
                }

                // a ship in the air cannot fire or lay mines
                if (Airborne)
                {
                    return;
                }

                if (MatchRules.Current.ControllersCanShootInAllDirections && Input.Aim != Vector2.Zero)
                {
                    // fire with the right stick
                    weapon.Fire(Vector2.Normalize(Input.Aim));
                }

                if (Input.FireAhead)
                {
                    // fire ahead of us
                    weapon.Fire(Vector2.Normalize(forward));
                }

                if (Input.Mine)
                {
                    // fire behind the ship
                    mineWeapon.Fire(-forward);
                }
                return;
            }
        }
        #endregion

        #region Loading
        /// <summary>For a ship that did not come with the game: the id of its file (the SHA-256 of its bytes), its maker and description.</summary>
        public string Id { get; set; }
        public string Author { get; set; }
        public string Description { get; set; }

        /// <summary>The file's bytes, kept so the ship can be sent to the other players of a network match.</summary>
        public byte[] SourceBytes { get; set; }

        public bool IsCommunity => !string.IsNullOrEmpty(Id);

        /// <summary>Where the flames are, as the file says (before the scale). Null: the file says nothing, so they go at the outline's rearmost points.</summary>
        internal Thruster[] Thrusters { get; set; }

        internal static Ship Load(XElement root)
        {
            CommunityContent.TryParseThrusters(root, out Thruster[] declared, out _);
            var result = new Ship
            {
                Thrusters = declared,
                Color = Helper.ColorParse(root.Element("Color").Value),
                Mass = int.Parse(root.Element("Mass").Value),
                Name = root.Element("Name").Value,
                PlayerIndex = root.Element("PlayerIndex").Value,
                Radius = int.Parse(root.Element("Radius").Value),
            };

            var points = root.XPathSelectElement("./Shape/Points").Value;
            var p = points.Split(' ');
            var plist = new List<Vector2>();
            for (int i = 0; i < p.Length; i += 2)
            {
                plist.Add(new Vector2
                {
                    X = float.Parse(p[i], CultureInfo.InvariantCulture.NumberFormat),
                    Y = float.Parse(p[i + 1], CultureInfo.InvariantCulture.NumberFormat),
                });
            }

            result.Shape = new VectorPolygon (plist.ToArray ());
            return result;
        }
        #endregion
    }
}
