using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace BundleIndicator;

/// <summary>
/// Brillo y líneas alrededor de un lote (en el menú) o de la nota Junimo de una sala (en el centro comunitario).
/// El brillo indica que puedes entregar algo; las líneas doradas, que puedes completar un lote.
/// </summary>
public static class Highlights
{
    private static readonly Color GlowColor = new(255, 140, 0);
    private static readonly Color GlowCore = new(255, 210, 60);
    private static readonly Color GoldRay = new(240, 150, 20);
    private const int RayCount = 12;

    private static Texture2D? glow, ring;

    /// <param name="center">Centro en pantalla.</param>
    /// <param name="size">1 = tamaño del menú; más grande para la nota del mapa.</param>
    /// <param name="hollow">Deja libre el centro, para no tapar la nota cuando se dibuja encima.</param>
    public static void Draw(SpriteBatch b, Vector2 center, bool canDeliver, bool canComplete, bool showGlow, bool showRays, float size, bool hollow, float depth, float glowOpacity = 1f)
    {
        if (!canDeliver && !canComplete)
            return;
        double time = Game1.currentGameTime.TotalGameTime.TotalSeconds;

        if (showRays && canComplete)
        {
            Color color = GoldRay;
            float spin = (float)(time * 0.6);
            float start = hollow ? 30f * size : 0f;
            for (int i = 0; i < RayCount; i++)
            {
                float angle = spin + MathHelper.TwoPi * i / RayCount;
                float length = ((i % 2 == 0 ? 72f : 54f) + 5f * (float)Math.Sin(time * 3 + i)) * size - start;
                Vector2 from = center + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * start;
                b.Draw(Game1.staminaRect, from, null, color * (i % 2 == 0 ? 0.95f : 0.7f), angle, new Vector2(0f, 0.5f), new Vector2(length, (i % 2 == 0 ? 6f : 4f) * size), SpriteEffects.None, depth);
            }
        }

        if (showGlow)
        {
            Texture2D texture = hollow ? (ring ??= CreateGlow(64, hollow: true)) : (glow ??= CreateGlow(64, hollow: false));
            float wave = (float)Math.Sin(time * 4);
            float pulse = (0.8f + 0.2f * wave) * glowOpacity;
            Vector2 origin = new(texture.Width / 2f);
            if (hollow)
            {
                // Sobre la nota del mapa: halo con el centro libre.
                float radius = (64f + 6f * wave) * size;
                b.Draw(texture, center, null, GlowColor * pulse, 0f, origin, radius * 2 / texture.Width, SpriteEffects.None, depth);
                b.Draw(texture, center, null, GlowCore * pulse, 0f, origin, radius * 1.3f / texture.Width, SpriteEffects.None, depth);
            }
            else
            {
                // En el menú el papel es claro: tres capas más grandes y opacas para que la radiación se note.
                float radius = (84f + 10f * wave) * size;
                b.Draw(texture, center, null, GlowColor * pulse, 0f, origin, radius * 2.2f / texture.Width, SpriteEffects.None, depth);
                b.Draw(texture, center, null, GlowColor * pulse, 0f, origin, radius * 1.6f / texture.Width, SpriteEffects.None, depth);
                b.Draw(texture, center, null, GlowCore * glowOpacity, 0f, origin, radius * 1.1f / texture.Width, SpriteEffects.None, depth);
            }
        }
    }

    /// <summary>Círculo que se desvanece hacia el borde; si es hueco, también hacia el centro.</summary>
    private static Texture2D CreateGlow(int size, bool hollow)
    {
        Texture2D texture = new(Game1.graphics.GraphicsDevice, size, size);
        Color[] data = new Color[size * size];
        float r = size / 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r)) / r;
                float a = hollow
                    ? MathHelper.Clamp(1f - Math.Abs(d - 0.62f) / 0.38f, 0f, 1f)
                    : MathHelper.Clamp(1f - d, 0f, 1f);
                a = (float)Math.Pow(a, 1.4);
                data[y * size + x] = Color.White * a;
            }
        }
        texture.SetData(data);
        return texture;
    }
}
