using System.Collections.Generic;
using System.Linq;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Menus;
using SObject = StardewValley.Object;

namespace BundleIndicator;

/// <summary>Cuánto le sirve un objeto al centro cívico.</summary>
public enum BundleNeed
{
    /// <summary>No hace falta, ya se entregó, o le falta calidad.</summary>
    None,

    /// <summary>Hace falta, pero falta cantidad o la sala sigue bloqueada.</summary>
    NotYet,

    /// <summary>Se puede entregar ahora mismo.</summary>
    Ready
}

/// <summary>Un hueco de un lote.</summary>
public sealed class Ingredient
{
    public OpenBundle Bundle { get; init; } = null!;
    public string? QualifiedId { get; init; }
    public int Category { get; init; }
    public int Stack { get; init; }
    public int Quality { get; init; }
    public bool Done { get; init; }

    /// <summary>Objeto de ejemplo para dibujar el hueco.</summary>
    public Item Icon { get; init; } = null!;

    // Mismas reglas que Bundle.IsValidItemForThisIngredientDescription.
    public bool Accepts(Item item)
    {
        if (item.Quality < this.Quality)
            return false;
        if (this.QualifiedId != null)
            return item.QualifiedItemId == this.QualifiedId;
        return item.Category == this.Category
            || (this.Category == SObject.EggCategory && item.QualifiedItemId == "(O)107"); // huevo de dinosaurio
    }
}

/// <summary>Un lote que todavía no está completo.</summary>
public sealed class OpenBundle
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int Area { get; init; }
    public int Color { get; init; }
    public bool Unlocked { get; init; }

    /// <summary>Cuántos huecos faltan por llenar.</summary>
    public int Remaining { get; init; }

    public List<Ingredient> Ingredients { get; } = new();

    /// <summary>Con el inventario actual se puede terminar el lote.</summary>
    public bool CanComplete { get; set; }

    /// <summary>Con el inventario actual se puede entregar al menos un hueco.</summary>
    public bool CanDeliver { get; set; }
}

/// <summary>
/// Lotes e ingredientes que aún faltan. Se lee de <c>netWorldState</c>, que el juego sincroniza
/// con todos los jugadores, así que vale igual para el anfitrión y para los invitados.
/// </summary>
public sealed class BundleTracker
{
    private const int AbandonedJojaMart = 6;

    private List<OpenBundle> bundles = new();
    private List<Ingredient> pending = new();
    private readonly Dictionary<string, Item> icons = new();

    public bool CanReadJunimoText { get; private set; }

    /// <summary>Vuelve a calcular lo que falta a partir del estado sincronizado.</summary>
    public void Refresh()
    {
        List<OpenBundle> result = new();
        this.CanReadJunimoText = Game1.player.hasOrWillReceiveMail("canReadJunimoText");

        if (!Game1.MasterPlayer.mailReceived.Contains("JojaMember"))
        {
            var world = Game1.netWorldState.Value;
            int completeBundles = CountCompleteBundles();

            foreach ((string key, string raw) in world.BundleData)
            {
                string[] keyParts = key.Split('/');
                string[] fields = raw.Split('/');
                if (keyParts.Length < 2 || fields.Length < 3 || !int.TryParse(keyParts[1], out int id))
                    continue;
                if (!world.Bundles.TryGetValue(id, out bool[] done))
                    continue;

                int area = CommunityCenter.getAreaNumberFromName(keyParts[0]);
                bool unlocked = this.CanReadJunimoText && IsRoomUnlocked(area, completeBundles);
                if (area == AbandonedJojaMart && !unlocked)
                    continue; // no es parte del centro cívico hasta que se descubre

                OpenBundle? bundle = this.Parse(id, area, fields, done, unlocked);
                if (bundle != null)
                    result.Add(bundle);
            }
        }

        this.bundles = result;
        this.pending = result.SelectMany(b => b.Ingredients).Where(i => !i.Done).ToList();
        this.UpdateCanComplete();
    }

    public void Clear()
    {
        this.bundles = new();
        this.pending = new();
    }

