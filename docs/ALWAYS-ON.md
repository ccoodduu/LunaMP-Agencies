# A server that always runs

For a host who wants the server to run without a window that somebody has to keep open: on a small rented Linux machine, or on a
computer at home that is always on. You type the commands below in a terminal; you need no other knowledge. Docker starts the server,
starts it again after a crash or a reboot, and keeps your universe in one folder.

To play for one evening on your own PC you do not need this. Use `INSTALL.md`.

## What you need

- A machine with Linux (these commands are for Ubuntu 24.04 or Debian), Intel/AMD or ARM, with at least 1 GB of memory. The server itself needs about
  50 MB for an empty universe and 280 MB for one with 1400 vessels.
- For a rented machine: its address, and `ssh root@ADDRESS` works.
- The server zip that belongs to the client zip of the players. Client and server must have the same build.

## 1. Install Docker

```bash
curl -fsSL https://get.docker.com | sudo sh
```

## 2. Unpack the server

Copy the zip to the machine, for example with `scp LunaMultiplayer-Agencies-Server-*.zip root@ADDRESS:` from your PC. Then, on the machine:

```bash
sudo apt install -y unzip
mkdir lunamultiplayer && cd lunamultiplayer
unzip ../LunaMultiplayer-Agencies-Server-*.zip
sudo install -d -m 700 -o 1000 -g 1000 data
```

All other commands are typed in this folder. The other files are the server itself, and you can leave them alone. `data` holds everything that is yours. Other users of the machine cannot read it, because your
passwords are in it:

| Folder in `data` | What it is |
|---|---|
| `Config` | The settings |
| `Universe` | The saved game |
| `RestorePoints` | The saved game at earlier moments |
| `logs` | What happened |
| `Plugins` | Server plugins, if you use any |

Without a zip you can build the server from its source instead: `git clone https://github.com/ccoodduu/LunaMP-Agencies lunamultiplayer`,
then the last line above. That downloads much more, and a very small machine may run out of memory while it builds.

## 3. Choose how you play

```bash
sudo docker compose run --rm lunamultiplayer --preset sharedbase
```

`sharedbase` is one career for everybody; `Presets.md` explains the others. The first time takes a few minutes. When you read
*All systems up and running*, stop it with Ctrl+C.

Now set a name and a password:

```bash
sudo nano data/Config/GeneralSettings.xml
```

Change what is between `<ServerName>` and `</ServerName>`, and the same for `<Password>` (players need it to join) and `<AdminPassword>`
(only for you). Save with Ctrl+O and Enter, leave with Ctrl+X. After every later change: `sudo docker compose restart`.

## 4. Start it

```bash
sudo docker compose up -d
```

From now on it runs until you stop it, also after a reboot.

## 5. Let the players in

The game uses **UDP port 8800**.

- **Rented machine:** if it has a firewall, open the port: `sudo ufw allow 8800/udp`. Some providers have a second firewall on their
  website. Open UDP 8800 there too. Players connect to the address of the machine.
- **At home:** in your router, forward UDP port 8800 to this machine. Many routers do it by themselves when the server asks
  (UPnP). Players connect to your public address, which a site like whatismyip.com shows. If your provider gives you no public address
  (it is called CGNAT), use a common VPN such as Tailscale and give the players the address from there.

The server also appears in the game's public server list, by its name. Without the password nobody can join. To stay off the list, set
`RegisterWithMasterServer` to `false` in `data/Config/MasterServerSettings.xml`.

## Every day

| You want to | Type |
|---|---|
| see whether it runs | `sudo docker compose ps` |
| read along | `sudo docker compose logs -f --tail 50`, leave with Ctrl+C |
| give a command such as `/kick` or `/help` | `sudo docker attach lunamultiplayer`, then type it. Leave with **Ctrl+P, Ctrl+Q**. Ctrl+C restarts the server. |
| stop it | `sudo docker compose stop` |
| start it | `sudo docker compose start` |

A stop saves the universe and tells the players. So does a reboot or shutdown of the machine. If the power fails, you lose at most the last
30 seconds.

## A website for you

The server can show who is online, and let you send messages, kick, save and stop from a browser or a phone. It is off until you turn it on:
`WEBSITE.md` in the server zip says how. *Save and stop* on that page restarts a server in Docker, since Docker starts it again.

## Messages in Discord

The server can write in a channel when somebody comes or leaves, when two players dock, for the first landing on a body and for a record. In
Discord, open the settings of the channel, *Integrations*, *Webhooks*, *New Webhook*, *Copy Webhook URL*. Paste the address between
`<WebhookUrl>` and `</WebhookUrl>` in `data/Config/DiscordSettings.xml` and restart the server. Whoever has this address can write in the channel, so
show it to nobody. If it got out, delete the webhook in Discord and make a new one.

## Copy the universe

The server keeps earlier moments in `data/RestorePoints` by itself. Type `/listpoints` and `/goback 3` in its console to go back to number 3 of the list;
*Going back* in `INSTALL.md` explains more. If the server does not start any more, do it like this and stop it with Ctrl+C when it runs:

```bash
sudo docker compose stop
sudo docker compose run --rm lunamultiplayer --list-points
sudo docker compose run --rm lunamultiplayer --goback 3
sudo docker compose start
```

That does not help when the disk or the machine is gone. So make a copy of everything before every update, and keep one on another machine:

```bash
sudo docker compose stop
sudo sh -c 'umask 077; tar czf universe-$(date +%F).tar.gz data'
sudo docker compose start
```

To go back: stop, rename `data`, unpack the copy with `sudo tar xzf universe-DATE.tar.gz`, and start.

## Update

All players need the new client zip at the same time. Copy the universe first. Then unpack the new server zip over the old one and
start it. `data` and `docker-compose.override.yml` are not touched, `docker-compose.yml` is replaced:

```bash
unzip -o ../LunaMultiplayer-Agencies-Server-NEW.zip
sudo docker compose up -d --build
sudo docker image prune -f
```

With the source: `git pull` instead of `unzip`. The same commands without a new zip renew the .NET runtime inside, which is worth doing every
few months. `AgencyAutoUpdate` in the settings is for Windows and does nothing here.

## When something is wrong

- **It starts again and again.** `sudo docker compose logs --tail 50` shows why. *Access to the path is denied*: type
  `sudo chown -R 1000:1000 data`. *Port 8800 is already in use*: another server is running.
- **Nobody can connect.** Try from the same network first. If that works, it is the router or the firewall: UDP, not TCP.
- **A second server on the same machine.** Use a folder with another name, another `<Port>` in `data/Config/ConnectionSettings.xml`, and another name. For the
  name, write a file `docker-compose.override.yml` next to the other one. It survives updates, so all your changes to Docker's settings belong there:

  ```yaml
  services:
    lunamultiplayer:
      container_name: second
  ```
