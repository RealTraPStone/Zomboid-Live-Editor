# Zomboid Live Editor

Windows-Editor für Project Zomboid Build 42 mit RCON, lokalem Item-Katalog und serverseitiger Java-Erweiterung. Der Editor lädt vorhandene Spiel- und Workshop-Icons aus der lokalen Installation. Online- und Offline-Funktionen setzen die Server-JAR voraus.

## Installation

Die aktuelle EXE aus GitHub Releases herunterladen und starten. RCON-Host, Port und Passwort eingeben. Verbindungsdaten können mit Windows-DPAPI verschlüsselt gespeichert werden.

Die Server-JAR kann im Editor unter **Server-JAR installieren** heruntergeladen oder über SFTP installiert werden. Für SFTP ist WinSCP nötig. Die Server-JAR liegt im Arbeitsverzeichnis des Dedicated Servers. In den Java-Startargumenten muss `-javaagent:ZomboidLiveEditorServer.jar` gesetzt sein. Anschließend den Dedicated Server neu starten.

Der Editor prüft beim Start auf neuere Versionsnummern und zeigt die Verfügbarkeit im Protokoll an. Über **Updates überprüfen** wird das aktuelle stabile Release geladen, per SHA-256 geprüft, die EXE ausgetauscht und das Programm neu gestartet.

## Release-Workflow

Das Repository muss `RealTraPStone/Zomboid-Live-Editor` heißen. Der öffentliche Release-Kanal wird fest im Editor verwendet. Unter Actions kann der Workflow Build and publish release gestartet werden. Ein Push mit geänderter release-version.txt auf main startet ihn ebenfalls.

Für eine neue Version:
1. DesktopVersion in desktop/Updates.cs und Fenstertitel in desktop/native.cs hochsetzen.
2. Bei Serveränderungen Bridge-Version in server/src/Bridge.java und BundledServerVersion in desktop/Updates.cs entsprechend setzen.
3. release-version.txt aktualisieren, Änderungen committen und auf main pushen.
4. Prüfen, dass ein neues stabiles GitHub Release mit folgenden drei Assets veröffentlicht wurde: Zomboid-Live-Editor.exe, ZomboidLiveEditorServer.jar, checksums.sha256.

Build lokal: Windows PowerShell, Node.js 22, JDK 11 oder neuer und .NET Framework 4.x. `./build.ps1` erzeugt die drei Release-Dateien.

Die Anwendung bundelt eine Node.js-Laufzeit. Deren Open-Source-Lizenz und Drittanbieterhinweise sind unter https://github.com/nodejs/node/blob/v22.x/LICENSE verfügbar. Keine Spielassets oder Zugangsdaten sind in diesem Repository enthalten.

Die Server-Erweiterung wurde gegen die Klassen von Build 42.23.0 und mit simulierten Spielobjekten getestet. Ein Praxistest nach Spielversion-Updates ist erforderlich.

## Oberfläche
Version 0.15 bietet sechs Ansichten, vier Themes, eigene Akzentfarben, einstellbare Schriftgröße, Item-Icon-Größe, Listen- und Rasteransicht sowie eine frei wählbare Startansicht. Die Darstellung wird lokal gespeichert.

## Version 0.16
Black Mode, abgerundete Elemente, frei wählbare Hintergrund-, Text- und Akzentfarben, Deutsch/Englisch und optional automatische Editor-Updates. Bei Änderungen des lokal installierten Steam-Builds wird der Item-Katalog aktualisiert. Der Editor greift beim Start nicht auf die Welt zu; Server-Spielupdates werden über die Hosting-Plattform oder SteamCMD verwaltet. Die verzögerte Suche, bedarfsabhängige Icon-Darstellung und begrenzte Textur-Cache-Größe reduzieren die lokale Last.

## Version 0.17
Adaptive Knopfgrößen, mitwachsende Dialogleisten und kontrastreiche deaktivierte Knöpfe. Tabellenkopf in den Dialogen passt sich an die verfügbare Breite an.

Version 0.18 ergänzt responsive Such- und Filterleisten für besonders schmale Fenster und große Schrift.

Version 0.19 korrigiert die Kataloganzeige und verwendet für die Rasteransicht eigene auswählbare Kacheln mit Icons.

Version 0.20: Tools now feature clickable online players, localized skill lists, map spawn regions, and searchable vehicle variants with in-game category icons.

Version 0.22: Item quantity from 1 to 100 in the catalog and online/offline inventory picker. Bulk inventory edits require server bridge v0.13.

Version 0.23: Revive saved dead characters while the server is running. The player must disconnect first and the character record must still exist. The original data is backed up; saved skills, traits and inventory are retained, and health restored. Items no longer present in the record cannot be recovered. Requires bridge v0.14.

Version 0.24: private native backend and protected image endpoints, bounded catalog parsing, stricter RCON response validation, safer player selection and server synchronization, and a second integrity check immediately before executable replacement. RCON itself is plaintext; use a trusted network or VPN. Server bridge v0.15 includes the mutation safeguards.

Version 0.25: The server JAR installation dialog displays the required JVM startup argument and includes a copy button in German and English.

Version 0.26: Event-based death checkpoints save the native character data before the game transfers the inventory to the corpse. One checkpoint per account and character slot is kept in zle-death-backups in the current world save directory. A checkpoint is bound to the exact dead character record before restoration. Reviving restores nested and modded items from that checkpoint, assigns fresh item IDs, and validates the result. Corpses and other world loot are not modified. No polling or periodic inventory scans. Deaths before installation have no checkpoint. Requires server bridge v0.16 and one server restart after installation.

Version 0.27: Fix Black Mode selection and persistence by sharing the same theme list between the dropdown, preview buttons and saved settings.

Version 0.28: Tools fetch the authoritative vehicle registry from the connected server and revalidate each spawn. Vanilla and mod vehicles are matched with local game files; model and skin previews are rendered on demand from local FBX meshes, stock body parts and wheels where available, with vehicle-specific diagrams or skin textures as fallbacks. Server-only mods without local assets remain listed without an image. No vehicle artwork is included in the repository. Requires server bridge v0.17.

Version 0.29: SFTP host, port, username, password, remote directory and SSH fingerprint can be saved using Windows DPAPI. Profiles are scoped to each configured RCON host and port and restored in the server installer. Successful SFTP installation also saves the profile.

Version 0.30: Revived characters receive a persisted, one-time zombie clearance in a 100-tile horizontal radius. Loaded zombies are removed through the game's admin removal routine (reanimated player zombies are killed normally to preserve their corpse inventory). Work is batched, nearest zombies first, and a short clearance window after the player reconnects handles newly materialized zombies. Unloaded chunks are not forced to load. Pending clearance survives a server restart. Requires server bridge v0.18.

Version 0.32: Optional zombie clearance (radius 1–300 tiles, default 100) and persistent desktop settings. Server admins can use /revive <username|@characterID> [radius 0–300] in the in-game chat or server console. A matching death inventory checkpoint is required; offline characters are restored with their nested and modded items. Radius 0 disables clearance. Requires server bridge v0.20 and one server restart.

Version 0.33: Wider inventory action buttons for online and offline players, with full Add item, Remove item and Set condition labels in German and English.

Version 0.34: Revival clears persistent fire, sleep and sedative effects, poison, infection, sickness and wounds. Full body health and restored inventory are validated after the character is serialized and reloaded before the database transaction commits. Requires server bridge v0.21 and a server restart.

