using System.Globalization;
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

    /// <summary>Grenzen fuer per Chat gesetzte Werte, damit Spieler den Server nicht ueber Extremwerte lahmlegen.</summary>
    private const int MinRoundTimeSeconds = 5;
    private const int MaxRoundTimeSeconds = 24 * 60 * 60;
    private const float MaxKillCooldownSeconds = 300f;
    private const int MaxPlayerNameLength = 32;

    public PluginCommands(ILogger logger, BotManager botManager)
    {
        _logger = logger;
        _botManager = botManager;
    }

    [Impostor.Api.Events.EventListener]
    public async Task OnPlayerChatCommand(IPlayerChatEvent e)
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
            {
                var clamped = Math.Clamp(seconds, MinRoundTimeSeconds, MaxRoundTimeSeconds);
                session.RoundTimeSeconds = clamped;
                await ReplyAsync(e, $"Rundenzeit auf {clamped} Sekunden gesetzt.");
                _logger.LogInformation("[Cmd] {Sender} setzt /roundtime {Seconds}", senderName, clamped);
                break;
            }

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
            case "killcd" when parts.Length == 2 && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var cooldown):
            {
                if (float.IsNaN(cooldown) || float.IsInfinity(cooldown))
                {
                    await ReplyAsync(e, "Kill-Cooldown muss eine endliche Zahl sein.");
                    break;
                }

                var clamped = Math.Clamp(cooldown, 0f, MaxKillCooldownSeconds);
                e.Game.Options.KillCooldown = clamped;
                session.BypassKillCooldown = clamped <= 0f;
                await ReplyAsync(e, $"Kill-Cooldown auf {clamped} Sekunden gesetzt.");
                _logger.LogInformation("[Cmd] {Sender} setzt /killcd {Cooldown}", senderName, clamped);
                break;
            }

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
                if (!TrySanitizeName(string.Join(" ", parts[1..]), out var newName))
                {
                    await ReplyAsync(e, $"Name muss 1-{MaxPlayerNameLength} druckbare Zeichen enthalten.");
                    break;
                }

                if (e.PlayerControl.PlayerInfo is null)
                {
                    break;
                }

                // Innersloth begrenzt Namen clientseitig auf 10 Zeichen und
                // prueft normalerweise auf Eindeutigkeit. Wir setzen den Namen
                // serverseitig direkt am PlayerInfo, wodurch diese Limits
                // umgangen werden (auch doppelte Namen sind moeglich).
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
                // Kein Besitz-Check (jeder Hut ist erlaubt), aber die ID muss im
                // gueltigen Bereich liegen - sonst wird eine unbekannte ID an alle
                // Clients broadcastet und kann sie zum Absturz bringen.
                if (!IsValidCosmeticId(hatId, CosmeticRandomizer.MaxHatId))
                {
                    await ReplyAsync(e, $"Hut-ID muss zwischen 0 und {CosmeticRandomizer.MaxHatId} liegen.");
                    break;
                }

                await e.PlayerControl.RpcSetHatAsync(hatId);
                await ReplyAsync(e, $"Hut ID {hatId} ausgeruestet!");
                _logger.LogInformation("[Cmd] {Sender} setzt /sethat {HatId}", senderName, hatId);
                break;

            // -----------------------------------------------------------
            // /setskin <ID> -> Setzt dir jeden beliebigen Skin auf.
            // -----------------------------------------------------------
            case "setskin" when parts.Length == 2 && int.TryParse(parts[1], out var skinId):
                if (!IsValidCosmeticId(skinId, CosmeticRandomizer.MaxSkinId))
                {
                    await ReplyAsync(e, $"Skin-ID muss zwischen 0 und {CosmeticRandomizer.MaxSkinId} liegen.");
                    break;
                }

                await e.PlayerControl.RpcSetSkinAsync(skinId);
                await ReplyAsync(e, $"Skin ID {skinId} ausgeruestet!");
                _logger.LogInformation("[Cmd] {Sender} setzt /setskin {SkinId}", senderName, skinId);
                break;

            // -----------------------------------------------------------
            // /setpet <ID> -> Gibt dir jedes beliebige Haustier.
            // -----------------------------------------------------------
            case "setpet" when parts.Length == 2 && int.TryParse(parts[1], out var petId):
                if (!IsValidCosmeticId(petId, CosmeticRandomizer.MaxPetId))
                {
                    await ReplyAsync(e, $"Pet-ID muss zwischen 0 und {CosmeticRandomizer.MaxPetId} liegen.");
                    break;
                }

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
                if (!IsValidCosmeticId(visorId, CosmeticRandomizer.MaxVisorId))
                {
                    await ReplyAsync(e, $"Visor-ID muss zwischen 0 und {CosmeticRandomizer.MaxVisorId} liegen.");
                    break;
                }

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
    /// Prueft, ob der Absender des Chat-Befehls der Host der Lobby ist. Verglichen
    /// wird die Client-ID der Verbindung mit der Host-ID des Spiels: PlayerId ist
    /// ein per Netcode gesetzter Lobby-Index und kann fehlen, wodurch ein Vergleich
    /// darauf (null == null) jedem Nicht-Host Host-Rechte geben wuerde.
    /// </summary>
    private static bool IsHost(IPlayerChatEvent e) =>
        e.ClientPlayer.Client.Id == e.Game.HostId;

    private static bool IsValidCosmeticId(int id, int maxId) => id >= 0 && id <= maxId;

    /// <summary>
    /// Erlaubt beliebige (auch doppelte) Namen, verhindert aber Steuerzeichen und
    /// uebermaessig lange Namen, die per RPC an alle Clients broadcastet werden.
    /// </summary>
    private static bool TrySanitizeName(string requested, out string name)
    {
        name = new string(requested.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return name.Length > 0 && name.Length <= MaxPlayerNameLength;
    }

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
            if (!TrySanitizeName(parts[2], out var name))
            {
                await ReplyAsync(e, $"Bot-Name muss 1-{MaxPlayerNameLength} druckbare Zeichen enthalten.");
                return;
            }

            if (parts.Length == 3)
            {
                var ok = await _botManager.AddBotWithRandomOutfitAsync(e.Game, name);
                await ReplyAsync(e, ok
                    ? $"Bot '{name}' mit zufaelliger Ausruestung hinzugefuegt."
                    : $"Bot '{name}' konnte nicht hinzugefuegt werden (siehe Server-Log).");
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

            if (colorId > CosmeticRandomizer.MaxColorId ||
                !IsValidCosmeticId(hatId, CosmeticRandomizer.MaxHatId) ||
                !IsValidCosmeticId(skinId, CosmeticRandomizer.MaxSkinId) ||
                !IsValidCosmeticId(petId, CosmeticRandomizer.MaxPetId) ||
                !IsValidCosmeticId(visorId, CosmeticRandomizer.MaxVisorId))
            {
                await ReplyAsync(e, "Mindestens eine Kosmetik-ID liegt ausserhalb des gueltigen Bereichs.");
                return;
            }

            var added = await _botManager.AddBotAsync(e.Game, name, colorId, hatId, skinId, petId, visorId);
            await ReplyAsync(e, added
                ? $"Bot '{name}' hinzugefuegt."
                : $"Bot '{name}' konnte nicht hinzugefuegt werden (siehe Server-Log).");
            return;
        }

        // /bot remove <Name>
        if (parts.Length == 3 && parts[1].Equals("remove", StringComparison.OrdinalIgnoreCase))
        {
            var ok = await _botManager.RemoveBotAsync(e.Game, parts[2]);
            await ReplyAsync(e, ok ? $"Bot '{parts[2]}' entfernt." : $"Bot '{parts[2]}' nicht gefunden.");
            return;
        }

        // /bot clear
        if (parts.Length == 2 && parts[1].Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            var removed = await _botManager.ClearBotsAsync(e.Game);
            await ReplyAsync(e, $"{removed} Bot(s) entfernt.");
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

            var ok = await _botManager.CopyOutfitToBotAsync(e.Game, botName, sourcePlayer);
            await ReplyAsync(e, ok
                ? $"Outfit von '{sourceName}' auf Bot '{botName}' uebertragen."
                : $"Bot '{botName}' nicht gefunden oder Outfit konnte nicht gelesen werden.");
            return;
        }

        await ReplyAsync(e, "Nutzung: /bot add|remove|clear|copy ...");
    }

    private static Task ReplyAsync(IPlayerChatEvent e, string text)
    {
        // BEISPIEL: Systemnachricht nur an den Absender senden.
        // return e.PlayerControl.SendChatToPlayerAsync($"[Plugin] {text}");
        return Task.CompletedTask;
    }
}
