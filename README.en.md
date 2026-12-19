# Zomboid Live Editor

[Deutsch](README.md) | [English](README.en.md) | [Versionshinweise / Release notes](CHANGELOG.md)

Windows editor for Project Zomboid Build 42 dedicated servers. Manage characters, inventories and saves over RCON while the server is running. Install the Java extension on the server. Players do not need an additional mod.

[**Download the latest release**](https://github.com/RealTraPStone/Zomboid-Live-Editor/releases/latest)

## Features

- RCON connection with optional encrypted credential storage.
- Item catalog with search, categories, mod filtering, quantities and icons from the local game installation.
- Edit online and offline characters (inventory, skills, traits and health).
- Maximize skills, edit traits individually, spawn vehicles and teleport players.
- Revive dead characters, restore a matching inventory backup including modded items and optionally clear zombies within 1–300 tiles.
- Admin chat commands for revival.
- Custom themes, Black Mode, colors, font size, German and English.
- Automatic editor updates and updated server JARs through GitHub.

## Installation

### 1. Requirements

Windows is needed for the editor, along with a Project Zomboid Build 42 dedicated server with RCON and access to server files and JVM startup options. A local Steam installation of Project Zomboid enables the complete local item catalog and displays available game and Workshop icons. Optional SFTP installation requires [WinSCP](https://winscp.net/) and SFTP access to the server.

### 2. Configure RCON

1. Open your dedicated server configuration (server INI or hosting panel).
2. Set an RCON port (for example 27015) and a strong RCON password. Save the settings and restart the server if you changed them.
3. Download `Zomboid-Live-Editor.exe` from the [latest release](https://github.com/RealTraPStone/Zomboid-Live-Editor/releases/latest) and launch it.
4. Open **Overview**, enter the server IP/host, RCON port and RCON password, then select **Connect & load players**. Optionally select **Save connection** to store the data encrypted for your Windows account.

RCON transmits data in plaintext. Connect through a trusted LAN or VPN and keep the RCON port private.

### 3. Install the server extension

Open **Overview → Install server JAR**. There are two installation methods.

**Manual**

1. Select **Download JAR** or download `ZomboidLiveEditorServer.jar` directly from the latest release.
2. Save the world and stop the dedicated server.
3. Upload the file using a file manager or SFTP to the dedicated server working directory (beside the server launcher, often next to `start-server.sh` on Linux).
4. Add the following argument to the Java/JVM startup options. In AMP, for example, the field is called **Additional Java Startup Parameters**.

```text
-javaagent:ZomboidLiveEditorServer.jar
```

5. Start the dedicated server. The file name and path must match the startup argument. If the working directory differs, use an absolute JAR path in the argument.

**Via SFTP**

1. Install WinSCP on the Windows PC.
2. Open **Install server JAR** and enter the SFTP host, port, username, password and absolute remote directory of the dedicated server. In the SFTP tree, `/` may already be the server working directory.
3. Verify the SSH host fingerprint against the details supplied by your server. Select **Install via SFTP**. Optionally save the encrypted profile using **Save SFTP details**.
4. On first installation, add the Java argument shown above and restart the server. Server JAR updates also require a restart.

The JAR runs on the server. No entries in the mod list or Steam Workshop list are required.

### 4. Verify installation

After the server starts, reconnect the editor via RCON. Open **Install server JAR → Check server version**. The server extension should report its installed version. Alternatively, send the RCON command `zle1 ping` from the editor's **Console**. Use **Players → Saved characters** to verify that the character list loads.

### 5. Updates

Select **Check for updates** or enable automatic updates in **Settings**. The editor downloads the stable GitHub release, verifies the SHA-256 checksum, replaces its executable and restarts. When a new server extension is available, install the updated JAR through the editor and restart the dedicated server. Ordinary editor updates do not require a server restart. The required server JAR version is listed in the [release notes](CHANGELOG.md).

## Revival

Open **Players → Saved characters**, select a dead offline character and choose **Revive character**. Enable zombie clearance and set the radius if desired. The player must stay logged out during the operation and can reconnect afterwards.

Since v0.26, the server saves character data at death before the inventory is transferred to the corpse. A matching backup is required for complete inventory restoration. Older deaths without a checkpoint cannot be fully restored. Offline changes are validated before writing and the original character record is backed up.

Admins can also use the following in-game chat commands.

| Command | Effect |
| --- | --- |
| `/revive PlayerName` | Revive with inventory and the default 100-tile zombie clearance |
| `/revive PlayerName 250` | Clear zombies within a 250-tile radius |
| `/revive PlayerName 0` | Revive without zombie clearance |
| `/revive @123 100` | Select a saved character by its ID |

The commands require the admin role, a matching death checkpoint and a disconnected character. The server console supports them as well.

## Troubleshooting

- **RCON not responding:** Check the host, port, password and local firewall. RCON and the game server use different ports.
- **Server extension not responding:** Check the JAR filename, path and Java startup argument, then restart the server.
- **Missing item or vehicle icons:** Check the local game and Workshop installation. Server mods without local image assets may display without a preview.
- **No matching inventory backup:** The checkpoint must belong to the saved dead character.
- **New game version:** Server extension compatibility must be verified after Build 42 updates. Manage game server updates through the hosting panel or SteamCMD.

## Development and releases

The editor uses this repository's public release channel. Local builds require Windows PowerShell, Node.js 22, JDK 21 and .NET Framework 4.x. Run `./build.ps1` to create the files in `dist/`.

1. Set the new desktop version in `desktop/Updates.cs` under `DesktopVersion`.
2. For server changes, update the bridge version in `server/src/Bridge.java` and `BundledServerVersion` in `desktop/Updates.cs`.
3. Update `release-version.txt` and the bilingual release notes, then push to `main`. The **Build and publish release** workflow creates the release.
4. Verify that the release includes the EXE, the JAR and `checksums.sha256`.

The application bundles the Node.js runtime under the [Node.js license and third-party notices](https://github.com/nodejs/node/blob/v22.x/LICENSE). Game assets are read from local installations and are not included in this repository.

The server extension has been tested against Build 42.23.0 classes and simulated game objects. Live testing is required after game updates.

