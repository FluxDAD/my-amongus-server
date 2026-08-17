using Impostor.Api.Games;
using Impostor.Api.Innersloth.Customization;
using ImpostorFunPlugin.Common;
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
    private readonly ILogger<BotManager> _logger;
    private readonly Dictionary<IGame, List<FakePlayer>> _bots = new();

    public BotManager(ILogger<BotManager> logger)
    {
        _logger = logger;
    }

    public async Task<bool> AddBotAsync(IGame game, string name, OutfitSnapshot outfit)
    {
        try
        {
            var bots = GetBotList(game);
            if (FindBot(bots, name) is not null)
            {
                _logger.LogWarning("[Bot] Ein Bot namens '{Name}' existiert bereits.", name);
                return false;
            }

            var fakePlayer = new FakePlayer
            {
                Name = name,
                Outfit = outfit,
            };

            // --- HIER: tatsaechlichen Spawn ueber Impostor.Api ergaenzen -----
            // Beispiel-Skizze (Methoden-/Klassennamen an deine Api-Version anpassen):
            //
            // var clientId = game.AllocateFreeClientId();
            // var playerControl = await game.SpawnFakePlayerAsync(clientId, name);
            // await OutfitHelper.ApplyOutfitAsync(playerControl, outfit);
            // fakePlayer.PlayerControl = playerControl;

            bots.Add(fakePlayer);
            _logger.LogInformation(
                "[Bot] '{Name}' hinzugefuegt (Farbe {Color}, Hut {Hat}, Skin {Skin}, Pet {Pet}, Visor {Visor}).",
                name, outfit.ColorId, outfit.HatId, outfit.SkinId, outfit.PetId, outfit.VisorId);

            await Task.CompletedTask;
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Bot] Fehler beim Hinzufuegen von Bot '{Name}'.", name);
            return false;
        }
    }

    public async Task<bool> RemoveBotAsync(IGame game, string name)
    {
        var bots = GetBotList(game);
        var bot = FindBot(bots, name);
        if (bot is null)
        {
            return false;
        }

        // --- HIER: tatsaechlichen Despawn ueber Impostor.Api ergaenzen -----
        // if (bot.PlayerControl is not null)
        // {
        //     await game.DespawnFakePlayerAsync(bot.PlayerControl);
        // }

        bots.Remove(bot);
        _logger.LogInformation("[Bot] '{Name}' entfernt.", name);
        await Task.CompletedTask;
        return true;
    }

    public async Task<int> ClearBotsAsync(IGame game)
    {
        var bots = GetBotList(game);
        var count = bots.Count;

        foreach (var bot in bots.ToList())
        {
            await RemoveBotAsync(game, bot.Name);
        }

        return count;
    }

    /// <summary>
    /// /bot copy <BotName> <SpielerName> -> zieht dem Bot das Outfit an, das
    /// von einem Spieler in der Lobby ausgelesen wurde.
    /// </summary>
    public async Task<bool> CopyOutfitToBotAsync(IGame game, string botName, OutfitSnapshot outfit)
    {
        var bot = FindBot(GetBotList(game), botName);
        if (bot is null)
        {
            return false;
        }

        bot.Outfit = outfit;

        if (bot.PlayerControl is not null)
        {
            await OutfitHelper.ApplyOutfitAsync(bot.PlayerControl, outfit);
        }

        _logger.LogInformation("[Bot] Outfit auf Bot '{Bot}' kopiert.", botName);
        return true;
    }

    private List<FakePlayer> GetBotList(IGame game) => _bots.GetOrAdd(game, _ => new List<FakePlayer>());

    private static FakePlayer? FindBot(List<FakePlayer> bots, string name) =>
        bots.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Repraesentiert einen Fake-Spieler samt vollstaendig einstellbarer Kosmetik.</summary>
public class FakePlayer
{
    public required string Name { get; init; }
    public required OutfitSnapshot Outfit { get; set; }

    /// <summary>Wird gesetzt, sobald der Bot tatsaechlich als PlayerControl gespawnt wurde.</summary>
    public IPlayerControl? PlayerControl { get; set; }
}
