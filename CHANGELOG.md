# Versionshinweise / Release notes

[Deutsch](README.md) | [English](README.en.md) | [GitHub Releases](https://github.com/RealTraPStone/Zomboid-Live-Editor/releases)

Jede veröffentlichte Version ist auf Deutsch und Englisch dokumentiert. / Each published version is documented in German and English.

## v0.34

**Deutsch**

- Wiederbelebung entfernt anhaltende Effekte von Feuer, Schlafmitteln, Vergiftungen, Infektionen, Krankheiten und Verletzungen.
- Vollständige Körpergesundheit und wiederhergestelltes Inventar werden nach dem Speichern und erneuten Laden des Charakters geprüft, bevor der Datenbankeintrag bestätigt wird.
- Erfordert Server-JAR v0.21 und einen Server-Neustart.

**English**

- Revival clears lingering effects of fire, sedatives, poisoning, infection, sickness and wounds.
- Full body health and restored inventory are validated after the character is serialized and reloaded before the database transaction is committed.
- Requires server JAR v0.21 and a server restart.

## v0.33

**Deutsch**

- Breitere Inventarknöpfe für Online- und Offline-Charaktere.
- Vollständige Beschriftungen „Item hinzufügen“, „Item entfernen“ und „Zustand setzen“ auf Deutsch und Englisch.
- Server-JAR v0.20 bleibt aktuell.

**English**

- Wider inventory action buttons for online and offline characters.
- Complete Add item, Remove item and Set condition labels in German and English.
- Server JAR v0.20 remains current.

## v0.32

**Deutsch**

- Optionale Zombie-Bereinigung beim Wiederbeleben mit einem Radius von 1–300 Feldern (Standard 100); Einstellungen werden gespeichert.
- Admins können `/revive <Spielername|@Charakter-ID> [Radius 0–300]` im Spielchat oder in der Server-Konsole verwenden.
- Bei passender Todessicherung werden Offline-Charaktere mitsamt verschachtelten Inventaren und Mod-Items wiederhergestellt. Radius 0 deaktiviert die Zombie-Bereinigung.
- Erfordert Server-JAR v0.20 und einen Server-Neustart. Die lokal entwickelte v0.31 ist in diesem Release enthalten.

**English**

- Optional zombie clearance on revival with a radius of 1–300 tiles (default 100); the editor remembers these settings.
- Admins can use `/revive <username|@characterID> [radius 0–300]` in game chat or the server console.
- A matching death checkpoint restores offline characters with nested inventory and modded items. Radius 0 disables clearance.
- Requires server JAR v0.20 and a server restart. This release incorporates the locally developed v0.31.

## v0.30

**Deutsch**

- Einmalige, gespeicherte Zombie-Bereinigung im horizontalen Umkreis von 100 Feldern um wiederbelebte Charaktere.
- Geladene Zombies werden über die Admin-Entfernung des Spiels beseitigt; wiederbelebte Spieler-Zombies werden regulär getötet, damit ihr Leichnaminventar erhalten bleibt.
- Die Verarbeitung erfolgt in begrenzten Gruppen, beginnend mit den nächsten Zombies. Ein kurzes Zeitfenster nach dem erneuten Login behandelt nachgeladene Zombies. Ungeladene Chunks werden nicht erzwungen geladen. Ausstehende Bereinigungen überstehen einen Server-Neustart.
- Erfordert Server-JAR v0.18.

**English**

- Persisted one-time zombie clearance in a 100-tile horizontal radius around revived characters.
- Loaded zombies are removed through the game's admin removal routine; reanimated player zombies are killed normally to preserve their corpse inventory.
- Work is batched, nearest zombies first. A short clearance window after reconnect handles newly materialized zombies. Unloaded chunks are not forced to load. Pending clearance survives a server restart.
- Requires server JAR v0.18.

## v0.29

**Deutsch**

- SFTP-Host, Port, Benutzername, Passwort, Remote-Verzeichnis und SSH-Fingerabdruck können mit Windows-DPAPI verschlüsselt gespeichert werden.
- Profile sind dem jeweiligen RCON-Host und Port zugeordnet und werden im Server-Installationsfenster wieder geladen.
- Bei erfolgreicher SFTP-Installation wird das Profil ebenfalls gespeichert.

**English**

- SFTP host, port, username, password, remote directory and SSH fingerprint can be stored using Windows DPAPI.
- Profiles are scoped to each RCON host and port and restored in the server installer.
- Successful SFTP installation also saves the profile.

## v0.28

**Deutsch**

- Werkzeuge laden die Fahrzeugliste direkt vom verbundenen Server und überprüfen jede Fahrzeugerzeugung erneut.
- Grundspiel- und Mod-Fahrzeuge werden mit lokalen Spieldateien abgeglichen. Modell- und Skin-Vorschauen werden bei Bedarf aus vorhandenen lokalen FBX-Modellen, Karosserieteilen und Rädern gerendert. Fahrzeugspezifische Diagramme oder Skins dienen als alternative Vorschau.
- Server-Mods ohne lokale Assets bleiben auch ohne Bild aufgelistet. Fahrzeugbilder sind nicht im Repository enthalten.
- Erfordert Server-JAR v0.17.

**English**

- Tools fetch the authoritative vehicle registry from the connected server and revalidate each spawn.
- Vanilla and mod vehicles are matched with local game files; model and skin previews are rendered on demand from local FBX meshes, body parts and wheels where available, with vehicle-specific diagrams or skin textures as fallbacks.
- Server-only mods without local assets remain listed without an image. Vehicle artwork is not included in the repository.
- Requires server JAR v0.17.

## v0.27

**Deutsch**

- Black Mode korrigiert: Theme-Auswahl, Vorschau-Knöpfe und gespeicherte Einstellungen verwenden dieselbe Theme-Liste.

**English**

- Fixed Black Mode selection and persistence by sharing the theme list between the dropdown, preview buttons and saved settings.

## v0.26

**Deutsch**

- Ereignisbasierte Todessicherungen speichern die nativen Charakterdaten, bevor das Spiel das Inventar auf den Leichnam überträgt.
- Pro Benutzerkonto und Charakterslot wird eine Sicherung im Verzeichnis `zle-death-backups` der aktuellen Welt gespeichert und dem konkreten verstorbenen Charakterdatensatz zugeordnet.
- Die Wiederbelebung stellt verschachtelte und modifizierte Gegenstände aus der Sicherung wieder her, vergibt neue Item-IDs und überprüft das Ergebnis. Leichname und Weltinventar bleiben unverändert. Regelmäßige Inventarscans sind nicht erforderlich.
- Für Todesfälle vor der Installation existiert keine Todessicherung. Erfordert Server-JAR v0.16 und einen Server-Neustart.

**English**

- Event-based death checkpoints save native character data before the game transfers the inventory to the corpse.
- One checkpoint per account and character slot is kept in `zle-death-backups` in the current world save directory and bound to the exact dead character record.
- Revival restores nested and modded items from that checkpoint, assigns fresh item IDs and validates the result. Corpses and other world loot are not modified. Periodic inventory scans are unnecessary.
- Deaths before installation have no checkpoint. Requires server JAR v0.16 and a server restart.

## v0.25

**Deutsch**

- Das Server-JAR-Installationsfenster zeigt das benötigte JVM-Startargument an und bietet einen Knopf zum Kopieren auf Deutsch und Englisch.

**English**

- The server JAR installation dialog displays the required JVM startup argument and includes a copy button in German and English.

## v0.24

**Deutsch**

- Privates natives Backend und geschützte Bild-Endpunkte, begrenzte Katalogverarbeitung und strengere Validierung der RCON-Antworten.
- Sicherere Spielerauswahl und Serversynchronisierung sowie eine zweite Integritätsprüfung unmittelbar vor dem Austausch der EXE.
- RCON selbst überträgt im Klartext; verwende ein vertrauenswürdiges Netzwerk oder VPN.
- Server-JAR v0.15 enthält die Schutzmaßnahmen für Änderungen an Spielerdaten.

**English**

- Private native backend and protected image endpoints, bounded catalog parsing and stricter RCON response validation.
- Safer player selection and server synchronization, plus a second integrity check immediately before executable replacement.
- RCON itself is plaintext; use a trusted network or VPN.
- Server JAR v0.15 includes the mutation safeguards.

## v0.23

**Deutsch**

- Gespeicherte verstorbene Charaktere bei laufendem Server wiederbeleben.
- Der Spieler muss zuvor ausgeloggt sein und der Charakterdatensatz noch existieren. Ursprüngliche Daten werden gesichert, vorhandene Fähigkeiten, Traits und Inventar erhalten sowie die Gesundheit wiederhergestellt.
- Gegenstände, die im gespeicherten Datensatz fehlen, können in dieser Version nicht wiederhergestellt werden.
- Erfordert Server-JAR v0.14.

**English**

- Revive saved dead characters while the server is running.
- The player must disconnect first and the character record must still exist. The original data is backed up; saved skills, traits and inventory are retained, and health restored.
- Items no longer present in the record cannot be recovered in this version.
- Requires server JAR v0.14.

## v0.22

**Deutsch**

- Stückzahl zwischen 1 und 100 im Item-Katalog und bei der Inventar-Auswahl von Online- und Offline-Charakteren.
- Mehrere Items können in einer Serveranfrage hinzugefügt werden. Erfordert Server-JAR v0.13.

**English**

- Item quantity from 1 to 100 in the catalog and online/offline inventory picker.
- Multiple items can be added in one server request. Requires server JAR v0.13.

## v0.21

**Deutsch**

- Allgemeine Dedicated-Server-Bezeichnungen auf Deutsch und Englisch.
- Universelle SFTP-Installation mit frei wählbarem SFTP-Port und angepasster Installationsanleitung.

**English**

- General dedicated server terminology in German and English.
- Universal SFTP installation with a configurable SFTP port and updated installation instructions.

## v0.20

**Deutsch**

- Anklickbare Online-Spieler in den Werkzeugen und übersetzte Fähigkeitslisten.
- Kartenregionen als auswählbare Teleportziele; durchsuchbare Fahrzeugvarianten mit Spielkategorie-Icons.

**English**

- Clickable online players in the tools and localized skill lists.
- Map spawn regions as selectable teleport destinations; searchable vehicle variants with in-game category icons.

## v0.19

**Deutsch**

- Kataloganzeige korrigiert; Rasteransicht verwendet eigene auswählbare Kacheln mit Icons.

**English**

- Fixed catalog display; the grid view uses selectable tiles with icons.

## v0.18

**Deutsch**

- Responsive Such- und Filterleisten für besonders schmale Fenster und große Schrift.

**English**

- Responsive search and filter bars for narrow windows and large text sizes.

## v0.17

**Deutsch**

- Adaptive Knopfgrößen, mitwachsende Dialogleisten und kontrastreiche deaktivierte Knöpfe.
- Tabellenköpfe in den Dialogen passen sich der verfügbaren Breite an.

**English**

- Adaptive button sizes, flexible dialog bars and high-contrast disabled buttons.
- Dialog table headers adapt to the available width.

## v0.16

**Deutsch**

- Black Mode, abgerundete Elemente, frei wählbare Hintergrund-, Text- und Akzentfarben, Deutsch und Englisch sowie optionale automatische Editor-Updates.
- Bei Änderungen des lokal installierten Steam-Builds wird der Item-Katalog aktualisiert. Der Editor greift beim Start nicht auf die Welt zu; Server-Spielupdates werden über die Hosting-Plattform oder SteamCMD verwaltet.
- Verzögerte Suche, bedarfsabhängige Icon-Darstellung und begrenzte Textur-Cache-Größe reduzieren die lokale Last.

**English**

- Black Mode, rounded elements, customizable background, text and accent colors, German and English, plus optional automatic editor updates.
- The item catalog refreshes when the locally installed Steam build changes. The editor does not access the world at startup; game server updates are managed through the hosting platform or SteamCMD.
- Debounced search, on-demand icon rendering and a bounded texture cache reduce local resource usage.

## v0.15

**Deutsch**

- Sechs Ansichten, vier Themes, eigene Akzentfarben, einstellbare Schrift- und Item-Icon-Größe.
- Listen- und Rasteransicht sowie frei wählbare Startansicht. Die Darstellung wird lokal gespeichert.

**English**

- Six views, four themes, custom accent colors, adjustable font and item icon sizes.
- List and grid views and a customizable start page. Display preferences are saved locally.

## v0.14

**Deutsch**

- Erstes öffentliches GitHub-Release mit Windows-Editor, RCON, lokalem Item-Katalog und serverseitiger Java-Erweiterung.
- Online- und Offline-Verwaltung, Installation der Server-JAR und Auto-Updater über GitHub Releases.

**English**

- First public GitHub release with a Windows editor, RCON, local item catalog and server-side Java extension.
- Online and offline character management, server JAR installation and automatic editor updates through GitHub Releases.

