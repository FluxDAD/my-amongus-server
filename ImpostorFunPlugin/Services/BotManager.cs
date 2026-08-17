using System.Collections.Concurrent;
using Impostor.Api.Games;
using Impostor.Api.Innersloth.Customization;
using ImpostorFunPlugin.GameModes;
using Microsoft.Extensions.Logging;

namespace ImpostorFunPlugin.Services;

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
    /// <summary>Obergrenze pro Lobby, damit /bot add den Server-Speicher nicht unbegrenzt fuellen kann.</summary>
    public const int MaxBotsPerGame = 15;

    private readonly ILogger<BotManager> _logger;
    private readonly ConcurrentDictionary<IGame, List<FakePlayer>> _bots = new();

    public BotManager(ILogger<BotManager> logger)
    {
        _logger = logger;
    }

    public async Task<bool> AddBotAsync(IGame game, string name, byte colorId, int hatId, int skinId, int petId, int visorId)
    {
        try
        {
            var bots = GetBotList(game);
            lock (bots)
            {
                if (bots.Count >= MaxBotsPerGame)
                {
                    _logger.LogWarning("[Bot] Limit von {Max} Bots pro Lobby erreicht.", MaxBotsPerGame);
                    return false;
                }

                if (bots.Any(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    _logger.LogWarning("[Bot] Ein Bot namens '{Name}' existiert bereits.", name);
                    return false;
                }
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

            lock (bots)
            {
                bots.Add(fakePlayer);
            }

            _logger.LogInformation(
                "[Bot] '{Name}' hinzugefuegt (Farbe {Color}, Hut {Hat}, Skin {Skin}, Pet {Pet}, Visor {Visor}).",
                name, colorId, hatId, skinId, petId, visorId);

            await Task.CompletedTask;
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Bot] Fehler beim Hinzufuegen von Bot '{Name}'.", name);
            return false;
        }
    }

    /// <summary>
    /// Vereinfachtes Spawnen: /bot add <n> ohne Ausruestungs-Zahlen ->
    /// zufaellige, aber gueltige Farbe/Hut/Skin/Pet/Visor auswaehlen.
    /// </summary>
    public Task<bool> AddBotWithRandomOutfitAsync(IGame game, string name)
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

    public async Task<bool> RemoveBotAsync(IGame game, string name)
    {
        var bots = GetBotList(game);
        FakePlayer? bot;
        lock (bots)
        {
            bot = bots.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        if (bot is null)
        {
            return false;
        }

        // --- HIER: tatsaechlichen Despawn ueber Impostor.Api ergaenzen -----
        // if (bot.PlayerControl is not null)
        // {
        //     await game.DespawnFakePlayerAsync(bot.PlayerControl);
        // }

        lock (bots)
        {
            bots.Remove(bot);
        }

        _logger.LogInformation("[Bot] '{Name}' entfernt.", name);
        await Task.CompletedTask;
        return true;
    }

    public async Task<int> ClearBotsAsync(IGame game)
    {
        var bots = GetBotList(game);
        List<FakePlayer> snapshot;
        lock (bots)
        {
            snapshot = bots.ToList();
        }

        foreach (var bot in snapshot)
        {
            await RemoveBotAsync(game, bot.Name);
        }

        return snapshot.Count;
    }

    /// <summary>
    /// Gibt den Bot-Zustand einer beendeten Lobby frei. Ohne diesen Aufruf
    /// wachsen Bot-Liste und IGame-Referenzen ueber die Server-Laufzeit unbegrenzt.
    /// </summary>
    public void RemoveGame(IGame game) => _bots.TryRemove(game, out _);

    /// <summary>
    /// /bot copy <BotName> <SpielerName> -> liest das aktuelle Outfit eines
    /// Spielers, der GERADE in der Lobby ist, aus und zieht es dem Bot an.
    /// </summary>
    public async Task<bool> CopyOutfitToBotAsync(IGame game, string botName, IPlayerControl sourcePlayer)
    {
        var bots = GetBotList(game);
        FakePlayer? bot;
        lock (bots)
        {
            bot = bots.FirstOrDefault(b => b.Name.Equals(botName, StringComparison.OrdinalIgnoreCase));
        }

        if (bot is null)
        {
            return false;
        }

        var outfit = OutfitHelper.TryGetOutfit(sourcePlayer);
        if (outfit is null)
        {
            return false;
        }

        bot.ColorId = outfit.ColorId;
        bot.HatId = outfit.HatId;
        bot.SkinId = outfit.SkinId;
        bot.PetId = outfit.PetId;
        bot.VisorId = outfit.VisorId;

        if (bot.PlayerControl is not null)
        {
            await OutfitHelper.ApplyOutfitAsync(bot.PlayerControl, outfit);
        }

        _logger.LogInformation("[Bot] Outfit von {Source} auf Bot '{Bot}' kopiert.",
            sourcePlayer.PlayerInfo?.PlayerName, botName);
        return true;
    }

    private List<FakePlayer> GetBotList(IGame game) => _bots.GetOrAdd(game, _ => new List<FakePlayer>());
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
