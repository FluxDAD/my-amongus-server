using System.Collections.Concurrent;
using Impostor.Api.Games;
using Impostor.Api.Innersloth.Customization;
using ImpostorFunPlugin.GameModes;
using Microsoft.Extensions.Logging;

namespace ImpostorFunPlugin.Services;

/// <summary>
/// Ergebnis einer Bot-Operation. Ein blankes <c>bool</c> hat vorher jeden
/// Fehlergrund (Name doppelt, Bot unbekannt, Outfit nicht lesbar, API-Fehler)
/// auf "false" reduziert, sodass der Spieler nur "hat nicht funktioniert" sah.
/// </summary>
public enum BotOperationResult
{
    Success,
    AlreadyExists,
    NotFound,
    OutfitUnavailable,
    Failed,
}

/// <summary>
/// 6) FAKE-SPIELER / BOTS
///
/// WICHTIGER HINWEIS ZUR MACHBARKEIT:
/// Impostor.Server ist ein reiner Server ohne eigene "KI-Client"-Implementierung.
/// Ein voll funktionsfaehiger Bot (der sich bewegt, Aufgaben macht, faked
/// Netzwerkpakete wie ein echter Client sendet) erfordert, dass der Server
/// fuer diesen Spieler selbst einen virtuellen "Client" simuliert - inkl.
/// PlayerControl-, PlayerPhysics- und NetworkTransform-Spawn ueber das
/// Innersloth-Netcode-Protokoll (SpawnFlags, ClientId-Vergabe usw.).
///
/// Diese Klasse zeigt das GERUEST dafuer: sie verwaltet eine Liste an
/// "Fake-Spielern" pro Spiel inkl. Name und vollstaendig einstellbarer
/// Kosmetik (Farbe, Hut, Skin, Visor) und kapselt die Stellen, an denen du
/// die tatsaechlichen Impostor.Api/Innersloth-Netcode-Aufrufe ergaenzen
/// musst (SpawnPlayerAsync, RpcSetColor, RpcSetHat, RpcSetSkin, RpcSetVisor).
/// Ohne diese Tiefen-Integration erscheinen die Bots NICHT sichtbar im Spiel -
/// die Datenstruktur und Befehle sind aber bereits vollstaendig nutzbar,
/// sobald du die Spawn-Logik fuer deine Impostor.Api-Version ergaenzt.
/// </summary>
public class BotManager
{
    private readonly ILogger<BotManager> _logger;

    // Bot-Befehle koennen aus mehreren Lobbys parallel eintreffen.
    private readonly ConcurrentDictionary<IGame, List<FakePlayer>> _bots = new();

    public BotManager(ILogger<BotManager> logger)
    {
        _logger = logger;
    }

