using Impostor.Api.Games;
using Impostor.Api.Innersloth.Customization;

namespace ImpostorFunPlugin.GameModes;

/// <summary>
/// Kapselt das erzwungene Verlassen eines Schachts.
/// Die konkrete Impostor.Api-Methode zum serverseitigen "Rauswerfen" aus einem
/// Vent unterscheidet sich je nach Version. Passe den Aufruf im Rumpf dieser
/// Methode an die bei dir vorhandene API an (z.B. eine RPC-Nachricht
/// "ExitVent" an alle Clients broadcasten, oder eine vorhandene
/// IPlayerControl-Methode nutzen, falls die Api sie bereitstellt).
/// </summary>
public static class VentHelper
{
    public static Task ForceExitVentAsync(IPlayerControl playerControl)
    {
        // BEISPIEL (anzupassen an deine Impostor.Api-Version):
        // await playerControl.NetworkTransform.SnapToAsync(lastVentPosition);
        // await playerControl.RpcExitVentAsync(ventId);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Kapselt das erzwungene Zurueckverwandeln eines Gestaltwandlers nach
/// Ablauf der festen Verwandlungsdauer.
/// </summary>
public static class ShapeshiftHelper
{
    public static async Task ForceRevertAfterAsync(IPlayerControl playerControl, int seconds)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds));

            // BEISPIEL (anzupassen an deine Impostor.Api-Version):
            // await playerControl.RpcShapeshiftAsync(playerControl, shouldAnimate: true, revert: true);
        }
        catch (Exception)
        {
            // Fire-and-forget: der Spieler kann die Lobby zwischenzeitlich verlassen
            // haben. Ohne Fang bleibt die Exception unbeobachtet.
        }
    }
}

/// <summary>
/// Erzwingt einen festen, frei waehlbaren Anzeige-Level fuer den Host
/// (Standard hier: 104), unabhaengig vom tatsaechlichen Innersloth-Konto-Level.
/// </summary>
public static class HostLevelHelper
{
    public const int DesiredHostLevel = 104;

    public static Task ApplyAsync(IPlayerControl hostControl)
    {
        // BEISPIEL (anzupassen an deine Impostor.Api-Version):
        // Der in der Lobby neben dem Namen angezeigte Level stammt aus den
        // vom Client mitgesendeten Kosmetik-/Kontodaten und wird i.d.R. NICHT
        // als eigenstaendiges Feld an IPlayerInfo/IPlayerControl exponiert.
        // Je nach Impostor.Api-Version findest du ihn z.B. unter:
        //   hostControl.PlayerInfo.PlayerLevel = DesiredHostLevel;
        //   await hostControl.RpcSetLevelAsync(DesiredHostLevel);
        // oder er muss ueber ein eigenes, per Hand gebautes RPC-Paket
        // (Innersloth-Netcode "SetLevel"/"NameplateLevel") an alle Clients
        // gesendet werden. Bitte gegen deine konkrete Api-Version pruefen -
        // ich kann den exakten Namen ohne Zugriff auf deine Version nicht
        // garantieren.
        return Task.CompletedTask;
    }
}

/// <summary>
/// Schaltet einem Spieler serverseitig alle Kleiderschrank-Items
/// (Huete, Skins, Pets, Visoren) frei, unabhaengig vom tatsaechlichen
/// Kontostand/DLC-Besitz.
/// </summary>
public static class UnlockAllHelper
{
    public static Task ApplyAsync(IPlayerControl playerControl)
    {
        // BEISPIEL (anzupassen an deine Impostor.Api-Version):
        // Innersloth prueft Kosmetik-Besitz normalerweise NICHT server-
        // seitig beim Anlegen (der Client blendet nur nicht besessene
        // Items im Auswahlmenü aus). Ein reines Serverplugin kann daher
        // in der Regel schon jetzt jede Hut-/Skin-/Pet-/Visor-ID per RPC
        // setzen (siehe /sethat, /setskin, /setpet) - "freischalten" im
        // Sinne von "im Kleiderschrank am Laptop sichtbar machen" erfordert
        // dagegen ein eigenes Paket, das dem Client eine vollstaendige
        // "unlocked items"-Bitmaske sendet, z.B.:
        //   await playerControl.RpcSetUnlockedCosmeticsAsync(allItemsMask);
        // Der exakte RPC-Name existiert in vielen Impostor.Api-Versionen
        // gar nicht als High-Level-Methode - ggf. musst du ihn als
        // benutzerdefiniertes Paket selbst zusammenbauen.
        return Task.CompletedTask;
    }
}