    /// <summary>Indica si el objeto sirve para algún hueco que siga sin llenar.</summary>
    public BundleNeed GetNeed(Item item)
    {
        if (!IsCandidate(item))
            return BundleNeed.None;

        BundleNeed best = BundleNeed.None;
        foreach (Ingredient ingredient in this.pending)
        {
            if (!ingredient.Accepts(item))
                continue;
            if (ingredient.Bundle.Unlocked && CountAvailable(item, ingredient) >= ingredient.Stack)
                return BundleNeed.Ready;
            best = BundleNeed.NotYet;
        }
        return best;
    }

    /// <summary>Indica si el objeto es parte de un lote que ya puedes completar con tu inventario.</summary>
    public bool CompletesBundle(Item item)
    {
        return IsCandidate(item) && this.pending.Any(i => i.Bundle.CanComplete && i.Accepts(item));
    }

    /// <summary>El lote que representa al objeto en su icono: el que puedes completar, o si no uno desbloqueado.</summary>
    public OpenBundle? GetMainBundle(Item item)
    {
        if (!IsCandidate(item))
            return null;
        OpenBundle? best = null;
        foreach (Ingredient ingredient in this.pending)
        {
            if (!ingredient.Accepts(item))
                continue;
            OpenBundle b = ingredient.Bundle;
            if (best == null || (b.CanComplete && !best.CanComplete) || (b.CanComplete == best.CanComplete && b.Unlocked && !best.Unlocked))
                best = b;
        }
        return best;
    }

    /// <summary>Si a algún lote abierto de esa sala le puedes entregar algo, o completarlo.</summary>
    public (bool CanDeliver, bool CanComplete) GetAreaState(int area)
    {
        bool deliver = false, complete = false;
        foreach (OpenBundle bundle in this.bundles)
        {
            if (bundle.Area != area)
                continue;
            deliver |= bundle.CanDeliver;
            complete |= bundle.CanComplete;
        }
        return (deliver, complete);
    }

    /// <summary>Estado del lote con ese número, si sigue abierto.</summary>
    public OpenBundle? GetBundle(int id)
    {
        foreach (OpenBundle bundle in this.bundles)
        {
            if (bundle.Id == id)
                return bundle;
        }
        return null;
    }

    /// <summary>Lotes abiertos que aceptan el objeto: primero los que puedes completar.</summary>
    public List<OpenBundle> GetBundles(Item item)
    {
        if (!IsCandidate(item))
            return new();
        return this.pending
            .Where(i => i.Accepts(item))
            .Select(i => i.Bundle)
            .Distinct()
            .OrderByDescending(b => b.CanComplete)
            .ThenByDescending(b => b.Unlocked)
            .ToList();
    }

    /// <summary>
    /// Si tienes lo necesario para ese hueco: el inventario más el objeto señalado, aunque esté
    /// en un cofre. Es la misma cuenta que decide si el icono de ese objeto brilla.
    /// </summary>
    public static bool HasEnough(Ingredient ingredient, Item? hovered)
    {
        bool counts = hovered != null && ingredient.Accepts(hovered);
        return CountAvailable(counts ? hovered : null, ingredient) >= ingredient.Stack;
    }

    private static bool IsCandidate(Item item)
    {
        return item is SObject obj && !obj.bigCraftable.Value && !obj.IsRecipe;
    }

    private OpenBundle? Parse(int id, int area, string[] fields, bool[] done, bool unlocked)
    {
        string[] parts = ArgUtility.SplitBySpace(fields[2]);
        int count = parts.Length / 3;
        int slots = ArgUtility.GetInt(fields, 4, count);

        int filled = 0;
        for (int i = 0; i < count; i++)
        {
            if (IsDone(done, i))
                filled++;
        }
        if (filled >= slots)
            return null; // lote completo: lo que sobra ya no se puede entregar

        OpenBundle bundle = new()
        {
            Id = id,
            Name = ArgUtility.Get(fields, 6) ?? fields[0],
            Area = area,
            Color = ArgUtility.GetInt(fields, 3),
            Unlocked = unlocked,
            Remaining = slots - filled
        };

        for (int i = 0; i < count; i++)
        {
            string idOrCategory = parts[i * 3];
            if (idOrCategory == "-1") // -1 = lote de dinero
                return null;
            if (!int.TryParse(parts[i * 3 + 1], out int stack) || !int.TryParse(parts[i * 3 + 2], out int quality))
                continue;

            bool isCategory = int.TryParse(idOrCategory, out int category) && category < 0;
            string? qualifiedId = isCategory ? null : ItemRegistry.QualifyItemId(idOrCategory) ?? "(O)" + idOrCategory;
            bundle.Ingredients.Add(new Ingredient
            {
                Bundle = bundle,
                QualifiedId = qualifiedId,
                Category = isCategory ? category : 0,
                Stack = stack,
                Quality = quality,
                Done = IsDone(done, i),
                Icon = this.GetIcon(isCategory ? idOrCategory : qualifiedId!, isCategory, stack, quality)
            });
        }
        return bundle.Ingredients.Count > 0 ? bundle : null;
    }

