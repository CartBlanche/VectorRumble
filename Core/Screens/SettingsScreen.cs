using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Xna.Framework;

namespace VectorRumble
{
    /// <summary>
    /// Settings: language, music and effects volume, fullscreen, the neon glow, and under "More" the blur. Each change
    /// applies at once and is saved.
    /// </summary>
    class SettingsScreen : FrameMenuScreen
    {
        readonly List<CultureInfo> languages = UserSettings.Languages;
        GraphicsDeviceManager graphics;
        AudioManager audio;
        bool more;

        public SettingsScreen()
        {
            Layout = FrameLayout.Rows;
            ShowPanel = false;
            BuildRows();
        }

        public override void LoadContent()
        {
            graphics = ScreenManager.Game.Services.GetService<GraphicsDeviceManager>();
            audio = (AudioManager)ScreenManager.Game.Services.GetService(typeof(AudioManager));
            base.LoadContent();
        }

        // the rows hold the words of the language they were built in, so a change of language builds them again
        void BuildRows()
        {
            int selected = SelectedIndex;
            Heading = Strings.Settings;
            Rows.Clear();

            var language = new FrameRow(Strings.Label_Language, FrameRowKind.Choice) { Value = () => UserSettings.LanguageName(CurrentLanguage) };
            language.Adjusted += StepLanguage;
            Rows.Add(language);

            Rows.Add(Volume(Strings.Label_Music, () => UserSettings.Current.MusicPercent, p => UserSettings.SetMusic(audio, p)));
            Rows.Add(Volume(Strings.Label_Effects, () => UserSettings.Current.EffectsPercent, p => UserSettings.SetEffects(audio, p)));

            var directional = new FrameRow(Strings.Label_DirectionalSound, FrameRowKind.Toggle) { Value = () => OnOff(UserSettings.Current.DirectionalSound) };
            directional.Adjusted += d =>
            {
                UserSettings.Current.DirectionalSound = !UserSettings.Current.DirectionalSound;
                UserSettings.Save();
            };
            Rows.Add(directional);

#if !USE_DEFAULT_DEVICE_SETTINGS
            if (!VectorEngine.Platform.IsMobile)
            {
                var fullScreen = new FrameRow(Strings.Label_Fullscreen, FrameRowKind.Toggle) { Value = () => OnOff(graphics?.IsFullScreen ?? false) };
                fullScreen.Adjusted += d =>
                {
                    graphics?.ToggleFullScreen();
                    UserSettings.Current.FullScreen = graphics?.IsFullScreen ?? false;
                    UserSettings.Save();
                };
                Rows.Add(fullScreen);
            }
#endif

            var difficulty = new FrameRow(Strings.Label_AIDifficulty, FrameRowKind.Choice) { Value = () => DifficultyName(UserSettings.Current.AIDifficulty) };
            difficulty.Adjusted += d =>
            {
                int count = Enum.GetValues(typeof(AIDifficulty)).Length;
                UserSettings.Current.AIDifficulty = (AIDifficulty)(((int)UserSettings.Current.AIDifficulty + d + count) % count);
                UserSettings.Save();
            };
            Rows.Add(difficulty);

            var neon = new FrameRow(Strings.Label_NeonGlow, FrameRowKind.Toggle) { Value = () => OnOff(WorldRules.NeonEffect) };
            neon.Adjusted += d =>
            {
                WorldRules.NeonEffect = !WorldRules.NeonEffect;
                UserSettings.Current.NeonEffect = WorldRules.NeonEffect;
                UserSettings.Save();
            };
            Rows.Add(neon);

            var sky = new FrameRow(Strings.Label_Sky, FrameRowKind.Action) { Chevron = true };
            sky.Selected += () => ScreenManager.AddScreen(new SkyScreen());
            Rows.Add(sky);

            var moreRow = new FrameRow(Strings.Label_More, FrameRowKind.Expander) { Expanded = () => more };
            moreRow.Selected += () => more = !more;
            Rows.Add(moreRow);

            var fireworks = new FrameRow(Strings.Label_MenuFireworks, FrameRowKind.Toggle)
            {
                Value = () => OnOff(UserSettings.Current.MenuFireworks),
                Hidden = () => !more,
            };
            fireworks.Adjusted += d =>
            {
                UserSettings.Current.MenuFireworks = !UserSettings.Current.MenuFireworks;
                UserSettings.Save();
            };
            Rows.Add(fireworks);

            var blur = new FrameRow(Strings.Label_BlurIntensity, FrameRowKind.Choice)
            {
                Value = () => WorldRules.BlurIntensity.ToString(CultureInfo.CurrentCulture),
                Hidden = () => !more,
            };
            blur.Adjusted += d =>
            {
                WorldRules.BlurIntensity = ((WorldRules.BlurIntensity - 1 + d + 10) % 10) + 1;
                UserSettings.Current.BlurIntensity = WorldRules.BlurIntensity;
                UserSettings.Save();
            };
            Rows.Add(blur);

            var motion = new FrameRow(Strings.Label_MotionBlur, FrameRowKind.Toggle)
            {
                Value = () => OnOff(WorldRules.MotionBlur),
                Hidden = () => !more,
            };
            motion.Adjusted += d =>
            {
                WorldRules.MotionBlur = !WorldRules.MotionBlur;
                UserSettings.Current.MotionBlur = WorldRules.MotionBlur;
                UserSettings.Save();
            };
            Rows.Add(motion);

            var pauseIdle = new FrameRow(Strings.Label_PauseIdleMenus, FrameRowKind.Toggle)
            {
                Value = () => OnOff(UserSettings.Current.PauseIdleMenus),
                Hidden = () => !more,
            };
            pauseIdle.Adjusted += d =>
            {
                UserSettings.Current.PauseIdleMenus = !UserSettings.Current.PauseIdleMenus;
                UserSettings.Save();
            };
            Rows.Add(pauseIdle);

            SelectedIndex = selected;
        }

