# Privacy policy

ModKit runs on your computer. It has no telemetry, no analytics and no ads, and it does not send your files, game list or installed mods anywhere.

## Network requests

ModKit only connects to the internet for these features:

| When | Where | What is sent |
|---|---|---|
| Showing game covers | Steam image servers (`cdn.cloudflare.steamstatic.com`, `shared.akamai.steamstatic.com`) | The game's public Steam app ID |
| Checking for updates (at start and every 6 hours) | GitHub (`api.github.com`) | Nothing beyond a normal web request |
| Installing a mod framework you chose (BepInEx, UE4SS, ...) | GitHub / the framework's download page | Nothing beyond a normal web request |
| Opening a mod or requirement page | Your web browser opens the page | - |
| Optional ModKit account (Settings > Account) | The ModKit website | Your login, only if you sign in |

Like any web request, these reveal your IP address to the server you connect to.

## Data stored on your computer

Settings are kept in `%APPDATA%\ModKit`, mod state in a `.modkit` folder inside each game folder. If you sign in, only an encrypted session key is stored (Windows DPAPI, `%APPDATA%\ModKit\account.dat`); your password is never stored. Uninstalling ModKit does not delete these files; you can delete them yourself.

## Contact

Open an issue on [GitHub](https://github.com/TroJan-real/ModKit/issues).
