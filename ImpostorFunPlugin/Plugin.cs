using System;
using Impostor.Api.Events;
using Impostor.Api.Plugins;
using ImpostorFunPlugin.Commands;
using ImpostorFunPlugin.GameModes;
using ImpostorFunPlugin.Listeners;
using ImpostorFunPlugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// -----------------------------------------------------------------------
// DI-Registrierung: BotManager als Singleton bereitstellen, damit Bots
// ueber die gesamte Server-Laufzeit verwaltet werden koennen.
// In deiner Startup/PluginManager-Konfiguration (bzw. per [ImpostorPlugin]-
// Konvention, sofern Impostor.Server ein Startup-Hook-Interface anbietet)
// muss zusaetzlich services.AddSingleton<BotManager>() aufgerufen werden,
// falls Impostor.Server dies nicht automatisch per Konstruktor-Injection
// fuer Plugin-interne Klassen uebernimmt.
// -----------------------------------------------------------------------

namespace ImpostorFunPlugin;

/// <summary>
/// Einstiegspunkt des Plugins. Impostor.Server sucht per Reflection nach
/// Klassen mit [ImpostorPlugin(...)], die von PluginBase erben, und
/// instanziiert sie ueber den DI-Container.
/// </summary>
[ImpostorPlugin(
    package: "de.funplugin.impostorfun",
    version: "1.0.0",
    author: "Du",
    displayName: "ImpostorFunPlugin")]
public class Plugin : PluginBase
{
    private readonly ILogger<Plugin> _logger;
    private readonly IEventManager _eventManager;
    private readonly PluginRegistration _pluginRegistration;
    private readonly BotManager _botManager;

    public Plugin(
        ILogger<Plugin> logger,
        IEventManager eventManager,
        PluginRegistration pluginRegistration,
        BotManager botManager)
    {
        _logger = logger;
        _eventManager = eventManager;
        _pluginRegistration = pluginRegistration;
        _botManager = botManager;
    }

    public override ValueTask EnableAsync()
    {
        _logger.LogInformation("[ImpostorFunPlugin] Wird aktiviert...");

        // Alle Event-Listener registrieren:
        // - No-Report + freier In-Game-Chat (Punkt 1)
        // - Spielmodi SNS / Hot Potato / Infection + Roundtime/Impostor-Anzahl/Killcd (Punkt 2-5)
        // - Chat-Befehle inkl. Bot-Verwaltung (Punkt 5-6)
        _pluginRegistration.RegisterEventListener(new ChatAndReportListener(_logger));
        _pluginRegistration.RegisterEventListener(new GameModeListener(_logger, _botManager));
        _pluginRegistration.RegisterEventListener(new PluginCommands(_logger, _botManager));

        _logger.LogInformation("[ImpostorFunPlugin] Erfolgreich aktiviert.");
        return default;
    }

    public override ValueTask DisableAsync()
    {
        _logger.LogInformation("[ImpostorFunPlugin] Wird deaktiviert...");
        _pluginRegistration.UnregisterAll();
        return default;
    }
}

/// <summary>
/// Kleiner Helfer, der sich merkt, welche Listener/Commands wir registriert haben,
/// damit wir sie beim Deaktivieren wieder sauber abmelden koennen.
/// </summary>
public class PluginRegistration
{
    private readonly IEventManager _eventManager;
    private readonly List<object> _registered = new();

    public PluginRegistration(IEventManager eventManager)
    {
        _eventManager = eventManager;
    }

    public void RegisterEventListener(object listener)
    {
        _eventManager.RegisterListener(listener);
        _registered.Add(listener);
    }

    public void UnregisterAll()
    {
        foreach (var listener in _registered)
        {
            _eventManager.UnregisterListener(listener);
        }
        _registered.Clear();
    }
}
