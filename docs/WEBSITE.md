# The website of the server

A page for the browser, also on a phone. It is off until the host turns it on.

- **Everybody who can open it** sees who is online, the agencies, the vessels, the clock and the settings that matter.
- **The host**, after logging in with the admin password, also sees the log and can send a message to all, kick, ban, save, make a report of a problem and stop.

## Turn it on

1. In `Config/GeneralSettings.xml`, set an `AdminPassword` of at least 8 characters. Use one that you use nowhere else. Without it the page only shows
   things.
2. In `Config/WebsiteSettings.xml`, set `EnableWebsite` to `true`.
3. Restart the server and open `http://localhost:8900` on the computer that runs it.

## Open it from another place

The page listens on `127.0.0.1`: only the server's own computer can open it. What you type is **not encrypted**, so do not simply open port 8900 to
the internet. The server never asks your router to do so. Three good ways:

| Where you are | How |
|---|---|
| Anywhere, with a terminal | `ssh -L 8900:localhost:8900 USER@ADDRESS`, leave it open, and open `http://localhost:8900` on your own computer. Nothing to change on the server. |
| Anywhere, also on a phone | Install [Tailscale](https://tailscale.com) on the server and on the phone, and set `ListenAddress` in `WebsiteSettings.xml` to the server's Tailscale address (`100.…`). Open `http://100.…:8900`. |
| At home, in your own Wi-Fi | Set `ListenAddress` to `0.0.0.0` and open `http://ADDRESS-OF-THE-SERVER:8900`. Everybody in the network can open the page. |

If you want a public page with your own name and https, put a web server such as Caddy in front of it and leave `ListenAddress` as it is:
`caddy reverse-proxy --from my.name.example --to 127.0.0.1:8900`. It must pass on the name in the `Host` header, which Caddy does, and
`PublicName` in `WebsiteSettings.xml` must be that name: the page answers only to it, to `localhost` and to addresses. All
visitors then count as one address, so a stranger who guesses passwords also makes you wait.

## What protects it

- Nothing happens without the admin password. It is sent once, in the body of the request; after that the browser holds a random key that ends after 12
  hours, when you log out, or when the server restarts.
- After 5 wrong passwords an address waits 10 minutes, and after 50 from all addresses everybody waits. Wrong ones in the admin window of the game
  count too. Who is logged in stays logged in, on the page and in the game. The log names the address of each wrong try, and in the game the
  player, never what was typed.
- Players behind one router share an address. If one of them guesses, you may have to wait before you can log in. The log says who it was, and
  `/kick` and `/ban` in the server's window need no password.
- Another website cannot press a button here through your browser.
- Names, chat and vessel names from players are shown as text and never run.
- With `AgencyHideCraft` visitors do not see the vessels. The host does, so do not log in if you play yourself and want to be surprised.

## For other programs

`http://localhost:8900/json` gives the same information as LunaMultiplayer's page did, in JSON.

## For developers

`Server/Web`: `HostActions.cs` is the list of what the host can do. A new action is one line there and a button in `Page/page.html`. `HostLogin.cs` holds the password check,
`Structures/WebsiteState.cs` what the page shows. The page is three files without any library. Restore points ("go back",
`docs/design/restore-points.md`) have their place in `page.html` below *Save now*.
