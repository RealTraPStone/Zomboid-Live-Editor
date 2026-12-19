# Zomboid Live Editor

[Deutsch](README.md) | [English](README.en.md) | [Versionshinweise / Release notes](CHANGELOG.md)

Windows-Editor für Project Zomboid Build 42 Dedicated Server. Verwalte Charaktere, Inventare und Spielstände über RCON, während der Server läuft. Die Java-Erweiterung wird auf dem Server installiert. Spieler benötigen dafür keine zusätzliche Mod.

[**Aktuelle Version herunterladen**](https://github.com/RealTraPStone/Zomboid-Live-Editor/releases/latest)

## Funktionen

- RCON-Verbindung mit optional verschlüsselt gespeicherten Zugangsdaten.
- Item-Katalog mit Suchfunktion, Kategorien, Mod-Filter, Stückzahlen und Icons aus der lokalen Spielinstallation.
- Online- und Offline-Charaktere bearbeiten (Inventar, Fähigkeiten, Traits und Gesundheit).
- Fähigkeiten maximieren, Traits einzeln bearbeiten, Fahrzeuge erzeugen und Spieler teleportieren.
- Verstorbene Charaktere wiederbeleben, passende Inventarsicherung einschließlich Mod-Items zurückspielen und optional Zombies im Umkreis von 1–300 Feldern entfernen.
- Admin-Chatbefehle zur Wiederbelebung.
- Anpassbare Themes, Black Mode, Farben, Schriftgröße, Deutsch und Englisch.
- Auto-Updater für den Editor und aktualisierte Server-JARs über GitHub.

## Installation

### 1. Voraussetzungen

Benötigt werden Windows für den Editor, ein Project Zomboid Build 42 Dedicated Server mit RCON und Zugriff auf die Serverdateien und JVM-Startoptionen. Eine lokale Steam-Installation von Project Zomboid ermöglicht den vollständigen lokalen Item-Katalog und die Darstellung vorhandener Spiel- und Workshop-Icons. Für die optionale SFTP-Installation wird [WinSCP](https://winscp.net/) mit SFTP-Zugang zum Server benötigt.

### 2. RCON einrichten

1. Öffne die Konfiguration deines Dedicated Servers (Server-INI oder Hosting-Panel).
2. Setze einen RCON-Port (z. B. 27015) und ein starkes RCON-Passwort. Speichere die Einstellungen und starte den Server neu, falls sie geändert wurden.
3. Lade aus dem [aktuellen Release](https://github.com/RealTraPStone/Zomboid-Live-Editor/releases/latest) die Datei `Zomboid-Live-Editor.exe` herunter und starte sie.
4. Öffne **Übersicht**, trage Server-IP/Host, RCON-Port und RCON-Passwort ein und klicke auf **Verbinden & Spieler laden**. Optional kannst du mit **Verbindung speichern** die Daten verschlüsselt für dein Windows-Konto speichern.

RCON überträgt Daten im Klartext. Verwende ein vertrauenswürdiges lokales Netzwerk oder VPN; halte den RCON-Port vom öffentlichen Internet fern.

### 3. Server-Erweiterung installieren

Öffne **Übersicht → Server-JAR installieren**. Es gibt zwei Installationswege.

**Manuell**

1. Klicke **JAR herunterladen** oder lade `ZomboidLiveEditorServer.jar` direkt aus dem aktuellen Release.
2. Speichere den Spielstand und beende den Dedicated Server.
3. Lade die Datei mit dem Dateimanager oder SFTP in das Arbeitsverzeichnis des Dedicated Servers hoch (neben dem Server-Startprogramm, auf vielen Linux-Servern neben `start-server.sh`).
4. Füge in den Java-/JVM-Startoptionen dieses Argument hinzu. Bei AMP lautet das Feld beispielsweise **Additional Java Startup Parameters**.

```text
-javaagent:ZomboidLiveEditorServer.jar
```

5. Starte den Dedicated Server. Der Dateiname und der Pfad müssen zum Startargument passen. Bei abweichendem Arbeitsverzeichnis kannst du einen absoluten JAR-Pfad im Argument verwenden.

**Über SFTP**

1. Installiere WinSCP auf dem Windows-PC.
2. Öffne **Server-JAR installieren** und trage SFTP-Host, Port, Benutzer, Passwort und das absolute Remote-Verzeichnis des Dedicated Servers ein. Im SFTP-Dateibaum kann `/` bereits das Server-Arbeitsverzeichnis sein.
3. Prüfe den SSH-Host-Fingerabdruck anhand der Angaben deines Servers. Klicke anschließend **Über SFTP installieren**. Optional speicherst du das Profil verschlüsselt mit **SFTP-Daten speichern**.
4. Setze beim ersten Einrichten das oben gezeigte Java-Startargument und starte den Server neu. Bei einem Server-JAR-Update ist ebenfalls ein Server-Neustart nötig.

Die JAR funktioniert serverseitig. In der Mod-Liste oder Steam-Workshop-Liste sind keine Einträge erforderlich.

### 4. Funktion prüfen

Verbinde den Editor nach dem Serverstart erneut über RCON. Öffne **Server-JAR installieren → Server-Version prüfen**. Die Server-Erweiterung sollte ihre installierte Versionsnummer melden. Alternativ sende im Editor unter **Konsole** den RCON-Befehl `zle1 ping`. Über **Spieler → Gespeicherte Charaktere** kannst du prüfen, ob die Charakterliste geladen wird.

### 5. Updates

Klicke auf **Updates überprüfen** oder aktiviere die automatische Aktualisierung unter **Einstellungen**. Der Editor lädt das stabile GitHub-Release, prüft die SHA-256-Prüfsumme, ersetzt die EXE und startet sie neu. Bei einer neuen Server-Erweiterung installiere die aktualisierte JAR über den Editor und starte den Dedicated Server neu. Die gewöhnlichen Editor-Updates benötigen keinen Server-Neustart; die erforderliche JAR-Version steht in den [Versionshinweisen](CHANGELOG.md).

## Wiederbelebung

Öffne **Spieler → Gespeicherte Charaktere**, wähle einen verstorbenen Offline-Charakter und verwende **Charakter wiederbeleben**. Die Zombie-Bereinigung kann aktiviert und der Radius eingestellt werden. Der Spieler muss während der Bearbeitung ausgeloggt bleiben und kann sich anschließend erneut verbinden.

Seit v0.26 werden serverseitig beim Tod Charakterdaten vor dem Inventartransfer in den Leichnam gesichert. Eine passende Sicherung ist Voraussetzung für die vollständige Inventarwiederherstellung. Frühere Todesfälle ohne Sicherung können nicht vollständig wiederhergestellt werden. Offline-Änderungen werden vor dem Schreiben überprüft und der ursprüngliche Charakterdatensatz gesichert.

Admins können auch die folgenden Befehle im Spielchat verwenden.

| Befehl | Wirkung |
| --- | --- |
| `/revive Spielername` | Wiederbeleben mit Inventar und standardmäßig 100 Feldern Zombie-Bereinigung |
| `/revive Spielername 250` | Zombie-Bereinigung mit Radius 250 |
| `/revive Spielername 0` | Wiederbeleben ohne Zombie-Bereinigung |
| `/revive @123 100` | Gespeicherten Charakter anhand seiner ID auswählen |

Die Befehle benötigen die Admin-Rolle, eine passende Todessicherung und einen ausgeloggten Charakter. Die Server-Konsole unterstützt sie ebenfalls.

## Fehlerbehebung

- **RCON antwortet nicht:** Host, Port, Passwort und lokale Firewall überprüfen. RCON- und Spielserver-Port sind unterschiedliche Ports.
- **Server-Erweiterung antwortet nicht:** Dateiname, JAR-Pfad und Java-Startargument prüfen und den Server neu starten.
- **Item- oder Fahrzeug-Icons fehlen:** Prüfe die lokale Spiel- und Workshop-Installation. Server-Mods ohne lokale Bilddaten können ohne Vorschau angezeigt werden.
- **Keine passende Inventarsicherung:** Die Sicherung muss zur gespeicherten verstorbenen Figur gehören.
- **Neue Spielversion:** Die Kompatibilität der Server-Erweiterung muss nach Build-42-Updates geprüft werden. Server-Spielupdates werden über das Hosting-Panel oder SteamCMD verwaltet.

## Entwicklung und Releases

Der Editor nutzt den öffentlichen Release-Kanal dieses Repositorys. Für einen lokalen Build benötigst du Windows PowerShell, Node.js 22, JDK 21 und .NET Framework 4.x. `./build.ps1` erstellt die Dateien unter `dist/`.

1. Neue Desktop-Version in `desktop/Updates.cs` unter `DesktopVersion` setzen.
2. Bei Serveränderungen die Bridge-Version in `server/src/Bridge.java` und `BundledServerVersion` in `desktop/Updates.cs` aktualisieren.
3. `release-version.txt` und die zweisprachigen Versionshinweise aktualisieren und auf `main` pushen. Der Workflow **Build and publish release** erstellt das Release.
4. Prüfen, dass das Release die EXE, die JAR und `checksums.sha256` enthält.

Die eingebundelte Node.js-Laufzeit verwendet die [Node.js-Lizenz und Drittanbieterhinweise](https://github.com/nodejs/node/blob/v22.x/LICENSE). Spielassets werden aus lokalen Installationen gelesen und sind im Repository nicht enthalten.

Die Server-Erweiterung wurde gegen Klassen aus Build 42.23.0 und mit simulierten Spielobjekten getestet. Ein Praxistest nach Spielversion-Updates ist erforderlich.