    // Mismo objeto de ejemplo que muestra el menú de los lotes.
    private Item GetIcon(string idOrCategory, bool isCategory, int stack, int quality)
    {
        string key = $"{idOrCategory}|{stack}|{quality}";
        if (!this.icons.TryGetValue(key, out Item? icon))
        {
            string itemId = isCategory
                ? JunimoNoteMenu.GetRepresentativeItemId(new BundleIngredientDescription(idOrCategory, stack, quality, false))
                : idOrCategory;
            icon = ItemRegistry.Create(itemId, stack, quality, allowNull: true) ?? ItemRegistry.Create("(O)0", stack);
            this.icons[key] = icon;
        }
        return icon;
    }

    /// <summary>Reparte el inventario entre los huecos que faltan para ver si alcanza.</summary>
    private void UpdateCanComplete()
    {
        List<(Item Item, int Left)> inventory = Game1.player.Items
            .Where(i => i != null && IsCandidate(i))
            .Select(i => (i!, i!.Stack))
            .ToList();

        foreach (OpenBundle bundle in this.bundles)
        {
            bundle.CanComplete = false;
            bundle.CanDeliver = false;
            if (!bundle.Unlocked)
                continue;

            var pool = inventory.ToArray();
            int filled = 0;
            // Primero los huecos más exigentes, para no gastar en uno genérico lo que pide uno concreto.
            foreach (Ingredient ingredient in bundle.Ingredients.Where(i => !i.Done).OrderBy(i => i.QualifiedId == null).ThenByDescending(i => i.Quality))
            {
                int have = 0;
                for (int k = 0; k < pool.Length; k++)
                {
                    if (ingredient.Accepts(pool[k].Item))
                        have += pool[k].Left;
                }
                if (have < ingredient.Stack)
                    continue;
                bundle.CanDeliver = true;

                int need = ingredient.Stack;
                for (int k = 0; k < pool.Length && need > 0; k++)
                {
                    if (!ingredient.Accepts(pool[k].Item))
                        continue;
                    int take = System.Math.Min(need, pool[k].Left);
                    pool[k].Left -= take;
                    need -= take;
                }
                filled++;
            }
            bundle.CanComplete = filled >= bundle.Remaining;
        }
    }

    private static bool IsDone(bool[] done, int index)
    {
        return index < done.Length && done[index];
    }

    /// <summary>El juego permite juntar varias pilas del inventario para un mismo hueco.</summary>
    private static long CountAvailable(Item? item, Ingredient ingredient)
    {
        long total = 0;
        bool inInventory = item == null;
        foreach (Item? other in Game1.player.Items)
        {
            if (other == null)
                continue;
            if (ReferenceEquals(other, item))
                inInventory = true;
            if (ingredient.Accepts(other))
                total += other.Stack;
        }
        return inInventory ? total : total + item!.Stack;
    }

    // Equivale a CommunityCenter.numberOfCompleteBundles.
    private static int CountCompleteBundles()
    {
        return Game1.netWorldState.Value.Bundles.Pairs.Count(pair => pair.Value.All(done => done));
    }

    // Equivale a CommunityCenter.shouldNoteAppearInArea, sin depender de que el mapa esté cargado.
    private static bool IsRoomUnlocked(int area, int completeBundles)
    {
        return area switch
        {
            1 => true,                              // sala de manualidades
            0 or 2 => completeBundles > 0,          // despensa, acuario
            3 => completeBundles > 1,               // sala de calderas
            5 => completeBundles > 2,               // tablón de anuncios
            4 => completeBundles > 3,               // bóveda
            AbandonedJojaMart => Utility.HasAnyPlayerSeenEvent("191393"),
            _ => false
        };
    }
}
