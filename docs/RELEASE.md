# Making a release

Players and hosts get new versions from the releases of this repository: the game looks at the latest one when it starts. Only make one when it
was asked for.

1. On `main`, with everything merged and tested ([WORKFLOW.md](WORKFLOW.md)), raise `Number` in `LmpCommon/Agency/AgenciesBuild.cs` by one. Commit and
   push it. Game and server refuse every other number, so everybody has to update at the same time.
2. Run `bash Scripts/package.sh`. It prints the three zips. They are in `Artifacts/<tag>/` with `SHA256SUMS.txt`, and `<tag>` is for example
   `v0.30.0-agencies.101`.
3. Try them: `python3 -u tools/gametest/gametest.py run connect host eva host_updates --zips Artifacts/<tag>`. The last one also updates from these
   zips to a next release, which it makes itself.
4. Publish the four files as they are, with the tag as it is. The text appears in the game as *Changelog*, so write it for players:

   ```bash
   gh release create <tag> Artifacts/<tag>/*.zip Artifacts/<tag>/SHA256SUMS.txt --target main --title <tag> --notes "What is new"
   ```

5. Right after the first release, update one real Windows PC that has the version before: the game and its server. The tests run in Wine, without
   a virus scanner, Microsoft's .NET Framework or GitHub's real downloads.

It must be the latest release and neither a draft nor a pre-release. A file with another name, or one that does not fit its checksum, is not
installed. Never change the files of a release: make the next one.

## Who gets it how

| Who | How |
|---|---|
| Player | LMP's window offers it in the main menu. It is installed when KSP closes. Settings, screenshots and flags stay. |
| Player on Linux or Mac | The same window opens the page with the releases, and the player unpacks the client zip. The installer is only for Windows. |
| Host with *Host a game* | Updates the game like a player. Then *Host a game* offers to update the server, and `Config`, `Universe` and `RestorePoints` stay. |
| Host on Windows with a server of its own | With `AgencyAutoUpdate` in `Config/GeneralSettings.xml` the server updates when it starts. |
| Host with Docker or on Linux | Unpacks the new server zip over the old one ([ALWAYS-ON.md](ALWAYS-ON.md)). If the server is in a folder `LMPServer`, unpack the zip into that folder. |

The zips from `Artifacts/` can also be handed out without a release. Then everybody unpacks them by hand ([INSTALL.md](INSTALL.md)).
