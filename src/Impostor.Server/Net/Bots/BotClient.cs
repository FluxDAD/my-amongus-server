using System.Threading.Tasks;
using Impostor.Api.Innersloth;

namespace Impostor.Server.Net.Bots
{
    /// <summary>
    /// A mock player that is simulated by the server instead of a real Among Us client.
    /// </summary>
    internal sealed class BotClient : ClientBase
    {
        public BotClient(string name, GameVersion gameVersion)
            : base(name, gameVersion, Language.English, QuickChatModes.FreeChatOrQuickChat, new PlatformSpecificData(Platforms.Unknown, "ImpostorBot"), new BotConnection())
        {
            Connection.Client = this;
        }

        public override ValueTask HandleMessageAsync(IMessageReader message, MessageType messageType)
        {
            // Bots never send messages.
            return default;
        }

        public override ValueTask HandleDisconnectAsync(string reason)
        {
            return default;
        }
    }
}
