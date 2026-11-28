using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace VectorRumble;

/// <summary>How a <see cref="FrameScreen"/> lays out its lines.</summary>
public enum FrameLayout
{
    /// <summary>Big entries on the left; the selected one is explained in a picture panel on the right.</summary>
    List,
    /// <summary>Rows with values (settings, wizard steps) on the left; an optional panel on the right.</summary>
    Rows,
    /// <summary>A box over the screen with a heading, a message and the rows as buttons side by side (a question or a notice).</summary>
    Modal,
}

/// <summary>
/// A menu in the "Arena Frame" look: a chamfered frame with corner studs, big left-aligned entries, a ship that
/// points at the one you are on and a laser line under it, and a panel on the right. A step of a wizard has a
/// "Next" link bottom right. It works with a keyboard, a mouse, a touch screen or a gamepad.
/// </summary>
public abstract class FrameScreen : VectorEngine.Screens.GameScreen, ILanguageAware
{
    /// <summary>Where the content column starts.</summary>
    protected const float Left = 86f;

    readonly List<FrameRow> rows = new();
    readonly List<Rectangle> rects = new();
    FrameCanvas canvas;
    LineBatch lineBatch;
    AudioManager audio;
    int selected;
    // the slider being dragged, and the segment the pointer was last on
    FrameRow dragged;
    int draggedTo;
    Vector2 lastPointer = new(-1, -1);
    Rectangle backRect, nextRect;
    bool hoverBack, hoverNext;
    float time;

    /// <summary>The lines of the screen.</summary>
    protected IList<FrameRow> Rows => rows;

    /// <summary>The heading. Empty on the main menu, which shows the game's big title instead.</summary>
    protected string Heading { get; set; } = "";

    /// <summary>A name shown after the heading, " - NAME", in blue (the Multiplayer screen shows who the player is).</summary>
    protected string HeadingName { get; set; } = "";

    /// <summary>How the lines are laid out.</summary>
    protected FrameLayout Layout { get; set; } = FrameLayout.List;

    /// <summary>For the modal layout: the words under the heading.</summary>
    protected string ModalMessage { get; set; } = "";

    /// <summary>For the modal layout: a heading shown on the screen behind the box (the frame, the logo and this heading, as a menu screen has them), or empty for none.</summary>
    protected string Backdrop { get; set; } = "";

    /// <summary>For the modal layout: the width of the box.</summary>
    protected virtual float ModalWidth => 640f;

    /// <summary>For the modal layout: how tall the area between the heading and the buttons is. The default fits <see cref="ModalMessage"/>.</summary>
    protected virtual float ModalBodyHeight(string[] messageLines) => messageLines.Length * 32f;

    /// <summary>For the modal layout: draws shapes in the area between the heading and the buttons (a left, top, width).</summary>
    protected virtual void DrawModalBody(FrameCanvas c, float x, float y, float width) { }

    /// <summary>For the modal layout: draws text in the same area.</summary>
    protected virtual void DrawModalBodyText(FrameCanvas c, float x, float y, float width) { }

    /// <summary>The wizard's Next link, or null.</summary>
    protected FrameNext Next { get; set; }

    /// <summary>Whether the Back link shows (and cancel goes back).</summary>
    protected bool ShowBack { get; set; } = true;

    /// <summary>Whether the panel on the right is drawn (rows layout: only if <see cref="DrawPanel"/> draws something).</summary>
    protected bool ShowPanel { get; set; } = true;

    /// <summary>How wide the column of rows is: narrower when a panel sits beside it.</summary>
    protected virtual float RowsWidth => ShowPanel ? 600f : 840f;

    /// <summary>The line the player is on, among the visible lines.</summary>
    protected int SelectedIndex
    {
        get => selected;
        set => selected = Math.Max(0, Math.Min(value, Math.Max(0, Visible().Count - 1)));
    }

    /// <summary>The seconds since the screen opened, for animation.</summary>
    protected float Time => time;

    /// <summary>Creates the screen.</summary>
    protected FrameScreen()
    {
        TransitionOnTime = TimeSpan.FromSeconds(0.45);
        TransitionOffTime = TimeSpan.FromSeconds(0.3);
    }

    /// <summary>The colours and words every frame screen shares.</summary>
    public static FrameStyle Theme { get; } = new FrameStyle();

    FrameStyle Style => Theme;

