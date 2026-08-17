using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Impostor.Api.Config;
using Impostor.Api.Games;
using Impostor.Api.Innersloth;
using Impostor.Api.Innersloth.Customization;
using Impostor.Api.Net;
using Impostor.Api.Net.Inner.Objects;
using Impostor.Server.Net.Manager;
using Impostor.Server.Net.State;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Impostor.Server.Net.Bots
{
    /// <summary>
    /// Creates and controls the mock players that can be spawned with chat commands.
    /// </summary>
    internal sealed class BotManager
    {
        private static readonly ImmutableArray<string> Names = ImmutableArray.Create(new[]
        {
            "Shrek", "Stonks", "Cheems", "Doge", "Gigachad", "Rickroll", "Sussy", "Amogus",
            "Skibidi", "Rizzler", "Keanu", "TheRock", "Beyonce", "Ronaldo", "Messi", "Elon",
        });

        private readonly ILogger<BotManager> _logger;
        private readonly ClientManager _clientManager;
        private readonly MemeServerConfig _config;

        public BotManager(ILogger<BotManager> logger, ClientManager clientManager, IOptions<MemeServerConfig> config)
        {
            _logger = logger;
            _clientManager = clientManager;
            _config = config.Value;
        }

        public static string GetName(IClientPlayer player)
        {
            return player.Character?.PlayerInfo?.CurrentOutfit.PlayerName ?? player.Client.Name;
        }

        public static async ValueTask<string> DressAsync(IClientPlayer bot, string category, string cosmetic)
        {
            var character = bot.Character;

            if (character == null)
            {
                return "That bot is not spawned yet.";
            }

            if (!CosmeticCatalog.TryGetCategory(category, out var cosmetics))
            {
                return $"Unknown category '{category}', use hat, skin, pet, visor or nameplate.";
            }

            var id = string.Equals(cosmetic, "random", StringComparison.OrdinalIgnoreCase)
                ? CosmeticCatalog.Random(cosmetics)
                : CosmeticCatalog.Find(cosmetics, cosmetic);

            if (id == null)
            {
                return $"Could not find '{cosmetic}' in {category}.";
            }

            switch (category.ToLowerInvariant())
            {
                case "hat":
                case "hats":
                    await character.SetHatAsync(id);
                    break;
                case "skin":
                case "skins":
                    await character.SetSkinAsync(id);
                    break;
                case "pet":
                case "pets":
                    await character.SetPetAsync(id);
                    break;
                case "visor":
                case "visors":
                    await character.SetVisorAsync(id);
                    break;
                default:
                    await character.SetNamePlateAsync(id);
                    break;
            }

            return $"{GetName(bot)} is now wearing {id}.";
        }

        public IReadOnlyList<IClientPlayer> GetBots(IGame game)
        {
            return game.Players.Where(player => player.Client is BotClient).ToList();
        }

        public IClientPlayer? FindBot(IGame game, string name)
        {
            var bots = GetBots(game);

            return bots.FirstOrDefault(bot => string.Equals(GetName(bot), name, StringComparison.OrdinalIgnoreCase))
                   ?? bots.FirstOrDefault(bot => GetName(bot).StartsWith(name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Spawns a bot in the given game.
        /// </summary>
        /// <param name="game">The game to spawn the bot in.</param>
        /// <param name="name">The name of the bot, a random meme name is used when omitted.</param>
        /// <returns>The message that should be shown to the player that requested the bot.</returns>
        public async ValueTask<string> SpawnAsync(Game game, string? name)
        {
            if (game.GameState != GameStates.NotStarted)
            {
                return "Bots can only be added while in the lobby.";
            }

            if (game.Host?.Character == null)
            {
                return "The host is not ready yet, try again in a moment.";
            }

            if (game.IsHostAuthoritive)
            {
                return "Bots are not supported when the host uses client authority.";
            }

            if (GetBots(game).Count >= _config.MaxBotsPerLobby)
            {
                return $"This lobby already has the maximum of {_config.MaxBotsPerLobby} bots.";
            }

            if (game.PlayerCount >= game.Options.MaxPlayers)
            {
                return "The lobby is full, there is no room for a bot.";
            }

            name = SanitizeName(name) ?? PickName(game);

            var client = new BotClient(name, game.Host.Client.GameVersion);
            _clientManager.RegisterBot(client);

            var result = await game.AddClientAsync(client);

            if (!result.IsSuccess || client.Player == null)
            {
                _clientManager.Remove(client);
                return $"Failed to add the bot: {result.Error}.";
            }

            await game.BotEnterSceneAsync(client.Player);

            var character = await WaitForCharacterAsync(client);

            if (character == null)
            {
                await RemoveAsync(game, client.Player);
                return "The host did not spawn the bot in time, try again.";
            }

            await character.SetNameAsync(name);

            var color = FreeColor(game, character);

            if (color.HasValue)
            {
                await character.SetColorAsync(color.Value);
            }

            _logger.LogInformation("{Code} - Spawned bot {Name} ({ClientId}).", game.Code, name, client.Id);

            return $"Spawned bot {name}.";
        }

        public async ValueTask RemoveAsync(Game game, IClientPlayer bot)
        {
            await game.HandleKickPlayer(bot.Client.Id, false);
            _clientManager.Remove(bot.Client);
        }

        public async ValueTask<int> RemoveAllAsync(Game game)
        {
            var bots = GetBots(game);

            foreach (var bot in bots)
            {
                await RemoveAsync(game, bot);
            }

            return bots.Count;
        }

        private static string? SanitizeName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            name = name.Trim();

            return name.Length > 10 ? name.Substring(0, 10) : name;
        }

        private static ColorType? FreeColor(Game game, IInnerPlayerControl character)
        {
            var colors = Enum.GetValues<ColorType>()
                .Where(color => !game.IsColorUsed(color, character))
                .ToList();

            if (colors.Count == 0)
            {
                return null;
            }

            return colors[Random.Shared.Next(colors.Count)];
        }

        private static async ValueTask<IInnerPlayerControl?> WaitForCharacterAsync(BotClient client)
        {
            for (var i = 0; i < 50; i++)
            {
                var character = client.Player?.Character;

                if (character?.PlayerInfo != null)
                {
                    return character;
                }

                await Task.Delay(100);
            }

            return null;
        }

        private string PickName(IGame game)
        {
            var used = game.Players
                .Select(GetName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var available = Names.Where(name => !used.Contains(name)).ToList();

            if (available.Count == 0)
            {
                return "Bot" + Random.Shared.Next(1000, 9999);
            }

            return available[Random.Shared.Next(available.Count)];
        }
    }
}
