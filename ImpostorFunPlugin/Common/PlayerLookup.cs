using Impostor.Api.Games;
using Impostor.Api.Innersloth.Customization;

namespace ImpostorFunPlugin.Common;

/// <summary>
/// Gemeinsame Spielersuche, die von allen Modi und Chat-Befehlen genutzt wird
/// (lebende Spieler auflisten, zufaellig auswaehlen, per Id/Name finden).
/// </summary>
public static class PlayerLookup
{
    public static List<IPlayerControl> GetAlivePlayers(IGame game) =>
        GetCharacters(game)
            .Where(c => c is { PlayerInfo.IsDead: false })
            .Select(c => c!)
            .ToList();

    /// <summary>Waehlt einen zufaelligen lebenden Spieler aus, oder null wenn keiner lebt.</summary>
    public static IPlayerControl? PickRandomAlive(IGame game)
    {
        var players = GetAlivePlayers(game);
        return players.Count == 0 ? null : players[Random.Shared.Next(players.Count)];
    }

    public static IPlayerControl? FindByPlayerId(IGame game, byte playerId) =>
        GetCharacters(game).FirstOrDefault(c => c?.PlayerInfo?.PlayerId == playerId);

    /// <summary>Sucht einen Spieler anhand seines aktuellen Anzeigenamens in der Lobby.</summary>
    public static IPlayerControl? FindByName(IGame game, string name) =>
        GetCharacters(game).FirstOrDefault(
            c => c?.PlayerInfo?.PlayerName?.Equals(name, StringComparison.OrdinalIgnoreCase) == true);

    private static IEnumerable<IPlayerControl?> GetCharacters(IGame game) =>
        game.Players.Select(p => p.Character);
}
