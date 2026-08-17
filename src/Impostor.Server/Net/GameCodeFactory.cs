using System;
using System.Collections.Generic;
using System.Linq;
using Impostor.Api.Config;
using Impostor.Api.Games;
using Impostor.Api.Games.Managers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Impostor.Server.Net
{
    public class GameCodeFactory : IGameCodeFactory
    {
        private readonly MemeServerConfig _config;
        private readonly IServiceProvider _serviceProvider;

        public GameCodeFactory(IOptions<MemeServerConfig> config, IServiceProvider serviceProvider)
        {
            _config = config.Value;
            _serviceProvider = serviceProvider;
        }

        public GameCode Create()
        {
            if (!_config.MemeLobbyCodes)
            {
                return GameCode.Create();
            }

            var available = MemeGameCodes.Codes.Except(GetCodesInUse()).ToList();

            if (available.Count == 0)
            {
                // Every meme code is taken by a lobby, fall back to a random code.
                return GameCode.Create();
            }

            return GameCode.From(available[Random.Shared.Next(available.Count)]);
        }

        private IEnumerable<string> GetCodesInUse()
        {
            // Resolved lazily because the game manager depends on this factory.
            var gameManager = _serviceProvider.GetService<IGameManager>();

            if (gameManager == null)
            {
                return Enumerable.Empty<string>();
            }

            return gameManager.Games.Select(game => game.Code.Code).ToList();
        }
    }
}
