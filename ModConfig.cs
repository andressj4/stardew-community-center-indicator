using StardewModdingAPI.Utilities;

namespace BundleIndicator;

/// <summary>Opciones editables en config.json.</summary>
public sealed class ModConfig
{
    /// <summary>Interruptor general: apaga los iconos, la estrella y el cuadro del lote.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Tecla para encender o apagar el mod jugando (sin asignar por defecto).</summary>
    public KeybindList ToggleKey { get; set; } = new();

    /// <summary>Qué icono se dibuja: la nota Junimo, el lote que lo pide, o una imagen propia.</summary>
    public IconStyle IconStyle { get; set; } = IconStyle.JunimoNote;

    /// <summary>Imagen propia (PNG), relativa a la carpeta del mod. Se usa con IconStyle = Custom.</summary>
    public string CustomIconPath { get; set; } = "custom-icon.png";

    /// <summary>Tamaño del icono (1 = píxeles originales, 4 = tamaño normal del juego).</summary>
    public float IconScale { get; set; } = 2f;

    /// <summary>Esquina del objeto: TopRight o TopLeft.</summary>
    public IconCorner Corner { get; set; } = IconCorner.TopRight;

    /// <summary>Si el icono late cuando el objeto se puede entregar ahora mismo.</summary>
    public bool Animate { get; set; } = true;

    /// <summary>
    /// Si se muestra (atenuado) en objetos que hacen falta pero aún no se pueden entregar:
    /// no tienes suficiente cantidad o la sala todavía no está desbloqueada.
    /// </summary>
    public bool ShowNotYetDeliverable { get; set; } = true;

    /// <summary>Si al pasar el mouse se muestra el cuadro con los huecos del lote.</summary>
    public bool ShowBundlePopup { get; set; } = true;

    /// <summary>Estrella morada diminuta en la esquina del icono cuando ya puedes completar el lote.</summary>
    public bool ShowCompletableStar { get; set; } = true;

    /// <summary>Menú de lotes: brillo en los lotes a los que puedes entregarles algo ahora.</summary>
    public bool MenuGlow { get; set; } = true;

    /// <summary>Opacidad del brillo (0.1 a 1), en el menú y en las notas de las salas.</summary>
    public float GlowOpacity { get; set; } = 1f;

    /// <summary>Menú de lotes: líneas grises si puedes entregar algo, doradas si puedes completarlo.</summary>
    public bool MenuRays { get; set; } = true;

    /// <summary>Lo mismo alrededor de la nota Junimo de cada sala, dentro del centro comunitario.</summary>
    public bool WorldHighlights { get; set; } = true;

    /// <summary>Segundos que se muestra cada lote cuando el objeto sirve para varios.</summary>
    public float PopupCycleSeconds { get; set; } = 2.5f;

}

public enum IconStyle
{
    JunimoNote,
    Bundle,
    Custom
}

public enum IconCorner
{
    TopRight,
    TopLeft
}
