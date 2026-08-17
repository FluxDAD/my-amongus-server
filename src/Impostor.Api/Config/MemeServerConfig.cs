namespace Impostor.Api.Config
{
    /// <summary>
    /// Configuration of the custom meme server features.
    /// </summary>
    public class MemeServerConfig
    {
        /// <summary>
        /// Name of the configuration section.
        /// </summary>
        public const string Section = "MemeServer";

        /// <summary>
        /// Gets or sets the region name that is shown in the Among Us region selector.
        /// </summary>
        public string RegionName { get; set; } = "Meme Server";

        /// <summary>
        /// Gets or sets a value indicating whether lobby codes are picked from a list of memes and
        /// celebrity names instead of being fully random.
        /// </summary>
        public bool MemeLobbyCodes { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether the server accepts any cosmetic, at any time,
        /// from any player.
        /// </summary>
        public bool UnlockAllCosmetics { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether chat commands are handled by the server.
        /// </summary>
        public bool ChatCommands { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether players that are not the host may use chat commands.
        /// </summary>
        public bool AllowCommandsFromEveryone { get; set; } = false;

        /// <summary>
        /// Gets or sets the maximum amount of bots that may be spawned in a single lobby.
        /// </summary>
        public int MaxBotsPerLobby { get; set; } = 10;
    }
}
