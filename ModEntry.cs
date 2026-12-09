using System;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Menus;

namespace BundleIndicator;

public sealed class ModEntry : Mod
{
    /// <summary>Cada cuántos ticks se relee el estado de los lotes (60 = 1 segundo).</summary>
    private const uint RefreshTicks = 15;

    /// <summary>Icono de la nota Junimo en LooseSprites/Cursors.</summary>
    private static readonly Rectangle IconSource = new(331, 374, 15, 14);

    // Imagen propia del jugador; se vuelve a cargar si cambia la ruta.
    private static IModHelper ModHelper = null!;
    private static Texture2D? customIcon;
    private static string? customIconPath;

    private static ModConfig Config = new();
    private static IMonitor Log = null!;
    private static bool drawFailed;
    private static bool popupFailed;
    private static BundlePopup Popup = null!;

    // Recuadro del tooltip que se está dibujando, para pegar el cuadro del lote debajo.
    private static bool capturingTooltip;
    private static Rectangle? tooltipBox;
    private static int hoverDepth; // la versión con string llama a la de StringBuilder: solo cuenta la de afuera

    // Al dibujar los objetos del cuadro no se les pone el icono encima.
    private static bool drawingPopup;

    // Uno por pantalla: en pantalla dividida cada jugador tiene su inventario.
    private static readonly PerScreen<BundleTracker> Tracker = new(() => new BundleTracker());

    public override void Entry(IModHelper helper)
    {
        Config = helper.ReadConfig<ModConfig>();
        Log = this.Monitor;
        ModHelper = helper;
        Popup = new BundlePopup(helper.Translation, () => Config.ShowCompletableStar);

        helper.Events.GameLoop.SaveLoaded += (_, _) => Tracker.Value.Refresh();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Tracker.Value.Clear();
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
        helper.Events.GameLoop.GameLaunched += (_, _) => this.RegisterConfigMenu();
        helper.Events.Input.ButtonsChanged += this.OnButtonsChanged;

        Harmony harmony = new(this.ModManifest.UniqueID);
        // Cada parche va por separado: si en alguna versión del juego (por ejemplo Android) falta
        // una función, solo se apaga esa parte y el resto del mod sigue funcionando.
        this.TryPatch("item icons", () => harmony.Patch(
            original: AccessTools.Method(typeof(Item), nameof(Item.DrawMenuIcons)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(AfterDrawMenuIcons))
        ));
        this.TryPatch("bundle menu highlights", () => harmony.Patch(
            original: AccessTools.Method(typeof(Bundle), nameof(Bundle.draw)),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(BeforeBundleDraw))
        ));

        notePosition = AccessTools.Method(typeof(CommunityCenter), "getNotePosition", new[] { typeof(int) });
        if (notePosition == null)
            this.Monitor.Log("Couldn't find where the game puts the Junimo notes, so the highlights inside the Community Center are disabled.", LogLevel.Warn);
        helper.Events.Display.RenderedWorld += OnRenderedWorld;

