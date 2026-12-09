using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Menus;

namespace BundleIndicator;

/// <summary>
/// Cuadro pegado al tooltip del objeto con los huecos del lote que lo pide.
/// Si varios lotes lo piden, los va alternando.
/// </summary>
public sealed class BundlePopup
{
    private const int Pad = 20;
    private const int Cell = 68;
    private const int IconSize = 48;
    private const int Gap = 4;
    private const int MinColumns = 4;

    /// <summary>Estrella de calidad iridio en LooseSprites/Cursors.</summary>
    public static readonly Rectangle PurpleStar = new(346, 392, 8, 8);

    private static readonly Color HighlightColor = new(255, 186, 0);

    private readonly ITranslationHelper i18n;
    private static Texture2D? junimoNote;
    private Item? lastItem;
    private double shownSince;

    private readonly Func<bool> showStar;

    public BundlePopup(ITranslationHelper i18n, Func<bool> showStar)
    {
        this.i18n = i18n;
        this.showStar = showStar;
    }

    public void Draw(SpriteBatch b, Item hovered, Rectangle tooltip, List<OpenBundle> bundles, float cycleSeconds, bool readable)
    {
        if (bundles.Count == 0)
            return;

        double now = Game1.currentGameTime.TotalGameTime.TotalSeconds;
        if (!ReferenceEquals(hovered, this.lastItem))
        {
            this.lastItem = hovered;
            this.shownSince = now;
        }
        int index = (int)((now - this.shownSince) / Math.Max(0.5f, cycleSeconds)) % bundles.Count;
        OpenBundle bundle = bundles[index];

        SpriteFont font = Game1.smallFont;
        string pager = bundles.Count > 1 ? $"{index + 1}/{bundles.Count}" : "";

        // Ancho: el del tooltip, o lo que haga falta para los textos y 4 columnas.
        int textWidth = bundles.Max(x => (int)Math.Max(font.MeasureString(this.Title(x, readable)).X, font.MeasureString(this.Status(x)).X));
        int headerWidth = IconSize + 12 + textWidth + (pager.Length > 0 ? 12 + (int)font.MeasureString(pager).X : 0);
        int width = Math.Max(tooltip.Width, Math.Max(headerWidth, MinColumns * Cell) + Pad * 2);
        int columns = Math.Max(1, (width - Pad * 2) / Cell);

        // Alto fijo para todos los lotes del ciclo, así el cuadro no salta.
        int line = (int)font.MeasureString("Ag").Y;
        int rows = bundles.Max(x => (x.Ingredients.Count + columns - 1) / columns);
        int headerHeight = Math.Max(IconSize, line * 2 + 4);
        int height = Pad * 2 + headerHeight + 12 + rows * Cell;

        Point pos = Place(tooltip, width, height);
        IClickableMenu.drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), pos.X, pos.Y, width, height, Color.White);

        // Cabecera: icono del lote, nombre, sala y estado.
        int x0 = pos.X + Pad;
        int y0 = pos.Y + Pad;
        this.DrawBundleIcon(b, bundle, new Vector2(x0, y0 + (headerHeight - IconSize) / 2));
        int textX = x0 + IconSize + 12;
        Utility.drawTextWithShadow(b, this.Title(bundle, readable), font, new Vector2(textX, y0), Game1.textColor);
        Color statusColor = bundle.CanComplete ? new Color(120, 30, 160) : Game1.textColor * 0.75f;
        b.DrawString(font, this.Status(bundle), new Vector2(textX, y0 + line + 4), statusColor);
        if (pager.Length > 0)
            b.DrawString(font, pager, new Vector2(pos.X + width - Pad - font.MeasureString(pager).X, y0), Game1.textColor * 0.6f);

        // Mini inventario con los huecos del lote.
        int gridWidth = Math.Min(columns, bundle.Ingredients.Count) * Cell;
        int gx = pos.X + (width - gridWidth) / 2;
        int gy = y0 + headerHeight + 12;
        for (int i = 0; i < bundle.Ingredients.Count; i++)
        {
            Ingredient ingredient = bundle.Ingredients[i];
            Vector2 cell = new(gx + i % columns * Cell + 2, gy + i / columns * Cell + 2);
            DrawSlot(b, ingredient, cell, hovered, !ingredient.Done && ingredient.Accepts(hovered));
        }
    }

    private string Title(OpenBundle bundle, bool readable)
    {
        string name = readable ? Game1.content.LoadString("Strings\\UI:JunimoNote_BundleName", bundle.Name) : "???";
        return $"{name} - {CommunityCenter.getAreaDisplayNameFromNumber(bundle.Area)}";
    }

    private string Status(OpenBundle bundle)
    {
        if (!bundle.Unlocked)
            return this.i18n.Get("popup.locked");
        if (bundle.CanComplete)
            return this.i18n.Get("popup.can-complete");
        return this.i18n.Get("popup.remaining", new { count = bundle.Remaining });
    }

    private void DrawBundleIcon(SpriteBatch b, OpenBundle bundle, Vector2 at)
    {
        b.Draw(JunimoNoteTexture, at, BundleIconSource(bundle.Color), Color.White, 0f, Vector2.Zero, IconSize / 16f, SpriteEffects.None, 1f);
        if (bundle.CanComplete && this.showStar())
            b.Draw(Game1.mouseCursors, at + new Vector2(IconSize - 14, -2), PurpleStar, Color.White, 0f, Vector2.Zero, 2f, SpriteEffects.None, 1f);
    }

    /// <summary>Textura de los lotes (LooseSprites/JunimoNote).</summary>
    public static Texture2D JunimoNoteTexture => junimoNote ??= Game1.content.Load<Texture2D>("LooseSprites\\JunimoNote");

    /// <summary>Mismo recorte que Bundle: fila de colores, segundo cuadro (el que se ve en reposo).</summary>
    public static Rectangle BundleIconSource(int color) => new(color * 256 % 512 + 16, 244 + color * 256 / 512 * 16, 16, 16);

    private static void DrawSlot(SpriteBatch b, Ingredient ingredient, Vector2 at, Item hovered, bool isHovered)
    {
        b.Draw(Game1.menuTexture, at, Game1.getSourceRectForStandardTileSheet(Game1.menuTexture, 10), Color.White, 0f, Vector2.Zero, 1f, SpriteEffects.None, 1f);

        if (ingredient.Done)
            ingredient.Icon.drawInMenu(b, at, 1f, 0.3f, 1f, StackDrawType.Draw, Color.White, false); // ya entregado
        else if (BundleTracker.HasEnough(ingredient, hovered))
            ingredient.Icon.drawInMenu(b, at, 1f, 1f, 1f, StackDrawType.Draw, Color.White, true); // lo tienes
        else
        {
            // Te falta: silueta, pero con la cantidad y la calidad que pide.
            ingredient.Icon.drawInMenu(b, at, 1f, 0.35f, 1f, StackDrawType.Hide, Color.Black, false);
            if (ingredient.Stack > 1)
            {
                float w = Utility.getWidthOfTinyDigitString(ingredient.Stack, 3f);
                Utility.drawTinyDigits(ingredient.Stack, b, at + new Vector2(64 - w + 3, 64 - 18 + 1), 3f, 1f, Color.White * 0.8f);
            }
            Rectangle? star = ingredient.Quality switch
            {
                1 => new Rectangle(338, 400, 8, 8),
                2 => new Rectangle(346, 400, 8, 8),
                >= 4 => PurpleStar,
                _ => null
            };
            if (star != null)
                b.Draw(Game1.mouseCursors, at + new Vector2(12, 52), star, Color.White * 0.8f, 0f, new Vector2(4, 4), 3f, SpriteEffects.None, 1f);
        }

        // Marco dorado en el hueco del objeto que tienes bajo el mouse.
        if (isHovered)
        {
            const int t = 3;
            Rectangle r = new((int)at.X, (int)at.Y, 64, 64);
            b.Draw(Game1.staminaRect, new Rectangle(r.X, r.Y, r.Width, t), HighlightColor);
            b.Draw(Game1.staminaRect, new Rectangle(r.X, r.Bottom - t, r.Width, t), HighlightColor);
            b.Draw(Game1.staminaRect, new Rectangle(r.X, r.Y, t, r.Height), HighlightColor);
            b.Draw(Game1.staminaRect, new Rectangle(r.Right - t, r.Y, t, r.Height), HighlightColor);
        }
    }

    /// <summary>Debajo del tooltip; si no cabe, encima; si tampoco, al costado.</summary>
    private static Point Place(Rectangle tooltip, int width, int height)
    {
        Rectangle screen = Utility.getSafeArea();
        int x = Math.Clamp(tooltip.X, screen.Left, Math.Max(screen.Left, screen.Right - width));

        if (tooltip.Bottom + Gap + height <= screen.Bottom)
            return new Point(x, tooltip.Bottom + Gap);
        if (tooltip.Top - Gap - height >= screen.Top)
            return new Point(x, tooltip.Top - Gap - height);

        int y = Math.Clamp(tooltip.Y, screen.Top, Math.Max(screen.Top, screen.Bottom - height));
        if (tooltip.Right + Gap + width <= screen.Right)
            return new Point(tooltip.Right + Gap, y);
        return new Point(Math.Max(screen.Left, tooltip.Left - Gap - width), y);
    }
}
