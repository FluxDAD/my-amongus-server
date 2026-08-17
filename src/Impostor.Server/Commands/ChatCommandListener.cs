using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Impostor.Api.Config;
using Impostor.Api.Events;
using Impostor.Api.Events.Player;
using Impostor.Api.Innersloth.Customization;
using Impostor.Api.Net;
using Impostor.Api.Net.Inner.Objects;
using Impostor.Server.Net.Bots;
using Impostor.Server.Net.State;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Impostor.Server.Commands
{
    /// <summary>
    /// Handles the chat commands that control the server side bots and cosmetics.
    /// </summary>
    internal sealed class ChatCommandListener : IEventListener
    {
        private readonly ILogger<ChatCommandListener> _logger;
        private readonly BotManager _botManager;
        private readonly MemeServerConfig _config;

        public ChatCommandListener(ILogger<ChatCommandListener> logger, BotManager botManager, IOptions<MemeServerConfig> config)
        {
            _logger = logger;
            _botManager = botManager;
            _config = config.Value;
        }

        [EventListener]
        public void OnPlayerChat(IPlayerChatEvent e)
        {
            if (!_config.ChatCommands || !e.Message.StartsWith('/'))
            {
                return;
            }

            e.IsCancelled = true;

            var game = (Game)e.Game;
            var sender = e.PlayerControl;
            var parts = Split(e.Message);

            if (parts.Count == 0)
            {
                return;
            }

            var command = parts[0].ToLowerInvariant();
            var args = parts.Skip(1).ToList();
            var isHost = e.ClientPlayer.IsHost;

            _ = Task.Run(async () =>
            {
                try
                {
                    if (!_config.AllowCommandsFromEveryone && !isHost)
                    {
                        await ReplyAsync(sender, "Only the lobby host can use commands.");
                        return;
                    }

                    await ExecuteAsync(game, sender, command, args);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Command {Command} failed", command);
                    await ReplyAsync(sender, "That command failed, check the server log.");
                }
            });
        }

        private static List<string> Split(string message)
        {
            return message[1..]
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
        }

        private static async ValueTask ReplyAsync(IInnerPlayerControl sender, string message)
        {
            await sender.SendChatToPlayerAsync(message, sender);
        }

        private async ValueTask ExecuteAsync(Game game, IInnerPlayerControl sender, string command, List<string> args)
        {
            switch (command)
            {
                case "help":
                case "commands":
                    await ReplyAsync(sender, "/spawn-bot [name] | /bot-list | /bot-say <bot|all> <message> | /bot-dress <bot|all> <hat|skin|pet|visor|nameplate> <id|random> | /bot-remove <bot|all> | /dress-me <category> <id|random> | /cosmetics <category> [search]");
                    break;

                case "spawn-bot":
                    await ReplyAsync(sender, await _botManager.SpawnAsync(game, args.Count > 0 ? args[0] : null));
                    break;

                case "bot-list":
                {
                    var bots = _botManager.GetBots(game);

                    var names = bots.Count == 0
                        ? "There are no bots in this lobby."
                        : "Bots: " + string.Join(", ", bots.Select(BotManager.GetName));

                    await ReplyAsync(sender, names);
                    break;
                }

                case "bot-say":
                {
                    if (args.Count < 2)
                    {
                        await ReplyAsync(sender, "Usage: /bot-say <bot|all> <message>");
                        return;
                    }

                    var message = string.Join(' ', args.Skip(1));

                    foreach (var bot in await ResolveAsync(game, sender, args[0]))
                    {
                        if (bot.Character != null)
                        {
                            await bot.Character.SendChatAsync(message);
                        }
                    }

                    break;
                }

                case "bot-dress":
                {
                    if (args.Count < 3)
                    {
                        await ReplyAsync(sender, "Usage: /bot-dress <bot|all> <hat|skin|pet|visor|nameplate> <id|random>");
                        return;
                    }

                    foreach (var bot in await ResolveAsync(game, sender, args[0]))
                    {
                        await ReplyAsync(sender, await BotManager.DressAsync(bot, args[1], string.Join(' ', args.Skip(2))));
                    }

                    break;
                }

                case "bot-remove":
                {
                    if (args.Count < 1)
                    {
                        await ReplyAsync(sender, "Usage: /bot-remove <bot|all>");
                        return;
                    }

                    var bots = await ResolveAsync(game, sender, args[0]);

                    foreach (var bot in bots)
                    {
                        await _botManager.RemoveAsync(game, bot);
                    }

                    if (bots.Count > 0)
                    {
                        await ReplyAsync(sender, $"Removed {bots.Count} bot(s).");
                    }

                    break;
                }

                case "dress-me":
                {
                    if (!_config.UnlockAllCosmetics)
                    {
                        await ReplyAsync(sender, "Cosmetic unlocking is disabled on this server.");
                        return;
                    }

                    if (args.Count < 2)
                    {
                        await ReplyAsync(sender, "Usage: /dress-me <hat|skin|pet|visor|nameplate> <id|random>");
                        return;
                    }

                    var player = game.GetClientPlayer(sender.OwnerId);

                    if (player != null)
                    {
                        await ReplyAsync(sender, await BotManager.DressAsync(player, args[0], string.Join(' ', args.Skip(1))));
                    }

                    break;
                }

                case "cosmetics":
                {
                    if (args.Count < 1 || !CosmeticCatalog.TryGetCategory(args[0], out var cosmetics))
                    {
                        await ReplyAsync(sender, "Usage: /cosmetics <hat|skin|pet|visor|nameplate> [search]");
                        return;
                    }

                    var search = args.Count > 1 ? string.Join(' ', args.Skip(1)) : string.Empty;
                    var matches = cosmetics
                        .Where(id => id.Contains(search, StringComparison.OrdinalIgnoreCase))
                        .Take(15)
                        .ToList();

                    var reply = matches.Count == 0
                        ? $"No {args[0]} matches '{search}'."
                        : $"{cosmetics.Length} unlocked, showing: {string.Join(", ", matches)}";

                    await ReplyAsync(sender, reply);
                    break;
                }

                default:
                    await ReplyAsync(sender, $"Unknown command '/{command}', try /help.");
                    break;
            }
        }

        private async ValueTask<List<IClientPlayer>> ResolveAsync(Game game, IInnerPlayerControl sender, string selector)
        {
            if (string.Equals(selector, "all", StringComparison.OrdinalIgnoreCase))
            {
                return _botManager.GetBots(game).ToList();
            }

            var bot = _botManager.FindBot(game, selector);

            if (bot == null)
            {
                await ReplyAsync(sender, $"No bot named '{selector}', use /bot-list.");
                return new List<IClientPlayer>();
            }

            return new List<IClientPlayer> { bot };
        }
    }
}
