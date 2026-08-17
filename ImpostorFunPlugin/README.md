# ImpostorFunPlugin

Ein modulares Plugin für [Impostor.Server](https://github.com/Impostor/Impostor) mit:

1. **No-Report + freier In-Game-Chat** – `Listeners/ChatAndReportListener.cs`
2. **Modus 1 – Classic SNS** (Vent max. 5s + 10s Cooldown, Shapeshift fix 25s) – `GameModes/GameModeManager.cs`, `Listeners/GameModeListener.cs`
3. **Modus 2 – Hot Potato** – `GameModes/HotPotatoMode.cs`
4. **Modus 3 – Infection** – `GameModes/InfectionMode.cs`
5. **Chat-Befehle** `/roundtime`, `/impostor`, `/killcd`, `/mode` – `Commands/PluginCommands.cs`
6. **Bots** `/bot add|remove|clear` – `Services/BotManager.cs`
7. **Kosmetik-Cheats** `/name`, `/sethat`, `/setskin`, `/setpet`, `/setvisor` – `Commands/PluginCommands.cs`
8. **Host-Level fest auf 104** – `GameModes/Helpers.cs` (`HostLevelHelper`), angewendet in `Listeners/GameModeListener.cs`
9. **Host-Only-Berechtigung** für `/mode`, `/roundtime`, `/impostor`, `/killcd`, `/bot`, `/unlockall`, `/copy`, `/name`
10. **All Unlocked** – automatisch beim Beitritt + manueller Befehl `/unlockall`
11. **Outfit kopieren** – `/copy <SpielerName>` und `/bot copy <BotName> <SpielerName>` (nur für Spieler, die gerade in der Lobby sind)

## Build

```bash
dotnet build -c Release
```

Die erzeugte `ImpostorFunPlugin.dll` (inkl. Abhängigkeiten) in den `plugins/`-Ordner
deines Impostor.Server kopieren und den Server neu starten.

## ⚠️ Wichtige Hinweise, bevor es läuft

Dieses Projekt ist **strukturell vollständig** (alle Modi, alle Befehle, saubere
Trennung von Zuständigkeiten), aber die **Impostor.Api ändert sich zwischen
Versionen** relativ häufig (Event-Namen, RPC-Methoden, Spawn-Funktionen). Ich
habe deshalb an allen Stellen, an denen die exakte Methode von deiner
installierten NuGet-Version abhängt, Kommentare mit `// BEISPIEL:` hinterlassen.
Konkret betrifft das:

- **`GameModes/Helpers.cs`** – `VentHelper.ForceExitVentAsync`,
  `ShapeshiftHelper.ForceRevertAfterAsync`, `GameEndHelper.EndGameAsync`,
  `GameEndHelper.KillPlayerAsync`: Hier musst du die tatsächlichen RPC-/Api-Aufrufe
  deiner Impostor.Api-Version einsetzen (z. B. `RpcMurderPlayerAsync`,
  `RpcExitVentAsync`, `SendGameOverAsync` – Namen variieren je nach Release).
- **`Services/BotManager.cs`** – Fake-Spieler-Spawning ist **kein** in Impostor.Server
  serienmäßig unterstütztes Feature. Es gibt keinen "virtuellen Client" out-of-the-box.
  Um einen Bot wirklich sichtbar zu machen, musst du serverseitig einen kompletten
  Netcode-Client simulieren (ClientId reservieren, `PlayerControl` spawnen, Bewegung
  faken, Kosmetik per RPC broadcasten). Das Gerüst (Datenmodell, Befehle, Farbe/Hut/
  Skin/Visor-Parameter) ist fertig – die Spawn-Tiefe hängt stark von deiner
  Impostor.Api-Version ab.
- **`Commands/PluginCommands.cs`** – `ReplyAsync` sendet aktuell keine echte
  Antwort; ergänze dort den Aufruf, mit dem dein Server eine Systemnachricht an
  einen einzelnen Spieler schickt. Ebenso sind `RpcSetNameAsync`,
  `RpcSetHatAsync`, `RpcSetSkinAsync` und `RpcSetPetAsync` (für `/name`,
  `/sethat`, `/setskin`, `/setpet`) **Platzhalter-Namen** – prüfe die exakten
  Methodennamen deiner `IPlayerControl`-Implementierung (manche Versionen
  nennen sie z. B. `SetNameAsync`/`SendChangeNameAsync`).
- **`GameModes/Helpers.cs` (`UnlockAllHelper`, `OutfitHelper`)** – wie beim
  Host-Level gibt es dafür keine stabile High-Level-API. `UnlockAllHelper`
  und `OutfitHelper.TryGetOutfit`/`ApplyOutfitAsync` sind bewusst als
  Platzhalter gehalten und müssen gegen deine Version verifiziert werden.
- **Berechtigungsprüfung (`IsHost`)** – verglichen wird
  `e.ClientPlayer.Client.Id` mit `e.Game.HostId`. Ein Vergleich über
  `PlayerInfo?.PlayerId` ist bewusst **nicht** mehr im Code: solange kein
  `PlayerInfo` gesetzt ist, sind beide Seiten `null` und jeder Spieler gilt als
  Host. Falls deine Impostor.Api-Version `HostId` anders exponiert, passe nur
  diese eine Stelle an – aber vergleiche weiterhin Client-IDs.
- **In-Game-Chat**: Der native Among-Us-Client blendet den Chat-Button während
  einer laufenden Runde clientseitig aus. Serverseitig blockiert dieses Plugin
  nichts – für einen wirklich nutzbaren Chat-Button während des Rundenspiels
  brauchst du zusätzlich einen angepassten Client/Mod.

## Grenzen für Chat-Befehle

Alle per Chat gesetzten Werte werden serverseitig geprüft, damit Spieler den
Server nicht über Extremwerte oder ungültige IDs stören können:

| Befehl | Grenze |
| --- | --- |
| `/roundtime` | 5 – 86400 Sekunden |
| `/impostor` | 1 – 15 |
| `/killcd` | 0 – 300 Sekunden, `NaN`/`Infinity` abgelehnt |
| `/name`, `/bot add <Name>` | 1 – 32 Zeichen, keine Steuerzeichen |
| `/sethat`, `/setskin`, `/setpet`, `/setvisor`, `/bot add …` | IDs innerhalb `CosmeticRandomizer.Max*` |
| `/bot add` | max. 15 Bots pro Lobby |

## Modus wechseln

Im Chat: `/mode classic`, `/mode sns`, `/mode potato`, `/mode infection`

## Beispiel-Ablauf

```
/mode sns
/roundtime 300
/impostor 2
/killcd 0
/bot add Steve 3 12 0 5
/name Zwilling
/sethat 42
/setskin 7
/setpet 3
/setvisor 5
/unlockall
/copy Steve
/bot add Steve2
/bot copy Steve2 Steve
```

## Nicht umgesetzt: Namensauflösung per Freundescode

Ich habe den gewünschten Befehl, der aus einem Innersloth-Freundescode
(z. B. `mateolo#8387`) den zugehörigen Anzeigenamen auflöst, **nicht**
eingebaut – aus zwei Gründen:

1. **Technisch nicht machbar mit Impostor.Server:** Freundescodes werden
   von Innersloths eigenem Account-/Matchmaking-Backend verwaltet. Ein
   privater Impostor.Server hat keinen API-Zugriff darauf und kennt nur
   Spieler, die sich tatsächlich mit ihm verbinden. Es gibt keine
   Server-seitige Möglichkeit, einen beliebigen Freundescode in einen Namen
   aufzulösen.
2. **Datenschutz:** Selbst wenn es technisch ginge, würde ein solcher
   Befehl es erlauben, beliebige Spieler-Accounts (auch die, die nie in
   deiner Lobby waren) anhand ihres Codes nachzuschlagen - das ist ein
   Nachverfolgungs-/Deanonymisierungs-Feature, das ich nicht bauen möchte.

Der bereits vorhandene `/copy`-Befehl deckt den legitimen Use-Case ab: Er
liest Name/Outfit von Spielern aus, die **aktuell nachweislich in deiner
eigenen Lobby** sind - das ist der Unterschied.
