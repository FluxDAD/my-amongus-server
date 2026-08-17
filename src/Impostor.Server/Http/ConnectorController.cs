using System;
using System.Linq;
using System.Text;
using Impostor.Api.Config;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Impostor.Server.Http;

/// <summary>
/// Serves the web interface that hands out a Windows connector for this server.
/// </summary>
[Route("/connector")]
public sealed class ConnectorController : ControllerBase
{
    private readonly MemeServerConfig _memeConfig;

    public ConnectorController(IOptions<MemeServerConfig> memeConfig)
    {
        _memeConfig = memeConfig.Value;
    }

    [HttpGet]
    public ContentResult Index()
    {
        var target = GetTarget();

        return Content(BuildPage(target), "text/html; charset=utf-8");
    }

    [HttpGet("connector.bat")]
    public FileContentResult Connector()
    {
        var target = GetTarget();
        var bytes = Encoding.ASCII.GetBytes(ConnectorBuilder.BuildBatchFile(target));

        return File(bytes, "application/octet-stream", "AmongUsConnector.bat");
    }

    [HttpGet("regionInfo.json")]
    public ContentResult RegionInfo()
    {
        return Content(ConnectorBuilder.BuildRegionInfo(GetTarget()), "application/json; charset=utf-8");
    }

    private static string Escape(string value)
    {
        return value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);
    }

    private ConnectorTarget GetTarget()
    {
        var forwardedHost = Request.Headers["X-Forwarded-Host"].FirstOrDefault();
        var host = forwardedHost is { Length: > 0 }
            ? HostString.FromUriComponent(forwardedHost).Host
            : Request.Host.Host;

        var scheme = Request.Headers["X-Forwarded-Proto"].FirstOrDefault() ?? Request.Scheme;

        var port = int.TryParse(Request.Headers["X-Forwarded-Port"].FirstOrDefault(), out var forwardedPort)
            ? forwardedPort
            : Request.Host.Port ?? (scheme == "https" ? 443 : 80);

        // Some reverse proxies terminate TLS but still advertise http, the port is more reliable.
        if (port == 443)
        {
            scheme = "https";
        }

        return new ConnectorTarget(_memeConfig.RegionName, scheme, host, port);
    }

    private string BuildPage(ConnectorTarget target)
    {
        var deepLink = $"amongus://init?servername={Uri.EscapeDataString(target.Name)}&serverport={target.Port}&serverip={Uri.EscapeDataString(target.Url)}&usedtls=false";

        return $$"""
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{{Escape(target.Name)}}</title>
<style>
  :root { color-scheme: dark; }
  * { box-sizing: border-box; }
  body {
    margin: 0; min-height: 100vh; display: flex; align-items: center; justify-content: center;
    font-family: "Segoe UI", system-ui, sans-serif; color: #f4f4f5;
    background: radial-gradient(circle at 20% 20%, #1f2a44, #0b0d13 60%);
    padding: 24px;
  }
  main { width: 100%; max-width: 620px; text-align: center; }
  h1 { font-size: clamp(2rem, 6vw, 3rem); margin: 0 0 8px; }
  p.lead { color: #a8b0c0; margin: 0 0 32px; }
  a.button {
    display: block; padding: 26px 20px; border-radius: 18px; text-decoration: none;
    font-size: clamp(1.1rem, 3.4vw, 1.6rem); font-weight: 700; color: #0b0d13;
    background: linear-gradient(135deg, #ff5964, #ffb457); box-shadow: 0 18px 40px rgba(255, 89, 100, .35);
  }
  a.button:hover { filter: brightness(1.08); }
  a.secondary {
    display: inline-block; margin-top: 18px; color: #9ecbff; font-size: .95rem;
  }
  section {
    margin-top: 32px; padding: 20px; text-align: left; border-radius: 14px;
    background: rgba(255, 255, 255, .05); border: 1px solid rgba(255, 255, 255, .08);
  }
  h2 { font-size: 1rem; text-transform: uppercase; letter-spacing: .08em; color: #a8b0c0; margin: 0 0 12px; }
  ol, ul { margin: 0; padding-left: 20px; color: #cdd3de; line-height: 1.6; }
  code { background: rgba(255, 255, 255, .08); padding: 2px 6px; border-radius: 6px; }
</style>
</head>
<body>
<main>
  <h1>{{Escape(target.Name)}}</h1>
  <p class="lead">Custom Among Us server &middot; <code>{{Escape(target.Url)}}:{{target.Port}}</code></p>

  <a class="button" href="/connector/connector.bat">Download Among Us Connector</a>
  <a class="secondary" href="{{Escape(deepLink)}}">or add the region directly in Among Us</a>

  <section>
    <h2>How to connect</h2>
    <ol>
      <li>Download the connector and run <code>AmongUsConnector.bat</code>.</li>
      <li>It writes the region file to <code>%USERPROFILE%\AppData\LocalLow\Innersloth\Among Us</code>.</li>
      <li>Restart Among Us, or switch the region in the bottom right of the main menu to <code>{{Escape(target.Name)}}</code>.</li>
    </ol>
  </section>

  <section>
    <h2>Chat commands (lobby host)</h2>
    <ul>
      <li><code>/spawn-bot [name]</code> &mdash; add a mock player</li>
      <li><code>/bot-say &lt;bot|all&gt; &lt;message&gt;</code></li>
      <li><code>/bot-dress &lt;bot|all&gt; &lt;hat|skin|pet|visor|nameplate&gt; &lt;id|random&gt;</code></li>
      <li><code>/bot-list</code>, <code>/bot-remove &lt;bot|all&gt;</code></li>
      <li><code>/dress-me &lt;category&gt; &lt;id|random&gt;</code> &mdash; every cosmetic is unlocked</li>
      <li><code>/cosmetics &lt;category&gt; [search]</code>, <code>/help</code></li>
    </ul>
  </section>
</main>
</body>
</html>
""";
    }
}