    /// <summary>The visible lines.</summary>
    protected List<FrameRow> Visible() => rows.Where(r => !r.IsHidden).ToList();

    /// <inheritdoc />
    public override void LoadContent()
    {
        audio = (AudioManager)ScreenManager.Game.Services.GetService(typeof(AudioManager));
        lineBatch = new LineBatch(ScreenManager.GraphicsDevice);
        lineBatch.SetProjection(Matrix.CreateOrthographicOffCenter(0f, Display.Viewport.Width, Display.Viewport.Height, 0f, 0f, 1f));
        canvas = new FrameCanvas(lineBatch, ScreenManager.SpriteBatch, Style);
        LoadFonts();
        base.LoadContent();
    }

    // the fonts depend on the language: Chinese and Japanese need their own
    void LoadFonts()
    {
        canvas.Large = ScreenManager.Font;
        canvas.Display = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "zh" or "ja" or "ko"
            ? ScreenManager.Game.Content.LoadLocalized<SpriteFont>("Fonts/retroLarge")
            : ScreenManager.Game.Content.Load<SpriteFont>("Fonts/displayLarge");
        canvas.Medium = ScreenManager.Game.Content.LoadLocalized<SpriteFont>("Fonts/retroMedium");
        canvas.Small = ScreenManager.Game.Content.LoadLocalized<SpriteFont>("Fonts/retroSmall");

        // a character a font does not have is drawn as a question mark, never an exception
        foreach (SpriteFont font in new[] { canvas.Large, canvas.Display, canvas.Medium, canvas.Small })
        {
            if (font.Characters.Contains('?'))
            {
                font.DefaultCharacter = '?';
            }
        }
    }

    /// <summary>Called after the player changes the language: the fonts are loaded again, then <see cref="RebuildForLanguage"/> runs.</summary>
    public void OnLanguageChanged()
    {
        if (canvas == null) return;
        LoadFonts();
        RebuildForLanguage();
    }

    /// <summary>A screen whose rows hold words from its constructor builds them again here, in the new language.</summary>
    protected virtual void RebuildForLanguage() { }

    /// <summary>The screen's picture panel, to the right of the lines. The default draws the selected entry's icon and description.</summary>
    protected virtual void DrawPanel(FrameCanvas c, Rectangle area, FrameRow selectedRow)
    {
        if (selectedRow == null) return;
        if (selectedRow.PanelArt != null) { selectedRow.PanelArt(c, area, time); return; }
        c.Icon(selectedRow.Icon, new Vector2(area.Center.X, area.Y + 160), 92f, Style.Hot, time);
    }

    /// <summary>Text for the panel: the selected entry's description, drawn centred near the bottom.</summary>
    protected virtual void DrawPanelText(FrameCanvas c, Rectangle area, FrameRow selectedRow)
    {
        if (selectedRow?.Description == null) return;
        string[] lines = Wrap(selectedRow.Description, area.Width - 64f, c.Large, 25f);
        for (int i = 0; i < lines.Length; i++)
            c.Text(c.Large, lines[i], new Vector2(area.Center.X, area.Bottom - 80 - (lines.Length - 1) * 30 + i * 30), Style.Text, 25f, FrameAlign.Centre);
    }

    /// <summary>Extra shapes a screen draws itself (the About screen's mark). Called inside the shapes pass.</summary>
    protected virtual void DrawBody(FrameCanvas c) { }

    /// <summary>Extra text a screen draws itself. Called inside the text pass.</summary>
    protected virtual void DrawBodyText(FrameCanvas c) { }

    /// <summary>Draws the game's title: big on a screen without a heading, small above a heading.</summary>
    protected virtual void DrawTitle(bool large) { }

    static string[] Wrap(string s, float width, SpriteFont font, float height)
    {
        var lines = new List<string>(); string cur = "";
        foreach (string w in s.Split(' '))
        {
            string t = cur.Length == 0 ? w : cur + " " + w;
            if (cur.Length > 0 && FrameCanvas.Measure(font, t, height) > width) { lines.Add(cur); cur = w; } else cur = t;
        }
        if (cur.Length > 0) lines.Add(cur);
        return lines.ToArray();
    }

    /// <summary>Where the panel is: the right-hand side.</summary>
    protected virtual Rectangle PanelArea => new(720, 196, 470, 400);