        // El cuadro del lote es opcional: si esta versión del juego (por ejemplo Android) dibuja
        // los tooltips de otra forma, el mod sigue funcionando sin él.
        try
        {
            MethodInfo[] hoverText = FindHoverText();
            MethodInfo? textureBox = FindTextureBox();
            if (hoverText.Length == 0 || textureBox == null)
            {
                popupFailed = true;
                this.Monitor.Log("This game version draws tooltips differently, so the bundle popup is disabled. The icons still work.", LogLevel.Warn);
            }
            else
            {
                harmony.Patch(textureBox, postfix: new HarmonyMethod(typeof(ModEntry), nameof(AfterTextureBox)));
                foreach (MethodInfo method in hoverText)
                {
                    harmony.Patch(method,
                        prefix: new HarmonyMethod(typeof(ModEntry), nameof(BeforeHoverText)),
                        postfix: new HarmonyMethod(typeof(ModEntry), nameof(AfterHoverText)),
                        finalizer: new HarmonyMethod(typeof(ModEntry), nameof(HoverTextFinished))
                    );
                }
            }
        }
        catch (Exception ex)
        {
            popupFailed = true;
            this.Monitor.Log($"Couldn't set up the bundle popup, so it's disabled. The icons still work.\n{ex}", LogLevel.Warn);
        }
    }

    /// <summary>
    /// Todas las drawHoverText(SpriteBatch, texto, ..., Item hoveredItem, ...). En PC y Android
    /// tienen distintos parámetros (ver los adaptadores de IClickableMenu en SMAPI para Android).
    /// </summary>
    private static MethodInfo[] FindHoverText()
    {
        return typeof(IClickableMenu).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == nameof(IClickableMenu.drawHoverText))
            .Where(m => m.GetParameters() is { Length: > 1 } p && p[0].ParameterType == typeof(SpriteBatch) && p.Any(x => x.ParameterType == typeof(Item)))
            .ToArray();
    }

    /// <summary>drawTextureBox(SpriteBatch, Texture2D, Rectangle, x, y, ancho, alto, ...).</summary>
    private static MethodInfo? FindTextureBox()
    {
        Type[] start = { typeof(SpriteBatch), typeof(Texture2D), typeof(Rectangle), typeof(int), typeof(int), typeof(int), typeof(int) };
        return typeof(IClickableMenu).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == nameof(IClickableMenu.drawTextureBox))
            .Where(m => m.GetParameters() is var p && p.Length >= start.Length && start.Select((t, i) => p[i].ParameterType == t).All(ok => ok))
            .OrderByDescending(m => m.GetParameters().Length)
            .FirstOrDefault();
    }

    private void OnButtonsChanged(object? sender, ButtonsChangedEventArgs e)
    {
        if (!Context.IsWorldReady || !Config.ToggleKey.JustPressed())
            return;

        Config.Enabled = !Config.Enabled;
        this.Helper.WriteConfig(Config);
        if (Config.Enabled)
            Tracker.Value.Refresh();
        Game1.addHUDMessage(new HUDMessage(this.Helper.Translation.Get(Config.Enabled ? "hud.enabled" : "hud.disabled")) { noIcon = true });
    }

    /// <summary>Añade las opciones a Generic Mod Config Menu, si está instalado.</summary>
    private void RegisterConfigMenu()
    {
        var gmcm = this.Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (gmcm == null)
            return;

        IManifest mod = this.ModManifest;
        ITranslationHelper t = this.Helper.Translation;
        Func<string> T(string key) => () => t.Get(key);

        gmcm.Register(mod,
            reset: () => Config = new ModConfig(),
            save: () =>
            {
                this.Helper.WriteConfig(Config);
                if (Context.IsWorldReady)
                    Tracker.Value.Refresh();
            }
        );

        gmcm.AddSectionTitle(mod, T("config.general"));
        gmcm.AddBoolOption(mod, () => Config.Enabled, v => Config.Enabled = v, T("config.enabled.name"), T("config.enabled.tooltip"));
        gmcm.AddKeybindList(mod, () => Config.ToggleKey, v => Config.ToggleKey = v, T("config.toggle-key.name"), T("config.toggle-key.tooltip"));

        gmcm.AddSectionTitle(mod, T("config.icon"));
        gmcm.AddTextOption(mod, () => Config.IconStyle.ToString(), v => Config.IconStyle = Enum.Parse<IconStyle>(v), T("config.style.name"), T("config.style.tooltip"),
            allowedValues: Enum.GetNames<IconStyle>(), formatAllowedValue: v => t.Get($"config.style.{v}"));
        gmcm.AddTextOption(mod, () => Config.CustomIconPath, v => Config.CustomIconPath = v.Trim(), T("config.custom-path.name"), T("config.custom-path.tooltip"));
        gmcm.AddNumberOption(mod, () => Config.IconScale, v => Config.IconScale = v, T("config.icon-scale.name"), T("config.icon-scale.tooltip"), min: 1f, max: 4f, interval: 0.25f);
        gmcm.AddTextOption(mod, () => Config.Corner.ToString(), v => Config.Corner = Enum.Parse<IconCorner>(v), T("config.corner.name"), T("config.corner.tooltip"),
            allowedValues: Enum.GetNames<IconCorner>(), formatAllowedValue: v => t.Get($"config.corner.{v}"));
        gmcm.AddBoolOption(mod, () => Config.Animate, v => Config.Animate = v, T("config.animate.name"), T("config.animate.tooltip"));
        gmcm.AddBoolOption(mod, () => Config.ShowNotYetDeliverable, v => Config.ShowNotYetDeliverable = v, T("config.not-yet.name"), T("config.not-yet.tooltip"));
        gmcm.AddBoolOption(mod, () => Config.ShowCompletableStar, v => Config.ShowCompletableStar = v, T("config.star.name"), T("config.star.tooltip"));

        gmcm.AddSectionTitle(mod, T("config.menu"));
        gmcm.AddBoolOption(mod, () => Config.MenuGlow, v => Config.MenuGlow = v, T("config.menu-glow.name"), T("config.menu-glow.tooltip"));
        gmcm.AddNumberOption(mod, () => Config.GlowOpacity, v => Config.GlowOpacity = v, T("config.glow-opacity.name"), T("config.glow-opacity.tooltip"), min: 0.1f, max: 1f, interval: 0.05f,
            formatValue: v => $"{v * 100:0}%");
        gmcm.AddBoolOption(mod, () => Config.MenuRays, v => Config.MenuRays = v, T("config.menu-rays.name"), T("config.menu-rays.tooltip"));
        gmcm.AddBoolOption(mod, () => Config.WorldHighlights, v => Config.WorldHighlights = v, T("config.world.name"), T("config.world.tooltip"));

        gmcm.AddSectionTitle(mod, T("config.popup"));
        gmcm.AddBoolOption(mod, () => Config.ShowBundlePopup, v => Config.ShowBundlePopup = v, T("config.popup.name"), T("config.popup.tooltip"));
        gmcm.AddNumberOption(mod, () => Config.PopupCycleSeconds, v => Config.PopupCycleSeconds = v, T("config.cycle.name"), T("config.cycle.tooltip"), min: 1f, max: 10f, interval: 0.5f,
            formatValue: v => $"{v:0.0} s");
    }

    private static void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (Config.Enabled && Context.IsWorldReady && e.IsMultipleOf(RefreshTicks))
            Tracker.Value.Refresh();
    }

    private static void AfterDrawMenuIcons(Item __instance, SpriteBatch sb, Vector2 location, float scale_size, float transparency, float layer_depth)
    {
        // Solo en la interfaz: no sobre las máquinas del mundo.
        if (!Config.Enabled || drawFailed || drawingPopup || !Context.IsWorldReady || !Game1.uiMode)
            return;

        try
        {
            // En el menú de los lotes, los huecos ya entregados también se dibujan como objetos.
            if (Game1.activeClickableMenu is JunimoNoteMenu && !Game1.player.Items.Contains(__instance))
                return;

            BundleNeed need = Tracker.Value.GetNeed(__instance);
            if (need == BundleNeed.None || (need == BundleNeed.NotYet && !Config.ShowNotYetDeliverable))
                return;

            bool star = Config.ShowCompletableStar && Tracker.Value.CompletesBundle(__instance);
            DrawIcon(sb, __instance, location, scale_size, transparency, layer_depth, need == BundleNeed.Ready, star);
        }
        catch (Exception ex)
        {
            drawFailed = true; // no repetir el error en cada fotograma
            Log.Log($"Couldn't draw the indicator; it's disabled until you restart the game.\n{ex}", LogLevel.Error);
        }
    }

    // Los parches leen los argumentos por tipo y posición, no por nombre: así no dependen
    // de cómo se llamen los parámetros en cada versión del juego.
    private static bool menuFailed;
    private static bool worldFailed;
    private static MethodInfo? notePosition;

    private void TryPatch(string feature, Action patch)
    {
        try
        {
            patch();
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"Couldn't set up the {feature}, so that part is disabled. The rest of the mod still works.\n{ex}", LogLevel.Warn);
        }
    }

    /// <summary>Centro comunitario: brillo y líneas alrededor de la nota Junimo de cada sala.</summary>
    private static void OnRenderedWorld(object? sender, RenderedWorldEventArgs e)
    {
        if (worldFailed || notePosition == null || !Config.Enabled || !Config.WorldHighlights || (!Config.MenuGlow && !Config.MenuRays))
            return;
        if (Game1.currentLocation is not CommunityCenter center || Game1.eventUp)
            return;
        try
        {
            BundleTracker tracker = Tracker.Value;
            for (int area = 0; area <= 5; area++)
            {
                if (!center.isJunimoNoteAtArea(area))
                    continue;
                (bool deliver, bool complete) = tracker.GetAreaState(area);
                if (!deliver && !complete)
                    continue;
                Point tile = (Point)notePosition.Invoke(center, new object[] { area })!;
                Vector2 at = Game1.GlobalToLocal(Game1.viewport, new Vector2(tile.X * 64 + 32, tile.Y * 64 + 32));
                Highlights.Draw(e.SpriteBatch, at, deliver, complete, Config.MenuGlow, Config.MenuRays, size: 1.3f, hollow: true, depth: 1f, glowOpacity: Math.Clamp(Config.GlowOpacity, 0f, 1f));
            }
        }
        catch (Exception ex)
        {
            worldFailed = true;
            Log.Log($"Couldn't draw the highlights inside the Community Center; they're disabled until you restart the game.\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>Página de la sala del menú de lotes: dibuja el brillo y los rayos detrás de cada lote.</summary>
    private static void BeforeBundleDraw(Bundle __instance, SpriteBatch b)
    {
        if (menuFailed || !Config.Enabled || (!Config.MenuGlow && !Config.MenuRays) || !Context.IsWorldReady)
            return;
        try
        {
            if (Game1.activeClickableMenu is not JunimoNoteMenu { specificBundlePage: false } || __instance.complete)
                return;
            if (Tracker.Value.GetBundle(__instance.bundleIndex) is OpenBundle state)
                Highlights.Draw(b, __instance.bounds.Center.ToVector2(), state.CanDeliver, state.CanComplete, Config.MenuGlow, Config.MenuRays, size: 1f, hollow: false, depth: 0.87f, glowOpacity: Math.Clamp(Config.GlowOpacity, 0f, 1f));
        }
        catch (Exception ex)
        {
            menuFailed = true;
            Log.Log($"Couldn't draw the bundle menu highlights; they're disabled until you restart the game.\n{ex}", LogLevel.Error);
        }
    }

    private static void BeforeHoverText(object?[] __args)
    {
        if (++hoverDepth > 1)
            return;
        Item? hoveredItem = __args.OfType<Item>().FirstOrDefault();
        tooltipBox = null;
        capturingTooltip = hoveredItem != null && !popupFailed && Config.Enabled && Config.ShowBundlePopup;
    }

    private static void AfterTextureBox(object?[] __args)
    {
        // El primer recuadro que dibuja drawHoverText es el del tooltip.
        if (capturingTooltip && tooltipBox == null && __args[3] is int x && __args[4] is int y && __args[5] is int width && __args[6] is int height)
            tooltipBox = new Rectangle(x, y, width, height);
    }

    private static Exception? HoverTextFinished(Exception? __exception)
    {
        hoverDepth = Math.Max(0, hoverDepth - 1);
        if (hoverDepth == 0)
            capturingTooltip = false;
        return __exception; // no se traga errores del juego
    }

    private static void AfterHoverText(object?[] __args)
    {
        if (hoverDepth != 1 || !capturingTooltip)
            return;
        capturingTooltip = false;
        if (__args[0] is not SpriteBatch b || __args.OfType<Item>().FirstOrDefault() is not Item hoveredItem)
            return;
        if (tooltipBox is not Rectangle box || !Context.IsWorldReady || !Game1.uiMode || Game1.activeClickableMenu is JunimoNoteMenu)
            return;

        try
        {
            BundleTracker tracker = Tracker.Value;
            BundleNeed need = tracker.GetNeed(hoveredItem);
            if (need == BundleNeed.None || (need == BundleNeed.NotYet && !Config.ShowNotYetDeliverable))
                return;

            drawingPopup = true;
            Popup.Draw(b, hoveredItem, box, tracker.GetBundles(hoveredItem), Config.PopupCycleSeconds, tracker.CanReadJunimoText);
        }
        catch (Exception ex)
        {
            popupFailed = true;
            Log.Log($"Couldn't draw the bundle popup; it's disabled until you restart the game.\n{ex}", LogLevel.Error);
        }
        finally
        {
            drawingPopup = false;
        }
    }

    private static void DrawIcon(SpriteBatch sb, Item item, Vector2 location, float scaleSize, float transparency, float layerDepth, bool ready, bool star)
    {
        // Textura y recorte según el estilo; "unit" lleva el icono a unos 16 píxeles del juego.
        Texture2D texture = Game1.mouseCursors;
        Rectangle source = IconSource;
        float unit = 1f;
        if (Config.IconStyle == IconStyle.Bundle && Tracker.Value.GetMainBundle(item) is OpenBundle bundle)
        {
            texture = BundlePopup.JunimoNoteTexture;
            source = BundlePopup.BundleIconSource(bundle.Color);
        }
        else if (Config.IconStyle == IconStyle.Custom && GetCustomIcon() is Texture2D custom)
        {
            texture = custom;
            source = custom.Bounds;
            unit = 16f / Math.Max(custom.Width, custom.Height);
        }

        float size = Config.IconScale * unit;
        float scale = size * Math.Min(1f, scaleSize);
        if (ready && Config.Animate)
            scale *= 1f + 0.08f * (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalSeconds * 4.0);

        Vector2 origin = new(source.Width / 2f, source.Height / 2f);
        float halfWidth = origin.X * size;
        Vector2 center = location + new Vector2(
            Config.Corner == IconCorner.TopLeft ? halfWidth : 64f - halfWidth,
            origin.Y * size
        );
        Color color = (ready ? Color.White : Color.Gray * 0.65f) * transparency;

        sb.Draw(texture, center, source, color, 0f, origin, scale, SpriteEffects.None, Math.Min(1f, layerDepth + 2E-06f));

        // Estrella morada diminuta en la esquina superior derecha: ya puedes completar el lote.
        if (star)
        {
            float starScale = Math.Max(1f, Config.IconScale * 0.5f);
            Vector2 corner = center + new Vector2(halfWidth, -origin.Y * size);
            Vector2 starAt = corner - new Vector2(BundlePopup.PurpleStar.Width * starScale * 0.75f, BundlePopup.PurpleStar.Height * starScale * 0.25f);
            sb.Draw(Game1.mouseCursors, starAt, BundlePopup.PurpleStar, Color.White * transparency, 0f, Vector2.Zero, starScale, SpriteEffects.None, Math.Min(1f, layerDepth + 3E-06f));
        }
    }

    /// <summary>Carga la imagen propia; si no existe, avisa una vez y se usa la nota Junimo.</summary>
    private static Texture2D? GetCustomIcon()
    {
        string path = Config.CustomIconPath;
        if (path != customIconPath)
        {
            customIconPath = path;
            customIcon = null;
            try
            {
                customIcon = ModHelper.ModContent.Load<Texture2D>(path);
            }
            catch (Exception ex)
            {
                Log.Log($"Couldn't load the custom icon '{path}' from the mod folder, so the default icon is used. Put a PNG there or change CustomIconPath. {ex.Message}", LogLevel.Warn);
            }
        }
        return customIcon;
    }
}
