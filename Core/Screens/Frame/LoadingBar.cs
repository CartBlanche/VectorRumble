using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using VectorEngine.Rendering;
using VectorEngine.Screens;

namespace VectorRumble;

/// <summary>
/// The loading screen's bar. The engine's <c>LoadingScreen</c> cannot know this game's frame look, so the game hands the engine this
/// drawer (<c>MenuStyle.LoadingDraw</c>); it draws the same ten-segment bar as the Settings sliders, through the same
/// <see cref="FrameCanvas.SegmentBar"/>, under the word "Loading...".
/// </summary>
static class LoadingBar
{
    static FrameCanvas canvas;
    static LineBatch lines;
    static GraphicsDevice device;

    /// <summary>Draws the heading and the bar. <paramref name="progress"/> and <paramref name="fade"/> are 0 to 1.</summary>
    public static void Draw(ScreenManager screens, float progress, float fade)
    {
        if (canvas == null || device != screens.GraphicsDevice)
        {
            device = screens.GraphicsDevice;
            lines = new LineBatch(device);
            lines.SetProjection(Matrix.CreateOrthographicOffCenter(0f, Display.Viewport.Width, Display.Viewport.Height, 0f, 0f, 1f));
            canvas = new FrameCanvas(lines, screens.SpriteBatch, FrameScreen.Theme);
        }
        canvas.Large = screens.Font;
        canvas.Display = screens.Font;
        canvas.Medium = screens.Font;
        canvas.Small = screens.Font;
        canvas.Alpha = fade;
        canvas.Glow = 1f;

        const float width = 460f;
        float x = (Display.Viewport.Width - width) / 2f, y = Display.Viewport.Height / 2f + 10f;

        canvas.BeginShapes();
        canvas.SegmentBar(x, y, width, progress, FrameScreen.Theme.Hot);
        canvas.EndShapes();

        canvas.BeginText();
        canvas.Text(screens.Font, Strings.Loading, new Vector2(Display.Viewport.Width / 2f, y - 56f), FrameScreen.Theme.Text, 30f, FrameAlign.Centre);
        canvas.EndText();
    }
}