    /// <summary>The player cancelled (Esc, B, the Back link).</summary>
    protected virtual void OnCancel() => ExitScreen();

    /// <summary>False for a screen that must keep going while the player waits, so that the menus do not freeze over it (the network lobby).</summary>
    internal virtual bool AllowsIdlePause => true;

    #region Input

    /// <inheritdoc />
    public override void HandleInput(GameTime gameTime, InputState input)
    {
        var vis = Visible();
        if (vis.Count > 0) selected = Math.Max(0, Math.Min(selected, vis.Count - 1));

        Vector2 pointer = input.PointerPosition;
        // a pointer resting where it was when the screen opened does not choose an entry: only moving it does
        bool moved = lastPointer.X >= 0 && pointer != lastPointer;
        lastPointer = pointer;
        Point p = new((int)pointer.X, (int)pointer.Y);
        hoverBack = ShowBack && backRect.Contains(p);
        hoverNext = Next != null && nextRect.Contains(p);

        if (!input.PointerDown || (dragged != null && !vis.Contains(dragged))) dragged = null;

        // a drag stays with its slider, wherever the pointer wanders
        if (dragged != null && !input.PointerPressed)
        {
            int to = FrameCanvas.SegmentAt(pointer.X, BarX, BarWidth);
            if (to != draggedTo)
            {
                draggedTo = to;
                dragged.Fill(to);
            }
        }

        if (moved && dragged == null && !hoverBack && !hoverNext)
        {
            for (int i = 0; i < rects.Count && i < vis.Count; i++)
                if (rects[i].Contains(p)) { if (selected != i) { selected = i; Cue(false); } break; }
        }

        if (input.PointerPressed)
        {
            Point press = new((int)input.PointerPressPosition.X, (int)input.PointerPressPosition.Y);
            if (ShowBack && backRect.Contains(press)) { OnCancel(); return; }
            if (Next != null && nextRect.Contains(press)) { Cue(true); Next.Action?.Invoke(); return; }
            for (int i = 0; i < rects.Count && i < vis.Count; i++)
            {
                if (!rects[i].Contains(press)) continue;
                selected = i;
                FrameRow r = vis[i];
                if (r.Kind == FrameRowKind.Slider) PressSlider(r, press.X);
                else if (r.Steps) r.Adjust(press.X < rects[i].Right - 170 ? -1 : 1);
                else Activate(r);
                return;
            }
        }

        if (vis.Count > 0)
        {
            if (input.MenuUp) { selected = (selected - 1 + vis.Count) % vis.Count; Cue(false); }
            if (input.MenuDown) { selected = (selected + 1) % vis.Count; Cue(false); }
            if (Layout == FrameLayout.Modal)
            {
                // the buttons sit side by side
                if (input.SelectPrevious) { selected = (selected - 1 + vis.Count) % vis.Count; Cue(false); }
                else if (input.SelectNext) { selected = (selected + 1) % vis.Count; Cue(false); }
            }
            else if (input.SelectPrevious) vis[selected].Adjust(-1);
            else if (input.SelectNext) vis[selected].Adjust(1);
        }

        if (input.MenuSelect)
        {
            FrameRow r = vis.Count > 0 ? vis[selected] : null;
            if (Next != null && (r == null || r.Kind != FrameRowKind.Expander && r.Kind != FrameRowKind.Action && r.Kind != FrameRowKind.Entry)) { Cue(true); Next.Action?.Invoke(); }
            else if (r != null) Activate(r);
        }
        else if (input.MenuCancel && ShowBack) OnCancel();
        else if (input.MenuCancel) OnCancel();
    }

    // where a slider row's parts are: the "<" and ">" sit at the ends of the value column, the bar between them
    float ValueRight => Left + RowsWidth - 18;
    float BarX => ValueRight - 340 + 24;
    const float BarWidth = 340 - 48;

    // "<" and ">" step by one segment, the bar fills to where it is pointed at and can be dragged, the rest of the row only selects
    void PressSlider(FrameRow r, float x)
    {
        if (x < BarX - 40 || x > BarX + BarWidth + 40) return;
        if (x < BarX) r.Adjust(-1);
        else if (x > BarX + BarWidth) r.Adjust(1);
        else
        {
            dragged = r;
            draggedTo = FrameCanvas.SegmentAt(x, BarX, BarWidth);
            // pressing the only lit segment empties the bar
            bool empty = draggedTo == 1 && FrameCanvas.LitSegments(r.Fraction?.Invoke() ?? 0f) == 1;
            r.Fill(empty ? 0 : draggedTo);
        }
    }

