using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Impostor.Server.Http;

/// <summary>
/// Builds the region file the Among Us client needs and the Windows batch file that installs it.
/// </summary>
internal static class ConnectorBuilder
{
    public const string RegionDirectory = @"%USERPROFILE%\AppData\LocalLow\Innersloth\Among Us";

    public static string BuildRegionInfo(ConnectorTarget target)
    {
        var region = new Dictionary<string, object>
        {
            ["$type"] = "StaticHttpRegionInfo, Assembly-CSharp",
            ["Name"] = target.Name,
            ["PingServer"] = target.Host,
            ["Servers"] = new[]
            {
                new Dictionary<string, object>
                {
                    ["Name"] = "http-1",
                    ["Ip"] = target.Url,
                    ["Port"] = target.Port,

                    // No custom key can be configured, so DTLS has to be disabled.
                    ["UseDtls"] = false,
                },
            },

            // StringNames.NoTranslation
            ["TranslateName"] = 1003,
        };

        var regionInfo = new Dictionary<string, object>
        {
            // The client keeps its three official regions, so the custom one ends up as index 3.
            ["CurrentRegionIdx"] = 3,
            ["Regions"] = new[] { region },
        };

        return JsonSerializer.Serialize(regionInfo, new JsonSerializerOptions { WriteIndented = true });
    }

    public static string BuildBatchFile(ConnectorTarget target)
    {
        var builder = new StringBuilder();

        void Line(string line = "")
        {
            builder.Append(line).Append("\r\n");
        }

        Line("@echo off");
        Line($"title Among Us Connector - {target.Name}");
        Line("echo ============================================");
        Line($"echo  Among Us Connector - {target.Name}");
        Line($"echo  Server: {target.Url}:{target.Port}");
        Line("echo ============================================");
        Line("echo.");
        Line();
        Line($"set \"REGIONDIR={RegionDirectory}\"");
        Line("set \"REGIONFILE=%REGIONDIR%\\regionInfo.json\"");
        Line();
        Line("tasklist /FI \"IMAGENAME eq Among Us.exe\" 2>nul | find /I \"Among Us.exe\" >nul");
        Line("if errorlevel 1 (");
        Line("  set \"RUNNING=0\"");
        Line("  echo Among Us is not running right now.");
        Line(") else (");
        Line("  set \"RUNNING=1\"");
        Line("  echo Among Us is running, you will have to restart it or switch regions.");
        Line(")");
        Line("echo.");
        Line();
        Line("if not exist \"%REGIONDIR%\" (");
        Line("  echo Creating \"%REGIONDIR%\"");
        Line("  mkdir \"%REGIONDIR%\"");
        Line(")");
        Line();
        Line("if exist \"%REGIONFILE%\" (");
        Line("  echo Backing up your current region file to regionInfo.json.bak");
        Line("  copy /Y \"%REGIONFILE%\" \"%REGIONFILE%.bak\" >nul");
        Line(")");
        Line();
        Line("echo Writing \"%REGIONFILE%\"");
        Line("break>\"%REGIONFILE%\"");
        Line("if errorlevel 1 (");
        Line("  echo Could not write the region file, is Among Us or another program using it?");
        Line("  pause");
        Line("  exit /b 1");
        Line(")");

        foreach (var line in BuildRegionInfo(target).Split('\n'))
        {
            var content = line.TrimEnd('\r');

            if (content.Length == 0)
            {
                Line(">>\"%REGIONFILE%\" echo.");
                continue;
            }

            Line($">>\"%REGIONFILE%\" echo.{EscapeForEcho(content)}");
        }

        Line();
        Line("echo.");
        Line("echo Done!");
        Line("echo.");
        Line("if \"%RUNNING%\"==\"1\" (");
        Line("  echo Among Us is running: restart the game, or switch the region in the bottom");
        Line($"  echo right of the main menu to \"{target.Name}\" to connect.");
        Line(") else (");
        Line("  echo Start Among Us, click Online and pick the region");
        Line($"  echo \"{target.Name}\" in the bottom right of the main menu.");
        Line(")");
        Line("echo.");
        Line("pause");

        return builder.ToString();
    }

    private static string EscapeForEcho(string value)
    {
        // ^ & < > | % are special in batch files and have to be escaped.
        return value
            .Replace("^", "^^", StringComparison.Ordinal)
            .Replace("&", "^&", StringComparison.Ordinal)
            .Replace("<", "^<", StringComparison.Ordinal)
            .Replace(">", "^>", StringComparison.Ordinal)
            .Replace("|", "^|", StringComparison.Ordinal)
            .Replace("%", "%%", StringComparison.Ordinal);
    }
}