        protected override void RebuildForLanguage() => BuildRows();

        static string DifficultyName(AIDifficulty level)
        {
            switch (level)
            {
                case AIDifficulty.Easy: return Strings.AI_Easy;
                case AIDifficulty.Hard: return Strings.AI_Hard;
                default: return Strings.AI_Medium;
            }
        }

        static string OnOff(bool on) => on ? Strings.Value_On : Strings.Value_Off;

        static FrameRow Volume(string label, Func<int> get, Action<int> set)
        {
            var row = new FrameRow(label, FrameRowKind.Slider)
            {
                Value = () => get() + "%",
                Fraction = () => get() / 100f,
            };
            // one segment of the bar at a time; a value between two (25 or 75 saved by an older build) goes to the next one
            row.Adjusted += d =>
            {
                const int step = 100 / FrameCanvas.Segments;
                int next = d > 0 ? get() / step + 1 : (get() + step - 1) / step - 1;
                set(Math.Max(0, Math.Min(100, next * step)));
            };
            row.Filled += segments => set(segments * 100 / FrameCanvas.Segments);
            return row;
        }

        CultureInfo CurrentLanguage
        {
            get
            {
                string code = CultureInfo.CurrentUICulture.Name;
                int i = languages.FindIndex(c => c.Name == code);
                return languages[Math.Max(0, i)];
            }
        }

        void StepLanguage(int direction)
        {
            int current = Math.Max(0, languages.FindIndex(c => c.Name == CurrentLanguage.Name));
            int index = ((current + direction) % languages.Count + languages.Count) % languages.Count;
            UserSettings.SetLanguage(languages[index]);

            // the screens behind this one (the main menu) read their words again, and the fonts change with the language
            ScreenManager.RefreshScreensAfterLanguageChange();
        }
    }
}