    void Activate(FrameRow r)
    {
        if (r.Kind == FrameRowKind.Choice || r.Kind == FrameRowKind.Toggle || r.Kind == FrameRowKind.Slider) { r.Adjust(1); return; }
        Cue(true);
        r.Select();
    }

    void Cue(bool select) => audio?.PlayCue(select ? ScreenManager.MenuStyle.SelectCue : ScreenManager.MenuStyle.MoveCue);

    #endregion

    /// <inheritdoc />
    public override void Update(GameTime gameTime, bool otherScreenHasFocus, bool coveredByOtherScreen)
    {
        base.Update(gameTime, otherScreenHasFocus, coveredByOtherScreen);

        // the menus' animation holds still while they are frozen for want of input (see MenuIdle)
        if (!MenuIdle.Frozen)
        {
            time += (float)gameTime.ElapsedGameTime.TotalSeconds;
        }
    }

    #region Draw

    /// <inheritdoc />
    public override void Draw(GameTime gameTime)
    {
        if (canvas == null) return;

        // a popup darkens what is under it
        if (IsPopup) ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2f / 3f);
        if (Layout == FrameLayout.Modal) { DrawModal(); return; }

        var vis = Visible();
        if (vis.Count > 0) selected = Math.Max(0, Math.Min(selected, vis.Count - 1));
        FrameRow sel = vis.Count > 0 ? vis[selected] : null;
        canvas.Alpha = TransitionAlpha;
        canvas.Glow = 1f;
        Color hot = Style.Hot;

        DrawTitle(string.IsNullOrEmpty(Heading));

        // shapes: the glow is drawn into the lines themselves (the bloom pass would overwrite what is behind this screen)
        canvas.BeginShapes();
        DrawChrome();
        rects.Clear();
        if (Layout == FrameLayout.List) DrawListShapes(vis, selected, hot); else DrawRowShapes(vis, selected, hot);
        Rectangle area = PanelArea;
        if (ShowPanel)
        {
            var frame = FrameCanvas.Chamfer(area.X, area.Y, area.Width, area.Height, 28);
            canvas.Fill(frame, new Color(8, 8, 26), 0.5f);
            canvas.Poly(frame, true, Style.Panel, 1.8f, .7f);
            DrawPanel(canvas, area, sel);
        }
        DrawBody(canvas);
        DrawFooterShapes();
        canvas.EndShapes();