/// <summary>
/// Momentaufnahme eines Outfits (Farbe, Hut, Skin, Pet, Visor), die per
/// /copy von einem Spieler ausgelesen und auf einen anderen Spieler oder
/// einen Bot uebertragen werden kann.
/// </summary>
public record OutfitSnapshot(byte ColorId, int HatId, int SkinId, int PetId, int VisorId);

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

    public static Task ApplyOutfitAsync(IPlayerControl target, OutfitSnapshot outfit)
    {
        // BEISPIEL (anzupassen an deine Impostor.Api-Version):
        // await target.RpcSetColorAsync(outfit.ColorId);
        // await target.RpcSetHatAsync(outfit.HatId);
        // await target.RpcSetSkinAsync(outfit.SkinId);
        // await target.RpcSetPetAsync(outfit.PetId);
        // await target.RpcSetVisorAsync(outfit.VisorId);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Erzeugt zufaellige, plausible Kosmetik-IDs fuer /bot add ohne
/// angegebene Werte. Die Obergrenzen sind ungefaehre Platzhalter fuer den
/// Stand "Innersloth 2024/2025" - passe sie an die tatsaechliche Anzahl
/// verfuegbarer Huete/Skins/Pets/Visoren deiner Client-Version an, sonst
/// koennen ungueltige (zu hohe) IDs vom Client ignoriert werden.
/// </summary>
public static class CosmeticRandomizer
{
    private static readonly Random Rng = new();

    public const byte MaxColorId = 17;
    public const int MaxHatId = 110;
    public const int MaxSkinId = 30;
    public const int MaxPetId = 20;
    public const int MaxVisorId = 20;

    public static byte RandomColor() => (byte)Rng.Next(0, MaxColorId + 1);
    public static int RandomHat() => Rng.Next(0, MaxHatId + 1);
    public static int RandomSkin() => Rng.Next(0, MaxSkinId + 1);
    public static int RandomPet() => Rng.Next(0, MaxPetId + 1);
    public static int RandomVisor() => Rng.Next(0, MaxVisorId + 1);
}

/// <summary>
/// Kapselt Spielende- und Kill-Operationen, die von mehreren Modi
/// (Roundtime, Hot Potato) benoetigt werden.
/// </summary>
public static class GameEndHelper
{
    public static Task EndGameAsync(IGame game, bool crewWins)
    {
        // BEISPIEL (anzupassen an deine Impostor.Api-Version):
        // var reason = crewWins ? GameOverReason.HumansByTask : GameOverReason.ImpostorsByKill;
        // await game.GameNet.SendGameOverAsync(reason);
        return Task.CompletedTask;
    }

    public static Task KillPlayerAsync(IPlayerControl playerControl)
    {
        // BEISPIEL (anzupassen an deine Impostor.Api-Version):
        // await playerControl.RpcMurderPlayerAsync(playerControl);
        return Task.CompletedTask;
    }

    public static Task BroadcastMessageAsync(IGame game, string message)
    {
        // BEISPIEL: Systemnachricht an alle Spieler im Chat senden.
        // foreach (var player in game.Players)
        // {
        //     await player.Character?.SendChatToPlayerAsync(message);
        // }
        return Task.CompletedTask;
    }
}
