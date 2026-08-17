using System.Net;
using System.Threading.Tasks;
using Impostor.Api.Net;

namespace Impostor.Server.Net.Bots
{
    /// <summary>
    /// A connection that goes nowhere, used by bots that only exist inside the server.
    /// </summary>
    internal sealed class BotConnection : IHazelConnection
    {
        public BotConnection()
        {
            EndPoint = new IPEndPoint(IPAddress.Loopback, 0);
        }

        public IPEndPoint EndPoint { get; }

        public bool IsConnected { get; private set; } = true;

        public IClient? Client { get; set; }

        public float AveragePing => 0;

        public ValueTask SendAsync(IMessageWriter writer)
        {
            // Bots are not real clients, everything sent to them is dropped.
            return default;
        }

        public ValueTask DisconnectAsync(string? reason, IMessageWriter? writer = null)
        {
            IsConnected = false;
            return default;
        }
    }
}
