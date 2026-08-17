using Impostor.Api.Innersloth.Customization;

namespace ImpostorFunPlugin.Common;

/// <summary>
/// Momentaufnahme eines Outfits (Farbe, Hut, Skin, Pet, Visor), die per
/// /copy von einem Spieler ausgelesen und auf einen anderen Spieler oder
/// einen Bot uebertragen werden kann.
/// </summary>
public record OutfitSnapshot(byte ColorId, int HatId, int SkinId, int PetId, int VisorId)
{
    /// <summary>
    /// Liest ein Outfit aus fuenf Chat-Argumenten (Farbe, Hut, Skin, Pet, Visor).
    /// </summary>
    public static bool TryParse(IReadOnlyList<string> values, out OutfitSnapshot outfit)
    {
        outfit = default!;
        if (values.Count != 5)
        {
            return false;
        }

        if (!byte.TryParse(values[0], out var colorId) ||
            !int.TryParse(values[1], out var hatId) ||
            !int.TryParse(values[2], out var skinId) ||
            !int.TryParse(values[3], out var petId) ||
            !int.TryParse(values[4], out var visorId))
        {
            return false;
        }

        outfit = new OutfitSnapshot(colorId, hatId, skinId, petId, visorId);
        return true;
    }
}

/// <summary>
/// Liest und setzt Outfits. Die genauen Feldnamen an IPlayerInfo/
/// IPlayerControl haengen stark von der Impostor.Api-Version ab - siehe
/// Kommentare im Rumpf.
/// </summary>
public static class OutfitHelper
{
    public static OutfitSnapshot? TryGetOutfit(IPlayerControl playerControl)
    {
        // BEISPIEL (anzupassen an deine Impostor.Api-Version):
        // Aktuelle Kosmetik liegt meist in einem verschachtelten
        // "CurrentOutfit"/"DefaultOutfit"-Objekt an PlayerInfo, z.B.:
        //
        // var outfit = playerControl.PlayerInfo?.DefaultOutfit;
        // if (outfit is null) return null;
        // return new OutfitSnapshot(outfit.ColorId, outfit.HatId, outfit.SkinId, outfit.PetId, outfit.VisorId);
        //
        // Passe Objekt- und Feldnamen an deine Version an.
        return null;
    }

    public static async Task ApplyOutfitAsync(IPlayerControl target, OutfitSnapshot outfit)
    {
        // BEISPIEL (anzupassen an deine Impostor.Api-Version):
        // await target.RpcSetColorAsync(outfit.ColorId);
        foreach (var slot in CosmeticSlot.All)
        {
            await slot.ApplyAsync(target, slot.SelectId(outfit));
        }
    }
}

/// <summary>
/// Ein einzeln setzbarer Kosmetik-Slot. Buendelt Befehlsname, Anzeigename,
/// den RPC-Aufruf und die Zufalls-Obergrenze an einer Stelle, damit /sethat,
/// /setskin, /setpet, /setvisor, /bot add und /copy dieselbe Tabelle nutzen.
/// </summary>
public sealed record CosmeticSlot(
    string CommandName,
    string DisplayName,
    int MaxId,
    Func<IPlayerControl, int, Task> ApplyAsync,
    Func<OutfitSnapshot, int> SelectId)
{
    public static readonly IReadOnlyList<CosmeticSlot> All = new[]
    {
        new CosmeticSlot("sethat", "Hut", 110, async (p, id) => await p.RpcSetHatAsync(id), o => o.HatId),
        new CosmeticSlot("setskin", "Skin", 30, async (p, id) => await p.RpcSetSkinAsync(id), o => o.SkinId),
        new CosmeticSlot("setpet", "Pet", 20, async (p, id) => await p.RpcSetPetAsync(id), o => o.PetId),
        new CosmeticSlot("setvisor", "Visor", 20, async (p, id) => await p.RpcSetVisorAsync(id), o => o.VisorId),
    };

    public static readonly IReadOnlyDictionary<string, CosmeticSlot> ByCommand =
        All.ToDictionary(slot => slot.CommandName, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Erzeugt zufaellige, plausible Kosmetik-IDs fuer /bot add ohne
/// angegebene Werte. Die Obergrenzen (siehe <see cref="CosmeticSlot.MaxId"/>)
/// sind ungefaehre Platzhalter fuer den Stand "Innersloth 2024/2025" - passe
/// sie an die tatsaechliche Anzahl verfuegbarer Huete/Skins/Pets/Visoren
/// deiner Client-Version an, sonst koennen ungueltige (zu hohe) IDs vom
/// Client ignoriert werden.
/// </summary>
public static class CosmeticRandomizer
{
    public const byte MaxColorId = 17;

    public static byte RandomColor() => (byte)Random.Shared.Next(0, MaxColorId + 1);

    public static int RandomId(CosmeticSlot slot) => Random.Shared.Next(0, slot.MaxId + 1);

    public static OutfitSnapshot RandomOutfit() => new(
        RandomColor(),
        RandomId(CosmeticSlot.ByCommand["sethat"]),
        RandomId(CosmeticSlot.ByCommand["setskin"]),
        RandomId(CosmeticSlot.ByCommand["setpet"]),
        RandomId(CosmeticSlot.ByCommand["setvisor"]));
}
