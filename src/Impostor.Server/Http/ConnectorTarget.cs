namespace Impostor.Server.Http;

/// <summary>
/// Describes the server as the client should connect to it.
/// </summary>
/// <param name="Name">Name shown in the Among Us region selector.</param>
/// <param name="Scheme">Either <c>http</c> or <c>https</c>.</param>
/// <param name="Host">Host name or IP address of the matchmaker.</param>
/// <param name="Port">Port of the matchmaker.</param>
internal sealed record ConnectorTarget(string Name, string Scheme, string Host, int Port)
{
    public string Url => $"{Scheme}://{Host}";
}
