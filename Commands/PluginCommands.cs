using Impostor.Api.Events.Player;
using Impostor.Api.Innersloth.Customization;
using ImpostorFunPlugin.GameModes;
using ImpostorFunPlugin.Services;
using Microsoft.Extensions.Logging;

namespace ImpostorFunPlugin.Commands;

/// <summary>
/// Sehr einfacher Chat-Befehls-Router. Impostor.Server bietet zwar ein
/// eigenes Command-System (ICommand + [Command("name")]) fuer die Server-
/// Konsole; fuer In-Game-Chat-Befehle (vom Spieler per Chat getippt, z.B.
/// "/roundtime 300") ist es meist einfacher, den PlayerChatEvent selbst
/// auszuwerten - genau das passiert hier.
///
/// Registriere diese Klasse zusaetzlich als EventListener in Plugin.cs:
///   _pluginRegistration.RegisterEventListener(new PluginCommands(_logger, botManager));
/// </summary>
public class PluginCommands
{
    private readonly ILogger _logger;
    private readonly BotManager _botManager;

    /// <summary>
    /// Befehle, die NUR vom Host der Lobby ausgefuehrt werden duerfen.
    /// Kosmetik-Befehle wie /sethat, /setskin, /setpet, /setvisor sind
    /// absichtlich NICHT enthalten - die darf sich jeder Spieler selbst geben.
    /// </summary>
    private static readonly HashSet<string> HostOnlyCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "mode", "roundtime", "impostor", "killcd", "bot", "unlockall", "copy", "name",
    };

    public PluginCommands(ILogger logger, BotManager botManager)
    {
        _logger = logger;
        _botManager = botManager;
    }

    [Impostor.Api.Events.EventListener]
    public async Task OnPlayerChatCommand(IPlayerChatEvent e)
    {
        try
        {
            await ExecuteCommandAsync(e);
        }
        catch (OperationCanceledException)
        {
            // Server/Lobby wird gerade beendet - Befehl bewusst verwerfen.
            _logger.LogDebug("[Cmd] Befehl '{Message}' wurde durch Abbruch beendet.", e.Message);
        }
        catch (Exception ex)
        {
            // Ohne dieses Netz landet die Ausnahme im Event-Pipeline-Dispatcher
            // von Impostor.Server: der Spieler bekommt keine Rueckmeldung und je
            // nach Version wird die restliche Listener-Kette uebersprungen.
            _logger.LogError(
                ex,
                "[Cmd] Befehl '{Message}' von {Sender} ist fehlgeschlagen.",
                e.Message,
                e.PlayerControl.PlayerInfo?.PlayerName);

            await TryReplyAsync(e, "Der Befehl konnte nicht ausgefuehrt werden (siehe Server-Log).");
        }
    }

    private async Task ExecuteCommandAsync(IPlayerChatEvent e)
    {
        var message = e.Message.Trim();
        if (!message.StartsWith('/'))
        {
            return; // Kein Befehl -> normale Chat-Nachricht durchlassen.
        }

        // Befehl aus der Chat-Anzeige entfernen, damit "/roundtime 300" nicht
        // als normale Nachricht an alle Spieler sichtbar wird.
        e.IsCancelled = true;

        var parts = message[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return;
        }

        var commandName = parts[0].ToLowerInvariant();

        // -----------------------------------------------------------------
        // 1) HOST-ONLY BERECHTIGUNG
        // -----------------------------------------------------------------
        if (HostOnlyCommands.Contains(commandName) && !IsHost(e))
        {
            await ReplyAsync(e, "Nur der Host darf Server-Befehle ausführen!");
            _logger.LogInformation(
                "[Cmd] {Sender} hat versucht, den Host-Only-Befehl /{Command} auszufuehren.",
                e.PlayerControl.PlayerInfo?.PlayerName, commandName);
            return;
        }

        var session = GameModeListener.Manager.GetOrCreateSession(e.Game);
        var senderName = e.PlayerControl.PlayerInfo?.PlayerName ?? "Unbekannt";

        switch (commandName)
        {
            // -----------------------------------------------------------
            // /roundtime <Sekunden> -> Rundendauer festlegen.
            // -----------------------------------------------------------
            case "roundtime" when parts.Length == 2 && int.TryParse(parts[1], out var seconds):
                session.RoundTimeSeconds = seconds;
                await ReplyAsync(e, $"Rundenzeit auf {seconds} Sekunden gesetzt.");
                _logger.LogInformation("[Cmd] {Sender} setzt /roundtime {Seconds}", senderName, seconds);
                break;

            // -----------------------------------------------------------
            // /impostor <Anzahl> -> Anzahl der Impostoren festlegen.
            // -----------------------------------------------------------
            case "impostor" when parts.Length == 2 && int.TryParse(parts[1], out var count):
                session.ImpostorCountOverride = Math.Clamp(count, 1, 15);
                await ReplyAsync(e, $"Impostor-Anzahl auf {session.ImpostorCountOverride} gesetzt (gilt ab naechstem Rundenstart).");
                _logger.LogInformation("[Cmd] {Sender} setzt /impostor {Count}", senderName, count);
                break;

            // -----------------------------------------------------------
            // /killcd <Sekunden> -> Kill-Cooldown setzen bzw. bypassen (0 = kein Cooldown).
            // -----------------------------------------------------------
            case "killcd" when parts.Length == 2 && float.TryParse(parts[1], out var cooldown):
                e.Game.Options.KillCooldown = cooldown;
                session.BypassKillCooldown = cooldown <= 0f;
                await ReplyAsync(e, $"Kill-Cooldown auf {cooldown} Sekunden gesetzt.");
                _logger.LogInformation("[Cmd] {Sender} setzt /killcd {Cooldown}", senderName, cooldown);
                break;

            // -----------------------------------------------------------
            // /mode <classic|sns|potato|infection> -> Spielmodus waehlen.
            // -----------------------------------------------------------
            case "mode" when parts.Length == 2:
                if (Enum.TryParse<GameMode>(MapModeAlias(parts[1]), true, out var mode))
                {
                    session.Mode = mode;
                    await ReplyAsync(e, $"Spielmodus auf {mode} gesetzt.");
                }
                else
                {
                    await ReplyAsync(e, "Unbekannter Modus. Verfuegbar: classic, sns, potato, infection");
                }
                break;

            // -----------------------------------------------------------
            // /unlockall -> Schaltet dem Absender alle Huete/Skins/Pets/Visoren frei.
            // Passiert normalerweise schon automatisch beim Betreten (siehe
            // GameModeListener.OnPlayerJoinedGame) - dieser Befehl ist fuer
            // den manuellen Fall bzw. zum erneuten Anwenden gedacht.
            // -----------------------------------------------------------
            case "unlockall" when parts.Length == 1:
                await UnlockAllHelper.ApplyAsync(e.PlayerControl);
                await ReplyAsync(e, "Alle Kosmetik-Items wurden freigeschaltet!");
                _logger.LogInformation("[Cmd] {Sender} nutzt /unlockall", senderName);
                break;

            // -----------------------------------------------------------
            // /bot add|remove|clear|copy ...
            // -----------------------------------------------------------
            case "bot":
                await HandleBotCommandAsync(e, parts);
                break;

            // -----------------------------------------------------------
            // /copy <SpielerName> -> Outfit eines Spielers aus der Lobby uebernehmen.
            // -----------------------------------------------------------
            case "copy" when parts.Length == 2:
            {
                var sourcePlayer = FindPlayerInLobby(e, parts[1]);
                if (sourcePlayer is null)
                {
                    await ReplyAsync(e, $"Spieler '{parts[1]}' ist nicht in der Lobby.");
                    break;
                }

                var outfit = OutfitHelper.TryGetOutfit(sourcePlayer);
                if (outfit is null)
                {
                    await ReplyAsync(e, $"Konnte das Outfit von '{parts[1]}' nicht auslesen.");
                    break;
                }

                await OutfitHelper.ApplyOutfitAsync(e.PlayerControl, outfit);
                await ReplyAsync(e, $"Outfit von '{parts[1]}' uebernommen!");
                _logger.LogInformation("[Cmd] {Sender} kopiert Outfit von {Source}", senderName, parts[1]);
                break;
            }

            // -----------------------------------------------------------
            // /name <GewuenschterName> -> Aendert deinen Namen (auch doppelte Namen erlaubt!)
            // -----------------------------------------------------------
            case "name" when parts.Length >= 2:
            {
                var newName = string.Join(" ", parts[1..]);

                if (e.PlayerControl.PlayerInfo is null)
                {
                    await ReplyAsync(e, "Dein Spieler ist noch nicht vollstaendig geladen - versuche es erneut.");
                    _logger.LogWarning("[Cmd] /name von {Sender} ohne PlayerInfo abgebrochen.", senderName);
                    break;
                }

                // Innersloth begrenzt Namen clientseitig auf 10 Zeichen und
                // prueft normalerweise auf Eindeutigkeit. Wir setzen den Namen
                // serverseitig direkt am PlayerInfo, wodurch diese Limits
                // umgangen werden (auch doppelte/laengere Namen sind moeglich -
                // clientseitig kann es je nach Innersloth-Version trotzdem zu
                // visuellen Abschneide-Effekten kommen, das ist rein UI-seitig).
                e.PlayerControl.PlayerInfo.PlayerName = newName;

                // Signal an alle Clients broadcasten, damit der neue Name
                // synchron angezeigt wird. RpcSetNameAsync ist eine Platzhalter-
                // Bezeichnung - pruefe den exakten Methodennamen in deiner
                // Impostor.Api-Version (z.B. koennte er RpcSetNameAsync,
                // SetNameAsync oder SendSetNameAsync heissen).
                await e.PlayerControl.RpcSetNameAsync(newName);

                await ReplyAsync(e, $"Dein Name wurde zu '{newName}' geaendert!");
                _logger.LogInformation("[Cmd] {Sender} setzt /name '{NewName}'", senderName, newName);
                break;
            }

            // -----------------------------------------------------------
            // /sethat <ID> -> Setzt dir jeden beliebigen Hut auf.
            // -----------------------------------------------------------
            case "sethat" when parts.Length == 2 && int.TryParse(parts[1], out var hatId):
                // Kein serverseitiges Whitelisting der Hut-ID -> es lassen sich
                // auch Huete setzen, die der Spieler nie freigeschaltet hat.
                await e.PlayerControl.RpcSetHatAsync(hatId);
                await ReplyAsync(e, $"Hut ID {hatId} ausgeruestet!");
                _logger.LogInformation("[Cmd] {Sender} setzt /sethat {HatId}", senderName, hatId);
                break;

            // -----------------------------------------------------------
            // /setskin <ID> -> Setzt dir jeden beliebigen Skin auf.
            // -----------------------------------------------------------
            case "setskin" when parts.Length == 2 && int.TryParse(parts[1], out var skinId):
                await e.PlayerControl.RpcSetSkinAsync(skinId);
                await ReplyAsync(e, $"Skin ID {skinId} ausgeruestet!");
                _logger.LogInformation("[Cmd] {Sender} setzt /setskin {SkinId}", senderName, skinId);
                break;

            // -----------------------------------------------------------
            // /setpet <ID> -> Gibt dir jedes beliebige Haustier.
            // -----------------------------------------------------------
            case "setpet" when parts.Length == 2 && int.TryParse(parts[1], out var petId):
                await e.PlayerControl.RpcSetPetAsync(petId);
                await ReplyAsync(e, $"Pet ID {petId} ausgeruestet!");
                _logger.LogInformation("[Cmd] {Sender} setzt /setpet {PetId}", senderName, petId);
                break;

            // -----------------------------------------------------------
            // /setvisor <ID> -> Setzt dir jeden beliebigen Visor auf.
            // Ergaenzt, damit sich auch der Host vollstaendig (inkl. Visor)
            // einkleiden kann, bevor er das Outfit per /bot copy an einen
            // Bot weitergibt.
            // -----------------------------------------------------------
            case "setvisor" when parts.Length == 2 && int.TryParse(parts[1], out var visorId):
                await e.PlayerControl.RpcSetVisorAsync(visorId);
                await ReplyAsync(e, $"Visor ID {visorId} ausgeruestet!");
                _logger.LogInformation("[Cmd] {Sender} setzt /setvisor {VisorId}", senderName, visorId);
                break;

            default:
                await ReplyAsync(e, "Unbekannter Befehl.");
                break;
        }
    }

    /// <summary>
    /// Prueft, ob der Absender des Chat-Befehls der Host der Lobby ist.
    /// HINWEIS: Je nach Impostor.Api-Version heisst die Host-Kennung z.B.
    /// e.Game.HostId, e.Game.Host.Client.Id oder e.ClientPlayer.IsHost.
    /// Passe den Vergleich ggf. an deine Version an.
    /// </summary>
    private static bool IsHost(IPlayerChatEvent e) =>
        e.PlayerControl.PlayerInfo?.PlayerId == e.Game.Host?.Character?.PlayerInfo?.PlayerId;

    private static string MapModeAlias(string alias) => alias.ToLowerInvariant() switch
    {
        "sns" => nameof(GameMode.ClassicSns),
        "potato" or "hotpotato" => nameof(GameMode.HotPotato),
        "infection" or "zombie" => nameof(GameMode.Infection),
        _ => nameof(GameMode.Classic),
    };

    /// <summary>
    /// Sucht einen Spieler anhand seines aktuellen Anzeigenamens, der GERADE
    /// in der Lobby (also im selben IGame) verbunden ist. Gibt null zurueck,
    /// wenn niemand mit diesem Namen gefunden wird.
    /// </summary>
    private static IPlayerControl? FindPlayerInLobby(IPlayerChatEvent e, string name) =>
        e.Game.Players
            .Select(p => p.Character)
            .FirstOrDefault(c => c?.PlayerInfo?.PlayerName?.Equals(name, StringComparison.OrdinalIgnoreCase) == true);

    // =====================================================================
    // 6) FAKE-SPIELER / BOTS
    // =====================================================================

    private async Task HandleBotCommandAsync(IPlayerChatEvent e, string[] parts)
    {
        // /bot add <Name> [<FarbeID> <HutID> <SkinID> <PetID> <VisorID>]
        // Werden keine Zahlen angegeben, wird komplett zufaellig ausgeruestet.
        if (parts.Length >= 3 && parts[1].Equals("add", StringComparison.OrdinalIgnoreCase))
        {
            var name = parts[2];

            if (parts.Length == 3)
            {
                var randomResult = await _botManager.AddBotWithRandomOutfitAsync(e.Game, name);
                await ReplyAsync(e, randomResult == BotOperationResult.Success
                    ? $"Bot '{name}' mit zufaelliger Ausruestung hinzugefuegt."
                    : DescribeFailure(randomResult, name));
                return;
            }

            if (parts.Length != 8)
            {
                await ReplyAsync(e, "Nutzung: /bot add <Name> [<FarbeID> <HutID> <SkinID> <PetID> <VisorID>]");
                return;
            }

            if (!byte.TryParse(parts[3], out var colorId) ||
                !int.TryParse(parts[4], out var hatId) ||
                !int.TryParse(parts[5], out var skinId) ||
                !int.TryParse(parts[6], out var petId) ||
                !int.TryParse(parts[7], out var visorId))
            {
                await ReplyAsync(e, "Farbe/Hut/Skin/Pet/Visor muessen Zahlen sein.");
                return;
            }

            var added = await _botManager.AddBotAsync(e.Game, name, colorId, hatId, skinId, petId, visorId);
            await ReplyAsync(e, added == BotOperationResult.Success
                ? $"Bot '{name}' hinzugefuegt."
                : DescribeFailure(added, name));
            return;
        }

        // /bot remove <Name>
        if (parts.Length == 3 && parts[1].Equals("remove", StringComparison.OrdinalIgnoreCase))
        {
            var removeResult = await _botManager.RemoveBotAsync(e.Game, parts[2]);
            await ReplyAsync(e, removeResult == BotOperationResult.Success
                ? $"Bot '{parts[2]}' entfernt."
                : DescribeFailure(removeResult, parts[2]));
            return;
        }

        // /bot clear
        if (parts.Length == 2 && parts[1].Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            var (removed, failed) = await _botManager.ClearBotsAsync(e.Game);
            await ReplyAsync(e, failed == 0
                ? $"{removed} Bot(s) entfernt."
                : $"{removed} Bot(s) entfernt, {failed} konnten nicht entfernt werden (siehe Server-Log).");
            return;
        }

        // /bot copy <BotName> <SpielerName> -> Outfit eines Lobby-Spielers auf den Bot uebertragen.
        if (parts.Length == 4 && parts[1].Equals("copy", StringComparison.OrdinalIgnoreCase))
        {
            var botName = parts[2];
            var sourceName = parts[3];

            var sourcePlayer = FindPlayerInLobby(e, sourceName);
            if (sourcePlayer is null)
            {
                await ReplyAsync(e, $"Spieler '{sourceName}' ist nicht in der Lobby.");
                return;
            }

            var copyResult = await _botManager.CopyOutfitToBotAsync(e.Game, botName, sourcePlayer);
            await ReplyAsync(e, copyResult == BotOperationResult.Success
                ? $"Outfit von '{sourceName}' auf Bot '{botName}' uebertragen."
                : DescribeFailure(copyResult, botName));
            return;
        }

        await ReplyAsync(e, "Nutzung: /bot add|remove|clear|copy ...");
    }

    /// <summary>Uebersetzt ein Bot-Ergebnis in eine Meldung, die den Grund benennt.</summary>
    private static string DescribeFailure(BotOperationResult result, string name) => result switch
    {
        BotOperationResult.AlreadyExists => $"Es gibt bereits einen Bot namens '{name}'.",
        BotOperationResult.NotFound => $"Bot '{name}' nicht gefunden.",
        BotOperationResult.OutfitUnavailable => "Das Outfit des Spielers konnte nicht gelesen werden (OutfitHelper.TryGetOutfit ist noch ein Platzhalter).",
        _ => $"Aktion fuer Bot '{name}' fehlgeschlagen (siehe Server-Log).",
    };

    private Task ReplyAsync(IPlayerChatEvent e, string text)
    {
        // BEISPIEL: Systemnachricht nur an den Absender senden.
        // return e.PlayerControl.SendChatToPlayerAsync($"[Plugin] {text}");
        //
        // Solange der Versand ein Platzhalter ist, wuerde jede Rueckmeldung -
        // inklusive Fehlermeldungen - komplett verschwinden. Deshalb wird sie
        // bis dahin zumindest geloggt, damit Fehler nachvollziehbar bleiben.
        _logger.LogInformation(
            "[Cmd] Antwort an {Player}: {Text}",
            e.PlayerControl.PlayerInfo?.PlayerName,
            text);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Antwort im Fehlerpfad: schlaegt auch der Versand fehl, darf das den
    /// urspruenglichen Fehler nicht verdecken.
    /// </summary>
    private async Task TryReplyAsync(IPlayerChatEvent e, string text)
    {
        try
        {
            await ReplyAsync(e, text);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Cmd] Fehlermeldung konnte nicht an den Spieler gesendet werden.");
        }
    }
}