    public async Task<BotOperationResult> AddBotAsync(IGame game, string name, byte colorId, int hatId, int skinId, int petId, int visorId)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            _logger.LogWarning("[Bot] Leerer Bot-Name abgelehnt.");
            return BotOperationResult.Failed;
        }

        try
        {
            var bots = GetBotList(game);
            if (bots.Any(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                _logger.LogWarning("[Bot] Ein Bot namens '{Name}' existiert bereits.", name);
                return BotOperationResult.AlreadyExists;
            }

            var fakePlayer = new FakePlayer
            {
                Name = name,
                ColorId = colorId,
                HatId = hatId,
                SkinId = skinId,
                PetId = petId,
                VisorId = visorId,
            };

            // --- HIER: tatsaechlichen Spawn ueber Impostor.Api ergaenzen -----
            // Beispiel-Skizze (Methoden-/Klassennamen an deine Api-Version anpassen):
            //
            // var clientId = game.AllocateFreeClientId();
            // var playerControl = await game.SpawnFakePlayerAsync(clientId, name);
            // await playerControl.RpcSetColorAsync(colorId);
            // await playerControl.RpcSetHatAsync(hatId);
            // await playerControl.RpcSetSkinAsync(skinId);
            // await playerControl.RpcSetPetAsync(petId);
            // await playerControl.RpcSetVisorAsync(visorId);
            // fakePlayer.PlayerControl = playerControl;

            bots.Add(fakePlayer);
            _logger.LogInformation(
                "[Bot] '{Name}' hinzugefuegt (Farbe {Color}, Hut {Hat}, Skin {Skin}, Pet {Pet}, Visor {Visor}).",
                name, colorId, hatId, skinId, petId, visorId);

            await Task.CompletedTask;
            return BotOperationResult.Success;
        }
        catch (OperationCanceledException)
        {
            // Abbruch (Server-Shutdown o.ae.) darf nicht als "Bot-Fehler"
            // verschluckt werden, sondern muss weiter nach oben laufen.
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Bot] Fehler beim Hinzufuegen von Bot '{Name}'.", name);
            return BotOperationResult.Failed;
        }
    }

    /// <summary>
    /// Vereinfachtes Spawnen: /bot add <n> ohne Ausruestungs-Zahlen ->
    /// zufaellige, aber gueltige Farbe/Hut/Skin/Pet/Visor auswaehlen.
    /// </summary>
    public Task<BotOperationResult> AddBotWithRandomOutfitAsync(IGame game, string name)
    {
        return AddBotAsync(
            game,
            name,
            CosmeticRandomizer.RandomColor(),
            CosmeticRandomizer.RandomHat(),
            CosmeticRandomizer.RandomSkin(),
            CosmeticRandomizer.RandomPet(),
            CosmeticRandomizer.RandomVisor());
    }

    public async Task<BotOperationResult> RemoveBotAsync(IGame game, string name)
    {
        var bots = GetBotList(game);
        var bot = bots.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (bot is null)
        {
            _logger.LogWarning("[Bot] '{Name}' konnte nicht entfernt werden - kein Bot mit diesem Namen.", name);
            return BotOperationResult.NotFound;
        }

        // --- HIER: tatsaechlichen Despawn ueber Impostor.Api ergaenzen -----
        // if (bot.PlayerControl is not null)
        // {
        //     await game.DespawnFakePlayerAsync(bot.PlayerControl);
        // }

        bots.Remove(bot);
        _logger.LogInformation("[Bot] '{Name}' entfernt.", name);
        await Task.CompletedTask;
        return BotOperationResult.Success;
    }

    /// <summary>
    /// Entfernt alle Bots und meldet, wie viele davon wirklich entfernt wurden.
    /// Frueher wurde immer die Ausgangsanzahl gemeldet - fehlgeschlagene
    /// Entfernungen sahen fuer den Host damit wie ein Erfolg aus.
    /// </summary>
    public async Task<(int Removed, int Failed)> ClearBotsAsync(IGame game)
    {
        var bots = GetBotList(game);
        var removed = 0;
        var failed = 0;

        foreach (var bot in bots.ToList())
        {
            BotOperationResult result;
            try
            {
                result = await RemoveBotAsync(game, bot.Name);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Bot] Fehler beim Entfernen von Bot '{Name}'.", bot.Name);
                failed++;
                continue;
            }

            if (result == BotOperationResult.Success)
            {
                removed++;
            }
            else
            {
                failed++;
            }
        }

        if (failed > 0)
        {
            _logger.LogWarning("[Bot] {Failed} von {Total} Bots konnten nicht entfernt werden.", failed, removed + failed);
        }

        return (removed, failed);
    }

    /// <summary>
    /// /bot copy <BotName> <SpielerName> -> liest das aktuelle Outfit eines
    /// Spielers, der GERADE in der Lobby ist, aus und zieht es dem Bot an.
    /// </summary>
    public async Task<BotOperationResult> CopyOutfitToBotAsync(IGame game, string botName, IPlayerControl sourcePlayer)
    {
        var bots = GetBotList(game);
        var bot = bots.FirstOrDefault(b => b.Name.Equals(botName, StringComparison.OrdinalIgnoreCase));
        if (bot is null)
        {
            _logger.LogWarning("[Bot] Outfit-Kopie fehlgeschlagen - kein Bot namens '{Name}'.", botName);
            return BotOperationResult.NotFound;
        }

        var outfit = OutfitHelper.TryGetOutfit(sourcePlayer);
        if (outfit is null)
        {
            _logger.LogWarning(
                "[Bot] Outfit von {Source} konnte nicht gelesen werden (siehe OutfitHelper.TryGetOutfit).",
                sourcePlayer.PlayerInfo?.PlayerName);
            return BotOperationResult.OutfitUnavailable;
        }

        bot.ColorId = outfit.ColorId;
        bot.HatId = outfit.HatId;
        bot.SkinId = outfit.SkinId;
        bot.PetId = outfit.PetId;
        bot.VisorId = outfit.VisorId;

        if (bot.PlayerControl is not null)
        {
            // Ein fehlgeschlagener RPC wird nicht verschluckt: der Aufrufer soll
            // erfahren, dass das Outfit nur intern, nicht sichtbar gesetzt wurde.
            try
            {
                await OutfitHelper.ApplyOutfitAsync(bot.PlayerControl, outfit);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Bot] Outfit konnte nicht an Bot '{Bot}' gesendet werden.", botName);
                return BotOperationResult.Failed;
            }
        }

        _logger.LogInformation("[Bot] Outfit von {Source} auf Bot '{Bot}' kopiert.",
            sourcePlayer.PlayerInfo?.PlayerName, botName);
        return BotOperationResult.Success;
    }

    private List<FakePlayer> GetBotList(IGame game) =>
        _bots.GetOrAdd(game, static _ => new List<FakePlayer>());
}

/// <summary>Repraesentiert einen Fake-Spieler samt vollstaendig einstellbarer Kosmetik.</summary>
public class FakePlayer
{
    public required string Name { get; init; }
    public byte ColorId { get; set; }
    public int HatId { get; set; }
    public int SkinId { get; set; }
    public int PetId { get; set; }
    public int VisorId { get; set; }

    /// <summary>Wird gesetzt, sobald der Bot tatsaechlich als PlayerControl gespawnt wurde.</summary>
    public IPlayerControl? PlayerControl { get; set; }
}