        // text on top
        canvas.BeginText();
        DrawHeading();
        if (Layout == FrameLayout.List) DrawListText(vis, selected, hot); else DrawRowText(vis, selected, hot);
        if (ShowPanel) DrawPanelText(canvas, area, sel);
        DrawBodyText(canvas);
        DrawFooterText();
        canvas.EndText();
    }

    #region modal

    void DrawModal()
    {
        var vis = Visible();
        if (vis.Count > 0) selected = Math.Max(0, Math.Min(selected, vis.Count - 1));
        canvas.Alpha = TransitionAlpha;
        canvas.Glow = 1f;

        float bw = ModalWidth;
        const float buttonW = 250f, buttonH = 56f;
        string[] message = string.IsNullOrEmpty(ModalMessage) ? new string[0] : Wrap(ModalMessage, bw - 80f, canvas.Large, 24f);
        float body = ModalBodyHeight(message);
        float bh = 100f + body + (body > 0 ? 24f : 0f) + buttonH + 36f;
        float bx = (Display.BaseWidth - bw) / 2f, by = (Display.BaseHeight - bh) / 2f - 10f;

        rects.Clear();

        // behind the box: the frame, the logo and a heading, as a menu screen has them
        bool backdrop = !string.IsNullOrEmpty(Backdrop);
        if (backdrop)
        {
            DrawTitle(false);
            canvas.BeginShapes();
            DrawChrome();
            canvas.EndShapes();
            canvas.BeginText();
            canvas.Text(canvas.Display, Backdrop.ToUpperInvariant(), new Vector2(88, 128), Style.Text, 50f);
            canvas.EndText();
        }

        canvas.BeginShapes();
        var box = FrameCanvas.Chamfer(bx, by, bw, bh, 30);
        canvas.Fill(box, new Color(10, 10, 30), 0.96f);
        canvas.Poly(box, true, Style.Hot, 2.2f, .9f);
        DrawModalBody(canvas, bx + 40f, by + 88f, bw - 80f);
        float buttonsY = by + bh - buttonH - 36f, total = vis.Count * buttonW + (vis.Count - 1) * 24f;
        for (int i = 0; i < vis.Count; i++)
        {
            float x = (Display.BaseWidth - total) / 2f + i * (buttonW + 24f);
            rects.Add(new Rectangle((int)x, (int)buttonsY, (int)buttonW, (int)buttonH));
            var shape = FrameCanvas.Chamfer(x, buttonsY, buttonW, buttonH, 14);
            bool on = i == selected;
            if (on) canvas.Fill(shape, Style.Hot, .16f);
            canvas.Poly(shape, true, on ? Style.Hot : new Color(71, 86, 214), on ? 2.2f : 1.6f, on ? 1f : .35f);
        }
        backRect = Rectangle.Empty;
        nextRect = Rectangle.Empty;
        if (!Platform.IsMobile) DrawHintShapes();
        canvas.EndShapes();

        canvas.BeginText();
        float heading = 34f, hw = FrameCanvas.Measure(canvas.Display, Heading.ToUpperInvariant(), heading);
        if (hw > bw - 80f) heading = Math.Max(16f, heading * (bw - 80f) / hw);
        canvas.Text(canvas.Display, Heading.ToUpperInvariant(), new Vector2(Display.BaseWidth / 2f, by + 40f), Style.Text, heading, FrameAlign.Centre);
        for (int i = 0; i < message.Length; i++)
            canvas.Text(canvas.Large, message[i], new Vector2(Display.BaseWidth / 2f, by + 88f + i * 32f), Style.Dim, 24f, FrameAlign.Centre);
        DrawModalBodyText(canvas, bx + 40f, by + 88f, bw - 80f);
        for (int i = 0; i < vis.Count; i++)
        {
            bool on = i == selected && IsActive;
            string label = vis[i].Label.ToUpperInvariant();
            float lh = 20f, lw = FrameCanvas.Measure(canvas.Display, label, lh);
            if (lw > buttonW - 24f) lh = Math.Max(12f, lh * (buttonW - 24f) / lw);
            canvas.Text(canvas.Display, label, new Vector2(rects[i].Center.X, buttonsY + buttonH / 2f - lh / 2f), on ? Style.Hot : Style.Text, lh, FrameAlign.Centre);
        }
        if (!Platform.IsMobile) DrawHintText();
        canvas.EndText();
    }

    #endregion

    void DrawChrome()
    {
        const float c = 46f;
        var frame = FrameCanvas.Chamfer(26, 26, Display.BaseWidth - 52, Display.BaseHeight - 52, c);
        canvas.Poly(frame, true, Style.Frame, 2.2f, .9f);
    }

    void DrawHeading()
    {
        if (string.IsNullOrEmpty(Heading)) return;
        string text = Heading.ToUpperInvariant() + (string.IsNullOrEmpty(HeadingName) ? "" : " - ");
        canvas.Text(canvas.Display, text, new Vector2(88, 128), Style.Text, 50f);
        if (!string.IsNullOrEmpty(HeadingName))
        {
            canvas.Text(canvas.Display, HeadingName.ToUpperInvariant(), new Vector2(88 + FrameCanvas.Measure(canvas.Display, text, 50f), 128),
                new Color(90, 170, 255), 50f);
        }
    }

    // rows slide in one after another; the delay stops growing after the fifth row, so a long list is settled when the transition is over
    float Slide(int i) => (1f - MathHelper.Clamp(((1f - TransitionPosition) - Math.Min(i, 5) * 0.05f) / 0.5f, 0f, 1f)) * 70f;

    #region list layout

    float ListStep(int count)
    {
        float basic = string.IsNullOrEmpty(Heading) ? 82f : 96f;
        return count > 1 ? Math.Min(basic, (590f - ListTop) / (count - 1)) : basic;
    }
    float ListTop => string.IsNullOrEmpty(Heading) ? 262f : 272f;

    void DrawListShapes(List<FrameRow> vis, int sel, Color hot)
    {
        for (int i = 0; i < vis.Count; i++)
        {
            float y = ListTop + i * ListStep(vis.Count), dx = Slide(i);
            rects.Add(new Rectangle(70, (int)(y - 44), 600, 76));
            if (i != sel) continue;
            string lab = vis[i].Label.ToUpperInvariant();
            float lw = Math.Max(FrameCanvas.Measure(canvas.Display, lab, 42f), 260f);
            canvas.Neon(new Vector2(128 + dx, y + 20), new Vector2(128 + lw + dx, y + 20), hot, 2.4f);
            float k = (time * 1.2f) % 1f;
            canvas.Neon(new Vector2(128 + k * lw + dx, y + 20), new Vector2(128 + k * lw + 24 + dx, y + 20), Style.Spark, 3f, .8f);
        }
    }

    void DrawListText(List<FrameRow> vis, int sel, Color hot)
    {
        for (int i = 0; i < vis.Count; i++)
        {
            float y = ListTop + i * ListStep(vis.Count), dx = Slide(i);
            bool on = i == sel && IsActive;
            canvas.Text(canvas.Display, vis[i].Label.ToUpperInvariant(), new Vector2(128 + dx, y - 34), on ? hot : Style.Text, 42f);
            if (vis[i].Meta != null)
                canvas.Text(canvas.Medium, vis[i].Meta, new Vector2(640 + dx, y - 22), on ? Style.Text : Style.Dim, 22f, FrameAlign.Right);
        }
    }

    #endregion

    #region rows layout

    int RowCount(List<FrameRow> vis) => vis.Count;

    float RowStep(List<FrameRow> vis, float basic)
    {
        float bottom = 604f, y0 = Style.ContentTop;
        return vis.Count > 1 ? Math.Min(basic, (bottom - y0) / (vis.Count - 1)) : basic;
    }

    void DrawRowShapes(List<FrameRow> vis, int sel, Color hot)
    {
        float step = RowStep(vis, ShowPanel ? 70f : 74f), x = Left, w = RowsWidth;
        for (int i = 0; i < vis.Count; i++)
        {
            float y = Style.ContentTop + i * step, dx = Slide(i);
            var rect = new Rectangle((int)x, (int)(y - step / 2 + 4), (int)w, (int)(step - 8));
            rects.Add(rect);
            FrameRow r = vis[i];
            if (i == sel)
            {
                canvas.Fill(new[] { new Vector2(rect.X + dx, rect.Y), new Vector2(rect.Right + dx, rect.Y), new Vector2(rect.Right + dx, rect.Bottom), new Vector2(rect.X + dx, rect.Bottom) }, hot, .08f);
            }
            else canvas.Line(new Vector2(rect.X + 6 + dx, rect.Bottom), new Vector2(rect.Right - 6 + dx, rect.Bottom), Style.Panel, 1f, .16f);

            float vx2 = x + w - 18 + dx, vx1 = vx2 - 340, cy = y;
            bool on = i == sel;
            Color arrowCol = on ? hot : new Color(58, 58, 102);
            bool locked = r.IsLocked;
            switch (r.Kind)
            {
                case FrameRowKind.Slider:
                    canvas.SegmentBar(BarX + dx, cy - 7, BarWidth, r.Fraction?.Invoke() ?? 0f, on ? hot : Style.Panel);
                    Arrows(vx1, vx2, cy, arrowCol, on);
                    break;
                case FrameRowKind.Action:
                    if (r.Chevron) canvas.Poly(new[] { new Vector2(vx2 - 10, cy - 11), new Vector2(vx2, cy), new Vector2(vx2 - 10, cy + 11) }, false, r.External ? Style.Link : on ? hot : Style.Dim, 2f, r.External || on ? .8f : 0f);
                    break;
                case FrameRowKind.Expander:
                    bool open = r.Expanded?.Invoke() ?? false;
                    canvas.Poly(open ? new[] { new Vector2(vx2 - 22, cy - 5), new Vector2(vx2 - 11, cy + 6), new Vector2(vx2, cy - 5) }
                                     : new[] { new Vector2(vx2 - 18, cy - 11), new Vector2(vx2 - 7, cy), new Vector2(vx2 - 18, cy + 11) }, false, on ? hot : Style.Dim, 2f, on ? .8f : 0f);
                    break;
                default:
                    if (!locked) Arrows(vx1, vx2, cy, arrowCol, on);
                    if (r.Adornment != null)
                    {
                        float tw = FrameCanvas.Measure(canvas.Medium, r.Value?.Invoke() ?? "", 24f);
                        r.Adornment(canvas, new Vector2((vx1 + vx2) / 2 - tw / 2 - 30, cy));
                    }
                    break;
            }
        }
    }

    void Arrows(float x1, float x2, float y, Color col, bool on)
    {
        canvas.Poly(new[] { new Vector2(x1 + 8, y - 11), new Vector2(x1, y), new Vector2(x1 + 8, y + 11) }, false, col, 2f, on ? .8f : 0f);
        canvas.Poly(new[] { new Vector2(x2 - 8, y - 11), new Vector2(x2, y), new Vector2(x2 - 8, y + 11) }, false, col, 2f, on ? .8f : 0f);
    }

    void DrawRowText(List<FrameRow> vis, int sel, Color hot)
    {
        float step = RowStep(vis, ShowPanel ? 70f : 74f), x = Left, w = RowsWidth;
        for (int i = 0; i < vis.Count; i++)
        {
            float y = Style.ContentTop + i * step, dx = Slide(i);
            FrameRow r = vis[i];
            bool on = i == sel && IsActive;
            // a long label shrinks to fit, rather than running into the value or the panel
            string label = r.Label.ToUpperInvariant();
            float room = w - 44 - (r.Kind is FrameRowKind.Action or FrameRowKind.Expander ? 40f : 360f), lh = 27f;
            float lw = FrameCanvas.Measure(canvas.Display, label, lh);
            if (lw > room) lh = Math.Max(14f, lh * room / lw);
            canvas.Text(canvas.Display, label, new Vector2(x + 22 + dx, y - lh / 2f), on ? hot : Style.Text, lh);
            float vx2 = x + w - 18 + dx, vx1 = vx2 - 340, mid = (vx1 + vx2) / 2;
            string value = r.Value?.Invoke() ?? "";
            switch (r.Kind)
            {
                case FrameRowKind.Slider:
                    canvas.Text(canvas.Medium, value, new Vector2(vx1 - 14, y - 10), Style.Dim, 18f, FrameAlign.Right);
                    break;
                case FrameRowKind.Action: case FrameRowKind.Expander: break;
                default:
                    if (r.IsLocked)
                    {
                        canvas.Text(canvas.Small, (r.LockedNote ?? "").ToUpperInvariant(), new Vector2(vx1 + 4, y - 8), on ? hot : Style.Dim, 13f);
                        canvas.Text(canvas.Medium, value, new Vector2(vx2 - 8, y - 14), Style.Dim, 24f, FrameAlign.Right);
                    }
                    else canvas.Text(canvas.Medium, value, new Vector2(mid, y - 14), on ? Style.Text : Style.Dim, 24f, FrameAlign.Centre);
                    break;
            }
        }
    }

    #endregion

    #region footer

    void DrawFooterShapes()
    {
        float y = 664f;
        if (ShowBack)
        {
            Color c = hoverBack ? Style.Hot : Style.Text;
            canvas.Poly(new[] { new Vector2(88, y - 14), new Vector2(74, y), new Vector2(88, y + 14) }, false, c, 2f, .8f);
            backRect = new Rectangle(64, (int)y - 22, 130, 44);
        }
        else backRect = Rectangle.Empty;

        if (Next != null)
        {
            Color c = hoverNext ? Style.Hot : Style.Text;
            float right = Display.BaseWidth - 70f, lw = NextWidth();
            canvas.Poly(new[] { new Vector2(right - 18, y - 14), new Vector2(right - 4, y), new Vector2(right - 18, y + 14) }, false, c, 2f, .8f);
            nextRect = new Rectangle((int)(right - 34 - lw - 12), (int)y - 22, (int)(lw + 34 + 18), 44);
            if (Next.Step > 0)
            {
                float mx = right - 34 - lw - 44;
                for (int i = 0; i < Next.Steps; i++)
                {
                    float dx = mx - (Next.Steps - 1 - i) * 22; bool now = i + 1 == Next.Step;
                    canvas.Poly(new[] { new Vector2(dx, y - 7), new Vector2(dx + 7, y), new Vector2(dx, y + 7), new Vector2(dx - 7, y) }, true, now ? Style.Hot : Style.Dim, 2f, now ? .8f : 0f);
                }
            }
        }
        else nextRect = Rectangle.Empty;

        if (!Platform.IsMobile) DrawHintShapes();
    }

    string NextLabel() => (Next?.Label?.Invoke() ?? Style.NextText()).ToUpperInvariant();
    float NextWidth() => FrameCanvas.Measure(canvas.Display, NextLabel(), 20f);

    void DrawFooterText()
    {
        float y = 664f;
        if (ShowBack) canvas.Text(canvas.Display, Style.BackText().ToUpperInvariant(), new Vector2(104, y - 10), hoverBack ? Style.Hot : Style.Text, 20f);
        if (Next != null)
            canvas.Text(canvas.Display, NextLabel(), new Vector2(Display.BaseWidth - 70f - 34, y - 10), hoverNext ? Style.Hot : Style.Text, 20f, FrameAlign.Right);
        if (!Platform.IsMobile) DrawHintText();
    }

    // key hints, bottom centre: [up down] Choose  [left right] Change  [Enter] Select/Next  [Esc] Back
    List<(string key, string label)> Hints()
    {
        if (Layout == FrameLayout.Modal)
            return new List<(string key, string label)> { ("LR", Style.ChooseText()), ("Enter", Style.SelectText()) };
        var l = new List<(string, string)> { ("UD", Style.ChooseText()) };
        if (Layout == FrameLayout.Rows && rows.Any(r => !r.IsHidden && r.Steps)) l.Add(("LR", Style.ChangeText()));
        l.Add(("Enter", Next != null ? NextLabelTitle() : Style.SelectText()));
        if (ShowBack) l.Add(("Esc", Style.BackText()));
        return l;
    }

    string NextLabelTitle() => Next?.Label?.Invoke() ?? Style.NextText();

    float KeyWidth(string key) => key is "UD" or "LR" ? 36f : Math.Max(30f, FrameCanvas.Measure(canvas.Small, key, 14f) + 16f);

    float HintTotal(List<(string key, string label)> hints)
    {
        float total = -30f;
        foreach (var (k, l) in hints) total += KeyWidth(k) + 8 + FrameCanvas.Measure(canvas.Small, l, 15f) + 30;
        return total;
    }

    void DrawHintShapes()
    {
        var hints = Hints(); float x = Display.BaseWidth / 2f - HintTotal(hints) / 2f, y = 666f;
        foreach (var (k, l) in hints)
        {
            float kw = KeyWidth(k);
            var box = FrameCanvas.Chamfer(x, y - 19, kw, 24, 5);
            canvas.Poly(box, true, new Color(58, 58, 102), 1.5f, 0f);
            Vector2 c = new(x + kw / 2, y - 7);
            if (k == "UD") { canvas.Poly(new[] { c + new Vector2(-9, 2), c + new Vector2(-5, -3), c + new Vector2(-1, 2) }, false, Style.Text, 1.5f, 0f); canvas.Poly(new[] { c + new Vector2(1, -3), c + new Vector2(5, 2), c + new Vector2(9, -3) }, false, Style.Text, 1.5f, 0f); }
            if (k == "LR") { canvas.Poly(new[] { c + new Vector2(-3, -5), c + new Vector2(-8, 0), c + new Vector2(-3, 5) }, false, Style.Text, 1.5f, 0f); canvas.Poly(new[] { c + new Vector2(3, -5), c + new Vector2(8, 0), c + new Vector2(3, 5) }, false, Style.Text, 1.5f, 0f); }
            x += kw + 8 + FrameCanvas.Measure(canvas.Small, l, 15f) + 30;
        }
    }

    void DrawHintText()
    {
        var hints = Hints(); float x = Display.BaseWidth / 2f - HintTotal(hints) / 2f, y = 666f;
        foreach (var (k, l) in hints)
        {
            float kw = KeyWidth(k);
            if (k is not ("UD" or "LR")) canvas.Text(canvas.Small, k, new Vector2(x + kw / 2, y - 15), Style.Text, 14f, FrameAlign.Centre);
            canvas.Text(canvas.Small, l, new Vector2(x + kw + 8, y - 16), Style.Dim, 15f);
            x += kw + 8 + FrameCanvas.Measure(canvas.Small, l, 15f) + 30;
        }
    }

    #endregion

    #endregion
}
