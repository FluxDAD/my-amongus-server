using System.Threading.Tasks;
using Impostor.Api.Net;
using Impostor.Api.Net.Messages;
using Impostor.Hazel;
using Impostor.Server.Net.Inner;

namespace Impostor.Server.Net.State
{
    internal partial class Game
    {
        private const string SceneOnlineGame = "OnlineGame";

        /// <summary>
        /// Simulates the scene change a real client sends after joining, which makes the host
        /// spawn a player for the given bot.
        /// </summary>
        /// <param name="bot">The bot that joined this game.</param>
        /// <returns>A task that completes when the other players have been notified.</returns>
        internal async ValueTask BotEnterSceneAsync(ClientPlayer bot)
        {
            bot.Scene = SceneOnlineGame;

            await SyncServerObjectsAsync(bot);
            await SpawnPlayerInfoAsync(bot);

            using var writer = MessageWriter.Get(MessageType.Reliable);

            writer.StartMessage(MessageFlags.GameData);
            Code.Serialize(writer);

            writer.StartMessage(GameDataTag.SceneChangeFlag);
            writer.WritePacked(bot.Client.Id);
            writer.Write(SceneOnlineGame);
            writer.EndMessage();

            writer.EndMessage();

            await SendToAllExceptAsync(writer, bot.Client.Id);
        }
    }
}
